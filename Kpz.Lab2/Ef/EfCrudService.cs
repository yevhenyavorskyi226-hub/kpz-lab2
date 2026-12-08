using Kpz.Lab2.Data;
using Kpz.Lab2.Data.Entities;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Kpz.Lab2.Ef;

/// <summary>
/// CRUD через EF Core для трьох сутностей: Clients, Technicians, Materials.
/// Кожен метод — окрема коротка одиниця роботи зі своїм DbContext.
/// </summary>
public sealed class EfCrudService(IDbContextFactory<KpzDbContext> factory)
{
    // ---------- Clients ----------

    public async Task<int> CreateClientAsync(string fullName, string phone, string? email, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var client = new Client { FullName = fullName, Phone = phone, Email = email };
        db.Clients.Add(client);

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (IsSqlError(ex, 2627, 2601))
        {
            throw new BusinessRuleException($"Клієнт з телефоном {phone} уже існує.", ex);
        }

        return client.Id; // Id, згенерований IDENTITY, EF записує в сутність після INSERT
    }

    /// <summary>Клієнт разом з адресами; лише для читання, тому AsNoTracking.</summary>
    public async Task<Client?> GetClientAsync(int id, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await db.Clients
            .AsNoTracking()
            .Include(x => x.Addresses)
            .SingleOrDefaultAsync(x => x.Id == id, ct);
    }

    /// <summary>
    /// Оновлення: завантажуємо сутність тим самим контекстом і змінюємо лише дозволені поля —
    /// Change Tracker сформує UPDATE тільки для змінених стовпців.
    /// </summary>
    public async Task<bool> UpdateClientContactsAsync(int id, string phone, string? email, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var client = await db.Clients.SingleOrDefaultAsync(x => x.Id == id, ct);
        if (client is null)
            return false;

        client.Phone = phone;
        client.Email = email;

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (IsSqlError(ex, 2627, 2601))
        {
            throw new BusinessRuleException($"Телефон {phone} уже належить іншому клієнту.", ex);
        }

        return true;
    }

    public async Task<DeleteResult> DeleteClientAsync(int id, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var client = await db.Clients.FindAsync([id], ct);
        if (client is null)
            return DeleteResult.NotFound;

        db.Clients.Remove(client);
        return await SaveDeleteAsync(db, ct);
    }

    // ---------- Technicians ----------

    public async Task<int> CreateTechnicianAsync(string fullName, string phone, string specialization, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var technician = new Technician { FullName = fullName, Phone = phone, Specialization = specialization };
        db.Technicians.Add(technician);

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (IsSqlError(ex, 2627, 2601))
        {
            throw new BusinessRuleException($"Майстер з телефоном {phone} уже існує.", ex);
        }

        return technician.Id;
    }

    public async Task<IReadOnlyList<Technician>> GetTechniciansAsync(bool onlyActive, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var query = db.Technicians.AsNoTracking();
        if (onlyActive)
            query = query.Where(x => x.IsActive);

        return await query.OrderBy(x => x.FullName).ToListAsync(ct);
    }

    public async Task<bool> UpdateTechnicianAsync(int id, string specialization, bool isActive, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var technician = await db.Technicians.FindAsync([id], ct);
        if (technician is null)
            return false;

        technician.Specialization = specialization;
        technician.IsActive = isActive;
        await db.SaveChangesAsync(ct);
        return true;
    }

    /// <summary>
    /// Зв'язок налаштовано з SetNull: заявки звільненого майстра залишаються в БД
    /// з TechnicianId = NULL, і диспетчер може призначити іншого.
    /// </summary>
    public async Task<DeleteResult> DeleteTechnicianAsync(int id, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var technician = await db.Technicians.FindAsync([id], ct);
        if (technician is null)
            return DeleteResult.NotFound;

        db.Technicians.Remove(technician);
        return await SaveDeleteAsync(db, ct);
    }

    // ---------- Materials ----------

    public async Task<int> CreateMaterialAsync(
        string code, string name, string unit, decimal unitPrice, int stockQuantity, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var material = new Material
        {
            Code = code, Name = name, Unit = unit, UnitPrice = unitPrice, StockQuantity = stockQuantity,
        };
        db.Materials.Add(material);

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (IsSqlError(ex, 2627, 2601))
        {
            throw new BusinessRuleException($"Матеріал з артикулом {code} уже існує.", ex);
        }

        return material.Id;
    }

    public async Task<Material?> GetMaterialAsync(int id, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await db.Materials.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct);
    }

    public async Task<bool> UpdateMaterialAsync(int id, decimal unitPrice, int stockQuantity, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var material = await db.Materials.FindAsync([id], ct);
        if (material is null)
            return false;

        material.UnitPrice = unitPrice;
        material.StockQuantity = stockQuantity;

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (IsSqlError(ex, 547))
        {
            throw new BusinessRuleException("Ціна та залишок не можуть бути від'ємними.", ex);
        }

        return true;
    }

    /// <summary>Матеріал, використаний у заявках, видалити не можна (Restrict).</summary>
    public async Task<DeleteResult> DeleteMaterialAsync(int id, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var material = await db.Materials.FindAsync([id], ct);
        if (material is null)
            return DeleteResult.NotFound;

        db.Materials.Remove(material);
        return await SaveDeleteAsync(db, ct);
    }

    // ---------- спільне ----------

    private static async Task<DeleteResult> SaveDeleteAsync(KpzDbContext db, CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
            return DeleteResult.Deleted;
        }
        catch (DbUpdateException ex) when (IsSqlError(ex, 547))
        {
            return DeleteResult.HasDependencies;
        }
    }

    /// <summary>EF загортає помилку SQL Server у DbUpdateException; номер — в InnerException.</summary>
    internal static bool IsSqlError(DbUpdateException ex, params int[] numbers)
        => ex.InnerException is SqlException sql && numbers.Contains(sql.Number);
}
