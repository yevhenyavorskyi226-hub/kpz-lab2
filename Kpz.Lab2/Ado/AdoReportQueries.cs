using System.Data;
using Kpz.Lab2.Data.Entities;
using Microsoft.Data.SqlClient;

namespace Kpz.Lab2.Ado;

/// <summary>Складні SQL-запити через ADO.NET: JOIN кількох таблиць і агрегування.</summary>
public sealed class AdoReportQueries(string connectionString)
{
    /// <summary>
    /// Розклад виїздів за період: JOIN ServiceRequests + Clients + Addresses + Technicians.
    /// Майстра приєднано через LEFT JOIN, бо нові заявки ще без майстра.
    /// </summary>
    public async Task<IReadOnlyList<ScheduleItemDto>> GetScheduleAsync(
        DateOnly from, DateOnly to, RequestStatus? status, CancellationToken ct)
    {
        const string sql = """
            SELECT r.Id, r.ScheduledDate, r.SlotStart, r.SlotEnd, r.Status,
                   c.FullName AS ClientName, c.Phone AS ClientPhone,
                   a.City, a.Street, a.Building, a.Apartment,
                   t.FullName AS TechnicianName
            FROM ServiceRequests AS r
            INNER JOIN Clients AS c ON c.Id = r.ClientId
            INNER JOIN Addresses AS a ON a.Id = r.AddressId
            LEFT JOIN Technicians AS t ON t.Id = r.TechnicianId
            WHERE r.ScheduledDate BETWEEN @from AND @to
              AND (@status IS NULL OR r.Status = @status)
            ORDER BY r.ScheduledDate, r.SlotStart, c.FullName;
            """;

        await using var connection = new SqlConnection(connectionString);
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.Add("@from", SqlDbType.Date).Value = from.ToDateTime(TimeOnly.MinValue);
        command.Parameters.Add("@to", SqlDbType.Date).Value = to.ToDateTime(TimeOnly.MinValue);
        command.Parameters.Add("@status", SqlDbType.NVarChar, 20).Value =
            status is null ? DBNull.Value : status.Value.ToString();

        await connection.OpenAsync(ct);
        await using var reader = await command.ExecuteReaderAsync(ct);

        var apartmentOrdinal = reader.GetOrdinal("Apartment");
        var technicianOrdinal = reader.GetOrdinal("TechnicianName");

        var items = new List<ScheduleItemDto>();
        while (await reader.ReadAsync(ct))
        {
            var address = $"{reader.GetString(reader.GetOrdinal("City"))}, " +
                          $"{reader.GetString(reader.GetOrdinal("Street"))} " +
                          $"{reader.GetString(reader.GetOrdinal("Building"))}";
            if (!reader.IsDBNull(apartmentOrdinal))
                address += $", кв. {reader.GetString(apartmentOrdinal)}";

            items.Add(new ScheduleItemDto(
                reader.GetInt32(reader.GetOrdinal("Id")),
                DateOnly.FromDateTime(reader.GetDateTime(reader.GetOrdinal("ScheduledDate"))),
                TimeOnly.FromTimeSpan(reader.GetTimeSpan(reader.GetOrdinal("SlotStart"))),
                TimeOnly.FromTimeSpan(reader.GetTimeSpan(reader.GetOrdinal("SlotEnd"))),
                Enum.Parse<RequestStatus>(reader.GetString(reader.GetOrdinal("Status"))),
                reader.GetString(reader.GetOrdinal("ClientName")),
                reader.GetString(reader.GetOrdinal("ClientPhone")),
                address,
                reader.IsDBNull(technicianOrdinal) ? null : reader.GetString(technicianOrdinal)));
        }

        return items;
    }

    /// <summary>
    /// Статистика майстрів: GROUP BY з COUNT, SUM і AVG.
    /// LEFT JOIN залишає майстрів без заявок (COUNT(r.Id) = 0).
    /// </summary>
    public async Task<IReadOnlyList<TechnicianStatsDto>> GetTechnicianStatsAsync(
        DateOnly since, CancellationToken ct)
    {
        const string sql = """
            SELECT t.Id, t.FullName, t.Specialization,
                   COUNT(r.Id) AS RequestCount,
                   SUM(CASE WHEN r.Status = 'Completed' THEN 1 ELSE 0 END) AS CompletedCount,
                   COALESCE(SUM(CASE WHEN r.Status = 'Completed' THEN r.TotalAmount END), 0) AS Revenue,
                   AVG(CASE WHEN r.Status = 'Completed' THEN r.TotalAmount END) AS AverageCheck
            FROM Technicians AS t
            LEFT JOIN ServiceRequests AS r
                   ON r.TechnicianId = t.Id AND r.ScheduledDate >= @since
            GROUP BY t.Id, t.FullName, t.Specialization
            ORDER BY Revenue DESC, t.FullName;
            """;

        await using var connection = new SqlConnection(connectionString);
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.Add("@since", SqlDbType.Date).Value = since.ToDateTime(TimeOnly.MinValue);

        await connection.OpenAsync(ct);
        await using var reader = await command.ExecuteReaderAsync(ct);

        var stats = new List<TechnicianStatsDto>();
        while (await reader.ReadAsync(ct))
        {
            // AVG без жодної закритої заявки повертає NULL.
            stats.Add(new TechnicianStatsDto(
                reader.GetInt32(0),
                reader.GetString(1),
                reader.GetString(2),
                reader.GetInt32(3),
                reader.GetInt32(4),
                reader.GetDecimal(5),
                reader.IsDBNull(6) ? null : reader.GetDecimal(6)));
        }

        return stats;
    }
}
