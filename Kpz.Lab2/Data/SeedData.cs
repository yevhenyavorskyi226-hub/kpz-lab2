using Kpz.Lab2.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace Kpz.Lab2.Data;

/// <summary>
/// Тестові дані для UseSeeding/UseAsyncSeeding: клієнти, адреси й заявки з роботами
/// та матеріалами. Ключі генерує БД, тож об'єкти додаються одним графом.
/// </summary>
public static class SeedData
{
    public static void Seed(DbContext context)
    {
        if (context.Set<Client>().Any())
            return;

        context.AddRange(BuildClients());
        context.SaveChanges();
    }

    public static async Task SeedAsync(DbContext context, CancellationToken ct)
    {
        if (await context.Set<Client>().AnyAsync(ct))
            return;

        context.AddRange(BuildClients());
        await context.SaveChangesAsync(ct);
    }

    // Типові роботи й матеріали для кожного майстра (ключ — TechnicianId).
    private static readonly Dictionary<int, (string Description, decimal Price)[]> WorksByTechnician = new()
    {
        [1] = [("Заміна змішувача", 450m), ("Усунення протікання труби", 600m), ("Встановлення бойлера", 1200m)],
        [2] = [("Заміна розетки", 250m), ("Прокладання кабелю", 800m), ("Заміна автомата в щитку", 350m)],
        [3] = [("Чистка кондиціонера", 700m), ("Дозаправка фреоном", 900m), ("Монтаж кондиціонера", 2500m)],
        [4] = [("Діагностика пральної машини", 300m), ("Заміна ТЕНа", 650m), ("Ремонт дверцят", 400m)],
    };

    private static readonly Dictionary<int, int[]> MaterialsByTechnician = new()
    {
        [1] = [1, 2, 6],
        [2] = [3, 4, 8],
        [3] = [5, 6],
        [4] = [7, 6],
    };

    private static readonly string[] Problems =
    [
        "Тече кран на кухні",
        "Не працює розетка у вітальні",
        "Кондиціонер не охолоджує",
        "Пральна машина не гріє воду",
        "Капає труба під раковиною",
        "Вибиває автомат при ввімкненні чайника",
        "Потрібна сезонна чистка кондиціонера",
        "Не закриваються дверцята пральної машини",
    ];

    private static readonly RequestStatus[] Statuses =
    [
        RequestStatus.Completed, RequestStatus.Completed, RequestStatus.InProgress, RequestStatus.Assigned,
        RequestStatus.Completed, RequestStatus.Cancelled, RequestStatus.Completed, RequestStatus.New,
    ];

    private static List<Client> BuildClients()
    {
        var clients = new List<Client>
        {
            NewClient("Марія Шевченко", "+380501000001", "maria.shevchenko@example.com", ("Львів", "вул. Городоцька", "112", "15")),
            NewClient("Петро Іваненко", "+380501000002", null, ("Львів", "вул. Наукова", "7", "41"), ("Винники", "вул. Галицька", "3", null)),
            NewClient("Оксана Бондар", "+380501000003", "oksana.bondar@example.com", ("Львів", "просп. Червоної Калини", "60", "102")),
            NewClient("Тарас Гнатюк", "+380501000004", "taras.hnatiuk@example.com", ("Львів", "вул. Зелена", "150", null)),
            NewClient("Ірина Савчук", "+380501000005", null, ("Львів", "вул. Сихівська", "24", "8"), ("Брюховичі", "вул. Лісна", "11", null)),
            NewClient("Андрій Литвин", "+380501000006", "andrii.lytvyn@example.com", ("Львів", "вул. Стрийська", "45", "77")),
            NewClient("Наталія Романюк", "+380501000007", "natalia.romaniuk@example.com", ("Львів", "вул. Шевченка", "300", "5")),
            NewClient("Юрій Кравець", "+380501000008", null, ("Львів", "вул. Личаківська", "18", "2"), ("Пустомити", "вул. Глинська", "9", null)),
        };

        // Фіксоване зерно: при кожному наповненні отримуємо ті самі дані.
        var random = new Random(42);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        for (var i = 0; i < 16; i++)
        {
            var client = clients[i % clients.Count];
            var addresses = client.Addresses.ToList();
            var technicianId = i % 4 + 1;
            var status = Statuses[i % Statuses.Length];
            var slotStart = new TimeOnly(9 + i % 4 * 2, 0);

            // Виконані заявки — у минулому, решта — найближчими днями.
            var dayOffset = status is RequestStatus.Completed or RequestStatus.Cancelled ? -(i + 2) : i % 5;

            var request = new ServiceRequest
            {
                Client = client,
                Address = addresses[i % addresses.Count],
                TechnicianId = status == RequestStatus.New ? null : technicianId,
                Description = Problems[(technicianId - 1) + (i / 4 % 2) * 4],
                CreatedAt = DateTime.UtcNow.AddDays(dayOffset - 3),
                ScheduledDate = today.AddDays(dayOffset),
                SlotStart = slotStart,
                SlotEnd = slotStart.AddHours(2),
                Status = status,
                Priority = (RequestPriority)(i * 3 % 4),
            };

            if (status is RequestStatus.Completed or RequestStatus.InProgress)
                AddWorkAndMaterials(request, technicianId, random);

            client.Requests.Add(request);
        }

        return clients;
    }

    private static void AddWorkAndMaterials(ServiceRequest request, int technicianId, Random random)
    {
        var works = WorksByTechnician[technicianId];
        var workCount = random.Next(1, 3);
        for (var w = 0; w < workCount; w++)
        {
            var (description, price) = works[(w + random.Next(works.Length)) % works.Length];
            request.WorkItems.Add(new WorkItem { Description = description, Price = price });
        }

        var materialIds = MaterialsByTechnician[technicianId];
        var materialCount = random.Next(1, materialIds.Length + 1);
        foreach (var materialId in materialIds.Take(materialCount))
        {
            var unitPrice = ReferenceData.Materials.Single(m => m.Id == materialId).UnitPrice;
            request.Materials.Add(new RequestMaterial
            {
                MaterialId = materialId,
                Quantity = random.Next(1, 6),
                UnitPrice = unitPrice,
            });
        }

        // Сума виставляється лише після закриття заявки.
        if (request.Status == RequestStatus.Completed)
        {
            request.TotalAmount = request.WorkItems.Sum(x => x.Price)
                + request.Materials.Sum(x => x.Quantity * x.UnitPrice);
        }
    }

    private static Client NewClient(
        string fullName, string phone, string? email,
        params (string City, string Street, string Building, string? Apartment)[] addresses)
    {
        var client = new Client { FullName = fullName, Phone = phone, Email = email };
        foreach (var a in addresses)
        {
            client.Addresses.Add(new Address
            {
                City = a.City, Street = a.Street, Building = a.Building, Apartment = a.Apartment,
            });
        }

        return client;
    }
}
