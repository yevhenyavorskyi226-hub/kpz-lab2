using Kpz.Lab2.Data.Entities;

namespace Kpz.Lab2;

// DTO — прості незмінні записи для передавання даних між шарами.

public sealed record ClientDto(int Id, string FullName, string Phone, string? Email);

public sealed record AddressDto(int Id, int ClientId, string City, string Street, string Building, string? Apartment);

public enum DeleteResult { Deleted, NotFound, HasDependencies }

/// <summary>Рядок розкладу виїздів (ADO.NET JOIN чотирьох таблиць).</summary>
public sealed record ScheduleItemDto(
    int RequestId, DateOnly ScheduledDate, TimeOnly SlotStart, TimeOnly SlotEnd, RequestStatus Status,
    string ClientName, string ClientPhone, string Address, string? TechnicianName);

/// <summary>Статистика майстра (ADO.NET GROUP BY).</summary>
public sealed record TechnicianStatsDto(
    int TechnicianId, string FullName, string Specialization,
    int RequestCount, int CompletedCount, decimal Revenue, decimal? AverageCheck);

public sealed record WorkInput(string Description, decimal Price);

public sealed record MaterialUsageInput(int MaterialId, int Quantity);

public sealed record NewRequestInput(
    int ClientId, int AddressId, int? TechnicianId, string Description,
    DateOnly ScheduledDate, TimeOnly SlotStart, TimeOnly SlotEnd,
    RequestPriority Priority = RequestPriority.Normal);

/// <summary>Ремонт, виконаний майстром одразу на місці: заявка створюється вже закритою.</summary>
public sealed record OnSiteRepairInput(
    int ClientId, int AddressId, int TechnicianId, string Description,
    IReadOnlyList<WorkInput> Works, IReadOnlyList<MaterialUsageInput> Materials);

public sealed record RequestFilter(
    RequestStatus? Status = null, int? TechnicianId = null, RequestPriority? MinPriority = null,
    DateOnly? From = null, DateOnly? To = null, string? Text = null);

public sealed record RequestListItemDto(
    int Id, DateOnly ScheduledDate, RequestStatus Status, RequestPriority Priority,
    string ClientName, string? TechnicianName, decimal TotalAmount);

public sealed record UpcomingVisitDto(
    int Id, DateOnly ScheduledDate, TimeOnly SlotStart, string ClientName, string ClientPhone,
    string City, string Street, string Building, string? TechnicianName, int WorkCount);

public sealed record MaterialUsageStatsDto(
    int MaterialId, string MaterialName, int RequestCount, int TotalQuantity, decimal TotalCost);

public sealed record ClientListItemDto(int Id, string FullName, string Phone, int AddressCount, int RequestCount);

public sealed record PagedResult<T>(IReadOnlyList<T> Items, int PageNumber, int PageSize, int TotalCount)
{
    public int TotalPages => (TotalCount + PageSize - 1) / PageSize;
}

/// <summary>Порушення бізнес-правила: повідомлення можна показати користувачу.</summary>
public sealed class BusinessRuleException(string message, Exception? inner = null) : Exception(message, inner);
