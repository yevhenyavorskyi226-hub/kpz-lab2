using Kpz.Lab2.Data;
using Kpz.Lab2.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace Kpz.Lab2.Ef;

/// <summary>
/// LINQ-запити. Побудова IQueryable винесена в статичні Build*-методи: їх виконує
/// сервіс, а демо діагностики SQL викликає для них ToQueryString без виконання запиту.
/// </summary>
public sealed class EfQueries(IDbContextFactory<KpzDbContext> factory)
{
    // 1. Фільтрація за кількома необов'язковими параметрами.
    public async Task<IReadOnlyList<RequestListItemDto>> SearchRequestsAsync(RequestFilter filter, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await BuildSearchRequests(db, filter).ToListAsync(ct);
    }

    public static IQueryable<RequestListItemDto> BuildSearchRequests(KpzDbContext db, RequestFilter filter)
    {
        // Умови додаються поступово; запит до БД — один, під час ToListAsync.
        IQueryable<ServiceRequest> query = db.ServiceRequests;

        if (filter.Status is not null)
            query = query.Where(r => r.Status == filter.Status);
        if (filter.TechnicianId is not null)
            query = query.Where(r => r.TechnicianId == filter.TechnicianId);
        if (filter.From is not null)
            query = query.Where(r => r.ScheduledDate >= filter.From);
        if (filter.To is not null)
            query = query.Where(r => r.ScheduledDate <= filter.To);
        if (!string.IsNullOrWhiteSpace(filter.Text))
            query = query.Where(r => r.Description.Contains(filter.Text) || r.Client.FullName.Contains(filter.Text));
        if (filter.MinPriority is not null)
        {
            // Пріоритет зберігається рядком, тому "не нижче за" задаємо переліком значень.
            var allowed = Enum.GetValues<RequestPriority>().Where(p => p >= filter.MinPriority).ToList();
            query = query.Where(r => allowed.Contains(r.Priority));
        }

        return query
            .OrderBy(r => r.ScheduledDate)
            .ThenBy(r => r.Id)
            .Select(r => new RequestListItemDto(
                r.Id, r.ScheduledDate, r.Status, r.Priority,
                r.Client.FullName,
                r.Technician != null ? r.Technician.FullName : null,
                r.TotalAmount));
    }

    // 2. Сортування; read-only запит, що повертає сутності, — AsNoTracking.
    public async Task<IReadOnlyList<Material>> GetMaterialsByStockAsync(CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await db.Materials
            .AsNoTracking()
            .OrderBy(m => m.StockQuantity)
            .ThenByDescending(m => m.UnitPrice)
            .ThenBy(m => m.Name)
            .ToListAsync(ct);
    }

    // 3. DTO-проєкція з навігаційними властивостями: EF сам будує потрібні JOIN.
    public async Task<IReadOnlyList<UpcomingVisitDto>> GetUpcomingVisitsAsync(DateOnly from, int days, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await BuildUpcomingVisits(db, from, days).ToListAsync(ct);
    }

    public static IQueryable<UpcomingVisitDto> BuildUpcomingVisits(KpzDbContext db, DateOnly from, int days)
    {
        var to = from.AddDays(days);
        return db.ServiceRequests
            .Where(r => r.ScheduledDate >= from && r.ScheduledDate <= to
                        && (r.Status == RequestStatus.Assigned || r.Status == RequestStatus.InProgress))
            .OrderBy(r => r.ScheduledDate)
            .ThenBy(r => r.SlotStart)
            .Select(r => new UpcomingVisitDto(
                r.Id, r.ScheduledDate, r.SlotStart,
                r.Client.FullName, r.Client.Phone,
                r.Address.City, r.Address.Street, r.Address.Building,
                r.Technician != null ? r.Technician.FullName : null,
                r.WorkItems.Count));
    }

    // 4. Запит із пов'язаними даними (Include/ThenInclude), лише для читання — AsNoTracking.
    public async Task<ServiceRequest?> GetRequestDetailsAsync(int id, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await BuildRequestDetails(db, id).SingleOrDefaultAsync(ct);
    }

    public static IQueryable<ServiceRequest> BuildRequestDetails(KpzDbContext db, int id)
        => db.ServiceRequests
            .AsNoTracking()
            .Include(r => r.Client)
            .Include(r => r.Address)
            .Include(r => r.Technician)
            .Include(r => r.WorkItems)
            .Include(r => r.Materials)
                .ThenInclude(m => m.Material)
            // Дві колекції в одному JOIN дають добуток рядків (роботи × матеріали).
            // Для однієї заявки це кілька рядків, тож один запит дешевший за split query.
            .AsSingleQuery()
            .Where(r => r.Id == id);

    // 5. GroupBy з агрегатами: витрата матеріалів по всіх заявках.
    public async Task<IReadOnlyList<MaterialUsageStatsDto>> GetMaterialUsageAsync(int minRequests, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await BuildMaterialUsage(db, minRequests).ToListAsync(ct);
    }

    public static IQueryable<MaterialUsageStatsDto> BuildMaterialUsage(KpzDbContext db, int minRequests)
        => db.RequestMaterials
            .GroupBy(rm => new { rm.MaterialId, rm.Material.Name })
            .Where(g => g.Count() >= minRequests)                       // HAVING
            .OrderByDescending(g => g.Sum(rm => rm.Quantity * rm.UnitPrice))
            .Select(g => new MaterialUsageStatsDto(
                g.Key.MaterialId,
                g.Key.Name,
                g.Count(),
                g.Sum(rm => rm.Quantity),
                g.Sum(rm => rm.Quantity * rm.UnitPrice)));

    // 6. Пагінація (offset): обмежений pageSize і стабільне сортування з ThenBy(Id).
    public async Task<PagedResult<ClientListItemDto>> GetClientsPageAsync(int pageNumber, int pageSize, CancellationToken ct)
    {
        pageSize = Math.Clamp(pageSize, 1, 50);
        pageNumber = Math.Max(pageNumber, 1);

        await using var db = await factory.CreateDbContextAsync(ct);
        var totalCount = await db.Clients.CountAsync(ct);

        var items = await db.Clients
            .OrderBy(c => c.FullName)
            .ThenBy(c => c.Id)
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .Select(c => new ClientListItemDto(c.Id, c.FullName, c.Phone, c.Addresses.Count, c.Requests.Count))
            .ToListAsync(ct);

        return new PagedResult<ClientListItemDto>(items, pageNumber, pageSize, totalCount);
    }
}
