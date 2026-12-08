using Kpz.Lab2.Ado;
using Kpz.Lab2.Data;
using Kpz.Lab2.Data.Entities;
using Kpz.Lab2.Ef;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging;

namespace Kpz.Lab2;

/// <summary>
/// Демонстраційні сценарії лабораторної. Кожен розділ можна запустити окремо:
/// dotnet run -- ado-crud (див. Sections).
/// </summary>
public sealed class Demos(
    IDbContextFactory<KpzDbContext> factory,
    AdoClientRepository adoClients,
    AdoReportQueries adoReports,
    AdoRequestCompletion adoCompletion,
    EfCrudService efCrud,
    EfRequestService efRequests,
    EfQueries efQueries,
    string connectionString)
{
    public static readonly string[] Sections =
        ["state", "ado-crud", "ado-queries", "ado-tx", "ef-crud", "ef-tx", "linq", "concurrency", "sql"];

    private static readonly DateOnly Today = DateOnly.FromDateTime(DateTime.Now);

    public async Task RunAsync(string section, CancellationToken ct)
    {
        foreach (var name in section == "all" ? Sections : [section])
        {
            Task task = name switch
            {
                "state" => InitialStateAsync(ct),
                "ado-crud" => AdoCrudAsync(ct),
                "ado-queries" => AdoQueriesAsync(ct),
                "ado-tx" => AdoTransactionAsync(ct),
                "ef-crud" => EfCrudAsync(ct),
                "ef-tx" => EfTransactionAsync(ct),
                "linq" => LinqAsync(ct),
                "concurrency" => ConcurrencyAsync(ct),
                "sql" => SqlDiagnosticsAsync(ct),
                _ => throw new ArgumentException(
                    $"Невідомий розділ '{name}'. Доступні: all, {string.Join(", ", Sections)}."),
            };
            await task;
        }
    }

    // ---------------- Початковий стан ----------------

    private async Task InitialStateAsync(CancellationToken ct)
    {
        Title("Початковий стан даних");
        await using var db = await factory.CreateDbContextAsync(ct);

        Console.WriteLine($"Clients {await db.Clients.CountAsync(ct)}, Addresses {await db.Addresses.CountAsync(ct)}, " +
                          $"Technicians {await db.Technicians.CountAsync(ct)}, Materials {await db.Materials.CountAsync(ct)}");
        Console.WriteLine($"ServiceRequests {await db.ServiceRequests.CountAsync(ct)}, " +
                          $"WorkItems {await db.WorkItems.CountAsync(ct)}, RequestMaterials {await db.RequestMaterials.CountAsync(ct)}");

        Sub("Майстри (HasData)");
        foreach (var t in await efCrud.GetTechniciansAsync(onlyActive: false, ct))
            Console.WriteLine($"  #{t.Id} {t.FullName,-18} {t.Specialization,-18} {t.Phone}{(t.IsActive ? "" : " (неактивний)")}");

        Sub("Матеріали (HasData), відсортовані за залишком");
        foreach (var m in await efQueries.GetMaterialsByStockAsync(ct))
            Console.WriteLine($"  #{m.Id} {m.Code,-10} {m.Name,-22} {m.StockQuantity,4} {m.Unit,-3} по {m.UnitPrice,8:N2} грн");

        Sub("Заявки за статусами");
        var byStatus = await db.ServiceRequests
            .GroupBy(r => r.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync(ct);
        foreach (var s in byStatus.OrderBy(s => s.Status))
            Console.WriteLine($"  {s.Status,-11} {s.Count}");
    }

    // ---------------- ADO.NET ----------------

    private async Task AdoCrudAsync(CancellationToken ct)
    {
        Title("ADO.NET: CRUD для Clients та Addresses");

        var phone = UniquePhone();
        var clientId = await adoClients.AddClientAsync("Демо Клієнт ADO", phone, null, ct);
        Console.WriteLine($"Create: клієнт #{clientId} з телефоном {phone}");

        var client = await adoClients.GetClientAsync(clientId, ct);
        Console.WriteLine($"Read:   {client}");

        var updated = await adoClients.UpdateClientAsync(client! with { Email = "demo.ado@example.com" }, ct);
        Console.WriteLine($"Update: email змінено = {updated}; тепер {await adoClients.GetClientAsync(clientId, ct)}");

        var found = await adoClients.GetClientsAsync("Демо", ct);
        Console.WriteLine($"Search 'Демо': знайдено {found.Count} клієнт(ів)");

        var addressId = await adoClients.AddAddressAsync(
            new AddressDto(0, clientId, "Львів", "вул. Бандери", "12", null), ct);
        Console.WriteLine($"Create: адреса #{addressId}");

        await adoClients.UpdateAddressAsync(new AddressDto(addressId, clientId, "Львів", "вул. Бандери", "12", "3"), ct);
        foreach (var a in await adoClients.GetAddressesAsync(clientId, ct))
            Console.WriteLine($"Read:   {a}");

        Sub("Негативні сценарії");
        await Expect(() => adoClients.AddClientAsync("Дублікат", phone, null, ct));
        await Expect(() => adoClients.AddAddressAsync(new AddressDto(0, -1, "Львів", "вул. Неіснуюча", "1", null), ct));
        Console.WriteLine($"Update неіснуючого клієнта: {await adoClients.UpdateClientAsync(client with { Id = -1 }, ct)}");

        await using (var db = await factory.CreateDbContextAsync(ct))
        {
            var clientWithRequests = await db.Clients.Where(c => c.Requests.Any()).Select(c => c.Id).FirstAsync(ct);
            Console.WriteLine($"Delete клієнта #{clientWithRequests}, який має заявки: " +
                              $"{await adoClients.DeleteClientAsync(clientWithRequests, ct)} (FK Restrict, помилка 547)");
        }

        Sub("Видалення");
        Console.WriteLine($"Delete клієнта #{clientId} (адреса видаляється каскадно): " +
                          $"{await adoClients.DeleteClientAsync(clientId, ct)}");
        Console.WriteLine($"Адрес після видалення: {(await adoClients.GetAddressesAsync(clientId, ct)).Count}");
        Console.WriteLine($"Повторне Delete: {await adoClients.DeleteClientAsync(clientId, ct)}");
    }

    private async Task AdoQueriesAsync(CancellationToken ct)
    {
        Title("ADO.NET: JOIN чотирьох таблиць з фільтрами та сортуванням");
        var schedule = await adoReports.GetScheduleAsync(Today.AddDays(-7), Today.AddDays(7), status: null, ct);
        foreach (var s in schedule)
        {
            Console.WriteLine($"  #{s.RequestId,-3} {s.ScheduledDate:dd.MM} {s.SlotStart:HH\\:mm}-{s.SlotEnd:HH\\:mm} " +
                              $"{s.Status,-10} {s.ClientName,-17} {s.Address,-38} {s.TechnicianName ?? "— не призначено"}");
        }

        Sub("Той самий запит з фільтром Status = Completed за 30 днів");
        var completed = await adoReports.GetScheduleAsync(Today.AddDays(-30), Today, RequestStatus.Completed, ct);
        Console.WriteLine($"  Знайдено {completed.Count} закритих заявок");

        Title("ADO.NET: GROUP BY з агрегатами — статистика майстрів за 60 днів");
        Console.WriteLine($"  {"Майстер",-18} {"Спеціалізація",-18} {"Заявок",6} {"Закрито",7} {"Виручка",10} {"Сер. чек",9}");
        foreach (var s in await adoReports.GetTechnicianStatsAsync(Today.AddDays(-60), ct))
        {
            Console.WriteLine($"  {s.FullName,-18} {s.Specialization,-18} {s.RequestCount,6} {s.CompletedCount,7} " +
                              $"{s.Revenue,10:N2} {(s.AverageCheck is null ? "—" : s.AverageCheck.Value.ToString("N2")),9}");
        }
    }

    private async Task AdoTransactionAsync(CancellationToken ct)
    {
        Title("ADO.NET: транзакція закриття заявки (WorkItems, Materials, RequestMaterials, ServiceRequests)");

        // Сценарій Commit
        var requestId = await CreateDemoRequestAsync("Демо: закриття заявки через ADO.NET", ct);
        Console.WriteLine($"Створено заявку #{requestId} зі статусом Assigned");
        Console.WriteLine($"До:    {await DescribeAsync(requestId, materialId: 1, ct)}");

        var total = await adoCompletion.CompleteRequestAsync(
            requestId,
            [new WorkInput("Заміна змішувача", 450m), new WorkInput("Усунення протікання", 600m)],
            [new MaterialUsageInput(1, 3), new MaterialUsageInput(2, 4)],
            ct);
        Console.WriteLine($"COMMIT: заявку закрито, сума {total:N2} грн");
        Console.WriteLine($"Після: {await DescribeAsync(requestId, materialId: 1, ct)}");

        // Сценарій Rollback: роботу вже вставлено, але списати 1000 ТЕНів не вдається.
        Sub("Сценарій Rollback: матеріалу на складі бракує");
        var failingId = await CreateDemoRequestAsync("Демо: невдале закриття заявки", ct);
        Console.WriteLine($"Заявка #{failingId}. До:    {await DescribeAsync(failingId, materialId: 7, ct)}");

        await Expect(() => adoCompletion.CompleteRequestAsync(
            failingId,
            [new WorkInput("Заміна ТЕНа", 650m)],
            [new MaterialUsageInput(6, 1), new MaterialUsageInput(7, 1000)],
            ct));
        Console.WriteLine($"ROLLBACK. Після: {await DescribeAsync(failingId, materialId: 7, ct)}");
        Console.WriteLine("  → вставлена робота і списаний герметик (матеріал 6) теж скасовані");

        Sub("Повторне закриття вже закритої заявки");
        await Expect(() => adoCompletion.CompleteRequestAsync(requestId, [new WorkInput("Ще одна робота", 1m)], [], ct));
    }

    // ---------------- EF Core ----------------

    private async Task EfCrudAsync(CancellationToken ct)
    {
        Title("EF Core: CRUD для Clients");
        var phone = UniquePhone();
        var clientId = await efCrud.CreateClientAsync("Демо Клієнт EF", phone, null, ct);
        Console.WriteLine($"Create: клієнт #{clientId}");
        await efCrud.UpdateClientContactsAsync(clientId, phone, "demo.ef@example.com", ct);
        var client = await efCrud.GetClientAsync(clientId, ct);
        Console.WriteLine($"Read після Update: {client!.FullName}, {client.Phone}, {client.Email}, адрес: {client.Addresses.Count}");
        await Expect(() => efCrud.CreateClientAsync("Дублікат", phone, null, ct));
        Console.WriteLine($"Delete: {await efCrud.DeleteClientAsync(clientId, ct)}; повторне Delete: {await efCrud.DeleteClientAsync(clientId, ct)}");

        Title("EF Core: CRUD для Technicians (DeleteBehavior.SetNull)");
        var techId = await efCrud.CreateTechnicianAsync("Демо Майстер", UniquePhone(), "Сантехніка", ct);
        Console.WriteLine($"Create: майстер #{techId}");
        await efCrud.UpdateTechnicianAsync(techId, "Сантехніка та опалення", isActive: true, ct);
        var tech = (await efCrud.GetTechniciansAsync(onlyActive: true, ct)).Single(t => t.Id == techId);
        Console.WriteLine($"Read після Update: {tech.FullName}, {tech.Specialization}");

        var requestId = await CreateDemoRequestAsync("Демо: заявка майстра, якого звільнять", ct, techId);
        Console.WriteLine($"Майстру призначено заявку #{requestId}");
        Console.WriteLine($"Delete майстра: {await efCrud.DeleteTechnicianAsync(techId, ct)}");
        await using (var db = await factory.CreateDbContextAsync(ct))
        {
            var request = await db.ServiceRequests.AsNoTracking().SingleAsync(r => r.Id == requestId, ct);
            Console.WriteLine($"Заявка #{requestId} залишилась, TechnicianId = {request.TechnicianId?.ToString() ?? "NULL"}");
        }

        Title("EF Core: CRUD для Materials");
        var code = "DEMO-" + Random.Shared.Next(10000, 99999);
        var materialId = await efCrud.CreateMaterialAsync(code, "Демо матеріал", "шт", 10m, 5, ct);
        await efCrud.UpdateMaterialAsync(materialId, 12.5m, 20, ct);
        var material = await efCrud.GetMaterialAsync(materialId, ct);
        Console.WriteLine($"Create + Update + Read: {material!.Code} {material.Name}, {material.UnitPrice:N2} грн, залишок {material.StockQuantity}");
        await Expect(() => efCrud.UpdateMaterialAsync(materialId, -1m, 20, ct));
        await Expect(() => efCrud.CreateMaterialAsync(code, "Дублікат", "шт", 1m, 1, ct));
        Console.WriteLine($"Delete матеріалу #1, що використовувався в заявках: {await efCrud.DeleteMaterialAsync(1, ct)}");
        Console.WriteLine($"Delete нового матеріалу #{materialId}: {await efCrud.DeleteMaterialAsync(materialId, ct)}");
    }

    private async Task EfTransactionAsync(CancellationToken ct)
    {
        Title("EF Core: ремонт на місці — граф сутностей у транзакції");
        var (clientId, addressId) = await FirstClientAddressAsync(ct);

        var before = await DescribeStockAsync(5, 6, ct);
        var (requestId, total) = await efRequests.RegisterOnSiteRepairAsync(new OnSiteRepairInput(
            clientId, addressId, TechnicianId: 3, "Кондиціонер не вмикається",
            [new WorkInput("Діагностика", 300m), new WorkInput("Дозаправка фреоном", 900m)],
            [new MaterialUsageInput(5, 1), new MaterialUsageInput(6, 1)]), ct);
        Console.WriteLine($"COMMIT: заявка #{requestId}, сума {total:N2} грн");
        Console.WriteLine($"Склад: до {before}; після {await DescribeStockAsync(5, 6, ct)}");

        var details = await efQueries.GetRequestDetailsAsync(requestId, ct);
        Console.WriteLine($"  Робіт: {details!.WorkItems.Count}, матеріалів: {details.Materials.Count}, статус: {details.Status}");

        Sub("Сценарій Rollback: фреону бракує");
        int requestsBefore;
        await using (var db = await factory.CreateDbContextAsync(ct))
            requestsBefore = await db.ServiceRequests.CountAsync(ct);
        var stockBefore = await DescribeStockAsync(6, 5, ct);

        await Expect(() => efRequests.RegisterOnSiteRepairAsync(new OnSiteRepairInput(
            clientId, addressId, TechnicianId: 3, "Монтаж трьох кондиціонерів",
            [new WorkInput("Монтаж кондиціонера", 2500m)],
            [new MaterialUsageInput(6, 2), new MaterialUsageInput(5, 500)]), ct));

        await using (var db = await factory.CreateDbContextAsync(ct))
            Console.WriteLine($"Заявок до: {requestsBefore}, після: {await db.ServiceRequests.CountAsync(ct)}");
        Console.WriteLine($"Склад до: {stockBefore}; після: {await DescribeStockAsync(6, 5, ct)} — списання герметику відкочено");

        Sub("Адреса чужого клієнта");
        await Expect(() => efRequests.RegisterOnSiteRepairAsync(new OnSiteRepairInput(
            clientId, -1, 3, "Помилкова адреса", [new WorkInput("Діагностика", 300m)], []), ct));
    }

    private async Task LinqAsync(CancellationToken ct)
    {
        Title("LINQ 1: фільтрація за кількома параметрами (статус, дата, пріоритет)");
        var filtered = await efQueries.SearchRequestsAsync(
            new RequestFilter(Status: RequestStatus.Completed, From: Today.AddDays(-30), MinPriority: RequestPriority.Normal), ct);
        foreach (var r in filtered.Take(8))
            Console.WriteLine($"  #{r.Id,-3} {r.ScheduledDate:dd.MM} {r.Priority,-7} {r.ClientName,-17} {r.TechnicianName,-16} {r.TotalAmount,9:N2}");

        Title("LINQ 2: сортування (матеріали за залишком, AsNoTracking)");
        foreach (var m in (await efQueries.GetMaterialsByStockAsync(ct)).Take(4))
            Console.WriteLine($"  {m.Code,-10} {m.Name,-22} залишок {m.StockQuantity}");

        Title("LINQ 3: DTO-проєкція — найближчі виїзди на 7 днів");
        foreach (var v in await efQueries.GetUpcomingVisitsAsync(Today, 7, ct))
        {
            Console.WriteLine($"  #{v.Id,-3} {v.ScheduledDate:dd.MM} {v.SlotStart:HH\\:mm} {v.ClientName,-17} {v.ClientPhone} " +
                              $"{v.City}, {v.Street} {v.Building}; майстер: {v.TechnicianName ?? "—"}; робіт: {v.WorkCount}");
        }

        Title("LINQ 4: пов'язані дані через Include/ThenInclude (AsNoTracking)");
        int completedId;
        await using (var db = await factory.CreateDbContextAsync(ct))
            completedId = await db.ServiceRequests.Where(r => r.Status == RequestStatus.Completed).MinAsync(r => r.Id, ct);
        var details = await efQueries.GetRequestDetailsAsync(completedId, ct);
        Console.WriteLine($"  Заявка #{details!.Id}: {details.Description}");
        Console.WriteLine($"  Клієнт: {details.Client.FullName}, адреса: {details.Address.City}, {details.Address.Street} {details.Address.Building}");
        Console.WriteLine($"  Майстер: {details.Technician?.FullName}");
        foreach (var w in details.WorkItems)
            Console.WriteLine($"    робота: {w.Description} — {w.Price:N2}");
        foreach (var m in details.Materials)
            Console.WriteLine($"    матеріал: {m.Material.Name} × {m.Quantity} по {m.UnitPrice:N2}");
        Console.WriteLine($"  Разом: {details.TotalAmount:N2} грн");

        Title("LINQ 5: GroupBy з агрегатами — витрата матеріалів (HAVING ≥ 2 заявки)");
        foreach (var s in await efQueries.GetMaterialUsageAsync(minRequests: 2, ct))
            Console.WriteLine($"  {s.MaterialName,-22} заявок {s.RequestCount,3}, кількість {s.TotalQuantity,4}, вартість {s.TotalCost,10:N2}");

        Title("LINQ 6: пагінація клієнтів (по 3 на сторінку)");
        for (var page = 1; ; page++)
        {
            var result = await efQueries.GetClientsPageAsync(page, 3, ct);
            Console.WriteLine($"  Сторінка {result.PageNumber}/{result.TotalPages}:");
            foreach (var c in result.Items)
                Console.WriteLine($"    {c.FullName,-17} {c.Phone}  адрес {c.AddressCount}, заявок {c.RequestCount}");
            if (page >= result.TotalPages)
                break;
        }
    }

    private async Task ConcurrencyAsync(CancellationToken ct)
    {
        Title("Optimistic concurrency: два диспетчери, два DbContext");
        var requestId = await CreateDemoRequestAsync("Демо: конкурентне призначення майстра", ct, technicianId: null);

        await using var dispatcherA = await factory.CreateDbContextAsync(ct);
        await using var dispatcherB = await factory.CreateDbContextAsync(ct);

        // Обидва диспетчери відкрили ту саму заявку.
        var requestA = await dispatcherA.ServiceRequests.SingleAsync(r => r.Id == requestId, ct);
        var requestB = await dispatcherB.ServiceRequests.SingleAsync(r => r.Id == requestId, ct);
        Console.WriteLine($"Обидва прочитали заявку #{requestId}, Version = {Hex(requestA.Version)}");

        requestA.TechnicianId = 1;
        requestA.Status = RequestStatus.Assigned;
        await dispatcherA.SaveChangesAsync(ct);
        Console.WriteLine($"Диспетчер A призначив майстра #1 і зберіг. Нова Version = {Hex(requestA.Version)}");

        requestB.TechnicianId = 2;
        requestB.Status = RequestStatus.Assigned;
        try
        {
            await dispatcherB.SaveChangesAsync(ct);
            Console.WriteLine("Диспетчер B зберіг зміни (конфлікту не виявлено) — так не повинно бути!");
        }
        catch (DbUpdateConcurrencyException ex)
        {
            Console.WriteLine($"Диспетчер B: {ex.GetType().Name}");
            var entry = ex.Entries.Single();
            var databaseValues = await entry.GetDatabaseValuesAsync(ct);
            if (databaseValues is null)
            {
                Console.WriteLine("  Заявку вже видалено іншим користувачем.");
                return;
            }

            var currentTechnician = databaseValues.GetValue<int?>(nameof(ServiceRequest.TechnicianId));
            Console.WriteLine($"  Повідомлення: «Заявку #{requestId} щойно змінив інший диспетчер — " +
                              $"призначено майстра #{currentTechnician}. Ваша зміна (майстер #2) не збережена.»");

            // Стратегія «перемагає БД»: відкидаємо локальні зміни і показуємо актуальні дані.
            await entry.ReloadAsync(ct);
            Console.WriteLine($"  Після ReloadAsync у диспетчера B: TechnicianId = {requestB.TechnicianId}, Version = {Hex(requestB.Version)}");
        }

        Sub("Той самий механізм для Web API: версія приходить від клієнта разом зі зміною");
        byte[] seenVersion;
        await using (var db = await factory.CreateDbContextAsync(ct))
            seenVersion = (await db.ServiceRequests.AsNoTracking().SingleAsync(r => r.Id == requestId, ct)).Version;

        var first = await efRequests.AssignTechnicianAsync(requestId, 3, seenVersion, ct);
        Console.WriteLine($"Запит 1 з Version {Hex(seenVersion)} → {first.Outcome}");
        var second = await efRequests.AssignTechnicianAsync(requestId, 4, seenVersion, ct);
        Console.WriteLine($"Запит 2 з тією самою (застарілою) Version → {second.Outcome}, у БД майстер #{second.CurrentTechnicianId}");

        // Стратегія «перемагає клієнт»: користувач побачив актуальні дані й підтвердив перезапис.
        var confirmed = await efRequests.AssignTechnicianAsync(requestId, 4, second.CurrentVersion!, ct);
        Console.WriteLine($"Користувач підтвердив перезапис, повтор з актуальною Version → {confirmed.Outcome}");
    }

    // ---------------- Діагностика SQL ----------------

    private async Task SqlDiagnosticsAsync(CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var detailsId = await db.ServiceRequests.MinAsync(r => r.Id, ct);

        Title("ToQueryString: LINQ 3 — DTO-проєкція з навігаціями");
        Console.WriteLine(EfQueries.BuildUpcomingVisits(db, Today, 7).ToQueryString());

        Title("ToQueryString: LINQ 4 — Include/ThenInclude");
        Console.WriteLine(EfQueries.BuildRequestDetails(db, detailsId).ToQueryString());

        Title("ToQueryString: LINQ 5 — GroupBy з HAVING");
        Console.WriteLine(EfQueries.BuildMaterialUsage(db, 2).ToQueryString());

        Title("ToQueryString: LINQ 1 — динамічні фільтри");
        Console.WriteLine(EfQueries.BuildSearchRequests(db,
            new RequestFilter(Status: RequestStatus.Completed, From: Today.AddDays(-30), Text: "кран")).ToQueryString());

        // Логування виконаних команд: рахуємо, скільки SQL-запитів реально пішло до сервера.
        var executed = 0;
        var printSql = true;
        var options = new DbContextOptionsBuilder<KpzDbContext>()
            .UseSqlServer(connectionString)
            .LogTo(message =>
                {
                    executed++;
                    if (printSql)
                        Console.WriteLine(message);
                },
                [RelationalEventId.CommandExecuted],
                LogLevel.Information)
            .Options;

        Title("EF Core logging: проєкція отримує все одним запитом");
        await using (var logDb = new KpzDbContext(options))
        {
            var visits = await EfQueries.BuildUpcomingVisits(logDb, Today, 7).ToListAsync(ct);
            Console.WriteLine($"→ Отримано {visits.Count} виїздів разом з клієнтами, адресами й майстрами; SQL-команд: {executed}");
        }

        Title("Для порівняння: N+1 — клієнта довантажують окремо для кожної заявки");
        executed = 0;
        printSql = false;
        await using (var logDb = new KpzDbContext(options))
        {
            var requests = await logDb.ServiceRequests.OrderBy(r => r.Id).Take(5).ToListAsync(ct);
            foreach (var request in requests)
                await logDb.Entry(request).Reference(r => r.Client).LoadAsync(ct);

            // Клієнта, якого вже завантажено для попередньої заявки, EF повторно не запитує.
            var distinctClients = requests.Select(r => r.ClientId).Distinct().Count();
            Console.WriteLine($"→ 5 заявок ({distinctClients} різних клієнтів): SQL-команд {executed} = " +
                              $"1 на заявки + {executed - 1} на клієнтів (N+1).");
            Console.WriteLine("  У сервісах лабораторної такого немає: там дані беруться проєкцією або Include.");
        }
    }

    // ---------------- допоміжне ----------------

    private async Task<int> CreateDemoRequestAsync(string description, CancellationToken ct, int? technicianId = 1)
    {
        var (clientId, addressId) = await FirstClientAddressAsync(ct);
        return await efRequests.CreateRequestAsync(new NewRequestInput(
            clientId, addressId, technicianId, description, Today.AddDays(1), new TimeOnly(10, 0), new TimeOnly(12, 0)), ct);
    }

    private async Task<(int ClientId, int AddressId)> FirstClientAddressAsync(CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var address = await db.Addresses.AsNoTracking().OrderBy(a => a.Id).FirstAsync(ct);
        return (address.ClientId, address.Id);
    }

    private async Task<string> DescribeAsync(int requestId, int materialId, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var r = await db.ServiceRequests.AsNoTracking().SingleAsync(x => x.Id == requestId, ct);
        var works = await db.WorkItems.CountAsync(w => w.RequestId == requestId, ct);
        var materials = await db.RequestMaterials.CountAsync(m => m.RequestId == requestId, ct);
        var stock = await db.Materials.Where(m => m.Id == materialId).Select(m => m.StockQuantity).SingleAsync(ct);
        return $"статус {r.Status}, сума {r.TotalAmount:N2}, робіт {works}, матеріалів {materials}, залишок матеріалу #{materialId}: {stock}";
    }

    private async Task<string> DescribeStockAsync(int firstId, int secondId, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var stock = await db.Materials.AsNoTracking()
            .Where(m => m.Id == firstId || m.Id == secondId)
            .ToDictionaryAsync(m => m.Id, m => m.StockQuantity, ct);
        return $"#{firstId}={stock[firstId]}, #{secondId}={stock[secondId]}";
    }

    /// <summary>Очікуваний негативний сценарій: показує текст BusinessRuleException.</summary>
    private static async Task Expect(Func<Task> action)
    {
        try
        {
            await action();
            Console.WriteLine("  [!] Очікувалась помилка, але операція пройшла.");
        }
        catch (BusinessRuleException ex)
        {
            Console.WriteLine($"  Відмова: {ex.Message}");
        }
    }

    private static string UniquePhone() => "+38099" + Random.Shared.Next(1000000, 9999999);

    private static string Hex(byte[] version) => Convert.ToHexString(version);

    private static void Title(string text)
    {
        Console.WriteLine();
        Console.WriteLine($"=== {text} ===");
    }

    private static void Sub(string text) => Console.WriteLine($"--- {text} ---");
}
