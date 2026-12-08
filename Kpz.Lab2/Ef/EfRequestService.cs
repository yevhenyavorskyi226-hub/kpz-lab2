using Kpz.Lab2.Data;
using Kpz.Lab2.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Kpz.Lab2.Ef;

public enum AssignOutcome { Assigned, NotFound, Conflict }

/// <summary>Результат призначення майстра. При конфлікті містить актуальні дані з БД.</summary>
public sealed record AssignResult(AssignOutcome Outcome, int? CurrentTechnicianId = null, byte[]? CurrentVersion = null);

/// <summary>Операції над заявками через EF Core.</summary>
public sealed class EfRequestService(IDbContextFactory<KpzDbContext> factory, ILogger<EfRequestService> logger)
{
    public async Task<int> CreateRequestAsync(NewRequestInput input, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        await EnsureAddressBelongsToClientAsync(db, input.ClientId, input.AddressId, ct);

        var request = new ServiceRequest
        {
            ClientId = input.ClientId,
            AddressId = input.AddressId,
            TechnicianId = input.TechnicianId,
            Description = input.Description,
            ScheduledDate = input.ScheduledDate,
            SlotStart = input.SlotStart,
            SlotEnd = input.SlotEnd,
            Priority = input.Priority,
            Status = input.TechnicianId is null ? RequestStatus.New : RequestStatus.Assigned,
        };

        db.ServiceRequests.Add(request);
        await db.SaveChangesAsync(ct);
        return request.Id;
    }

    /// <summary>
    /// Складна бізнес-операція: майстер виконав ремонт одразу на місці. Заявка разом з
    /// роботами й матеріалами додається одним графом, а залишки списуються ExecuteUpdate.
    /// ExecuteUpdate виконується одразу й не входить у транзакцію SaveChanges,
    /// тому все загорнуто в явну транзакцію.
    /// </summary>
    public async Task<(int RequestId, decimal Total)> RegisterOnSiteRepairAsync(
        OnSiteRepairInput input, CancellationToken ct)
    {
        if (input.Works.Count == 0)
            throw new BusinessRuleException("Потрібна хоча б одна виконана робота.");
        if (input.Materials.GroupBy(m => m.MaterialId).Any(g => g.Count() > 1))
            throw new BusinessRuleException("Кожен матеріал вказується в заявці один раз.");

        await using var db = await factory.CreateDbContextAsync(ct);

        // Перевірки й читання довідкових даних — до початку транзакції.
        await EnsureAddressBelongsToClientAsync(db, input.ClientId, input.AddressId, ct);

        var materialIds = input.Materials.Select(m => m.MaterialId).ToList();
        var prices = await db.Materials
            .Where(m => materialIds.Contains(m.Id))
            .ToDictionaryAsync(m => m.Id, m => m.UnitPrice, ct);

        var missing = materialIds.Except(prices.Keys).ToList();
        if (missing.Count > 0)
            throw new BusinessRuleException($"Матеріалів {string.Join(", ", missing)} не існує.");

        // Слот — поточна година. Біля півночі не переходимо на наступну добу,
        // інакше SlotEnd < SlotStart і спрацює CHECK CK_ServiceRequests_Slot.
        var now = DateTime.Now;
        var slotStart = new TimeOnly(now.Hour, 0);
        var slotEnd = now.Hour < 23 ? slotStart.AddHours(1) : new TimeOnly(23, 59);

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        try
        {
            var request = new ServiceRequest
            {
                ClientId = input.ClientId,
                AddressId = input.AddressId,
                TechnicianId = input.TechnicianId,
                Description = input.Description,
                ScheduledDate = DateOnly.FromDateTime(now),
                SlotStart = slotStart,
                SlotEnd = slotEnd,
                Status = RequestStatus.Completed,
                Priority = RequestPriority.Urgent,
            };

            foreach (var work in input.Works)
                request.WorkItems.Add(new WorkItem { Description = work.Description, Price = work.Price });

            foreach (var item in input.Materials)
            {
                // Атомарне списання: 0 змінених рядків — матеріалу бракує.
                var affected = await db.Materials
                    .Where(m => m.Id == item.MaterialId && m.StockQuantity >= item.Quantity)
                    .ExecuteUpdateAsync(s => s.SetProperty(
                        m => m.StockQuantity,
                        m => m.StockQuantity - item.Quantity), ct);

                if (affected == 0)
                    throw new BusinessRuleException(
                        $"Недостатньо матеріалу {item.MaterialId} на складі (потрібно {item.Quantity}).");

                request.Materials.Add(new RequestMaterial
                {
                    MaterialId = item.MaterialId,
                    Quantity = item.Quantity,
                    UnitPrice = prices[item.MaterialId],
                });
            }

            request.TotalAmount = request.WorkItems.Sum(w => w.Price)
                + request.Materials.Sum(m => m.Quantity * m.UnitPrice);

            db.ServiceRequests.Add(request);   // граф: заявка + WorkItems + RequestMaterials
            await db.SaveChangesAsync(ct);     // INSERT у три таблиці, Id заявки підставляється в залежні
            await transaction.CommitAsync(ct);

            return (request.Id, request.TotalAmount);
        }
        catch
        {
            try
            {
                await transaction.RollbackAsync(CancellationToken.None);
            }
            catch (Exception rollbackError)
            {
                logger.LogWarning(rollbackError, "Rollback failed.");
            }

            throw;
        }
    }

    /// <summary>
    /// Призначення майстра з оптимістичною конкуренцією. expectedVersion — значення rowversion,
    /// яке диспетчер отримав разом із заявкою. Якщо за цей час заявку змінив хтось інший,
    /// UPDATE не знайде рядок зі старою версією і EF кине DbUpdateConcurrencyException.
    /// </summary>
    public async Task<AssignResult> AssignTechnicianAsync(
        int requestId, int technicianId, byte[] expectedVersion, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var request = await db.ServiceRequests.SingleOrDefaultAsync(x => x.Id == requestId, ct);
        if (request is null)
            return new AssignResult(AssignOutcome.NotFound);

        // Перевіряємо саме ту версію, яку бачив диспетчер, а не щойно прочитану.
        db.Entry(request).Property(x => x.Version).OriginalValue = expectedVersion;

        request.TechnicianId = technicianId;
        if (request.Status == RequestStatus.New)
            request.Status = RequestStatus.Assigned;

        try
        {
            await db.SaveChangesAsync(ct);
            return new AssignResult(AssignOutcome.Assigned, technicianId, request.Version);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            var databaseValues = await ex.Entries.Single().GetDatabaseValuesAsync(ct);
            if (databaseValues is null)
                return new AssignResult(AssignOutcome.NotFound);

            return new AssignResult(
                AssignOutcome.Conflict,
                databaseValues.GetValue<int?>(nameof(ServiceRequest.TechnicianId)),
                databaseValues.GetValue<byte[]>(nameof(ServiceRequest.Version)));
        }
    }

    private static async Task EnsureAddressBelongsToClientAsync(
        KpzDbContext db, int clientId, int addressId, CancellationToken ct)
    {
        var ok = await db.Addresses.AnyAsync(a => a.Id == addressId && a.ClientId == clientId, ct);
        if (!ok)
            throw new BusinessRuleException($"Адреса {addressId} не належить клієнту {clientId}.");
    }
}
