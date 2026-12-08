using System.Data;
using Kpz.Lab2.Data.Entities;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;

namespace Kpz.Lab2.Ado;

/// <summary>
/// Закриття заявки однією ADO.NET-транзакцією. Змінюються чотири таблиці:
/// WorkItems (INSERT), Materials (UPDATE залишку), RequestMaterials (INSERT/UPDATE)
/// і ServiceRequests (статус і сума). Будь-яка помилка скасовує всі зміни.
/// </summary>
public sealed class AdoRequestCompletion(string connectionString, ILogger<AdoRequestCompletion> logger)
{
    public async Task<decimal> CompleteRequestAsync(
        int requestId,
        IReadOnlyList<WorkInput> works,
        IReadOnlyList<MaterialUsageInput> materials,
        CancellationToken ct)
    {
        // Перевірки, яким не потрібні дані з БД, — до початку транзакції.
        if (works.Count == 0)
            throw new BusinessRuleException("Не можна закрити заявку без жодної виконаної роботи.");
        if (materials.Any(m => m.Quantity <= 0))
            throw new BusinessRuleException("Кількість матеріалу має бути більшою за нуль.");

        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(ct);
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(ct);

        try
        {
            await EnsureCanBeCompletedAsync(connection, transaction, requestId, ct);

            foreach (var work in works)
                await InsertWorkItemAsync(connection, transaction, requestId, work, ct);

            foreach (var material in materials)
            {
                var unitPrice = await DecreaseStockAsync(connection, transaction, material, ct);
                await AddRequestMaterialAsync(connection, transaction, requestId, material, unitPrice, ct);
            }

            var total = await MarkCompletedAsync(connection, transaction, requestId, ct);

            await transaction.CommitAsync(ct);
            return total;
        }
        catch
        {
            try
            {
                // CancellationToken.None: скасування не повинно завадити відкату.
                await transaction.RollbackAsync(CancellationToken.None);
            }
            catch (Exception rollbackError)
            {
                // З'єднання вже втрачене — незафіксовану транзакцію відкотить сервер.
                logger.LogWarning(rollbackError, "Rollback failed.");
            }

            throw;
        }
    }

    private static async Task EnsureCanBeCompletedAsync(
        SqlConnection connection, SqlTransaction transaction, int requestId, CancellationToken ct)
    {
        // UPDLOCK: до кінця транзакції ніхто інший не почне закривати цю саму заявку.
        const string sql = "SELECT Status FROM ServiceRequests WITH (UPDLOCK) WHERE Id = @id;";

        await using var command = new SqlCommand(sql, connection, transaction);
        command.Parameters.Add("@id", SqlDbType.Int).Value = requestId;

        var status = await command.ExecuteScalarAsync(ct) as string
            ?? throw new BusinessRuleException($"Заявку {requestId} не знайдено.");

        if (status != nameof(RequestStatus.Assigned) && status != nameof(RequestStatus.InProgress))
            throw new BusinessRuleException($"Заявку {requestId} зі статусом {status} закрити не можна.");
    }

    private static async Task InsertWorkItemAsync(
        SqlConnection connection, SqlTransaction transaction, int requestId, WorkInput work, CancellationToken ct)
    {
        const string sql = """
            INSERT INTO WorkItems (RequestId, Description, Price)
            VALUES (@requestId, @description, @price);
            """;

        await using var command = new SqlCommand(sql, connection, transaction);
        command.Parameters.Add("@requestId", SqlDbType.Int).Value = requestId;
        command.Parameters.Add("@description", SqlDbType.NVarChar, 300).Value = work.Description;
        AddMoneyParameter(command, "@price", work.Price);

        await command.ExecuteNonQueryAsync(ct);
    }

    /// <summary>
    /// Атомарне списання: умова StockQuantity >= @qty перевіряється в тому самому UPDATE,
    /// тож два паралельні списання не заведуть залишок у мінус. Повертає ціну матеріалу.
    /// </summary>
    private static async Task<decimal> DecreaseStockAsync(
        SqlConnection connection, SqlTransaction transaction, MaterialUsageInput material, CancellationToken ct)
    {
        const string sql = """
            UPDATE Materials
            SET StockQuantity = StockQuantity - @qty
            OUTPUT INSERTED.UnitPrice
            WHERE Id = @materialId AND StockQuantity >= @qty;
            """;

        await using var command = new SqlCommand(sql, connection, transaction);
        command.Parameters.Add("@materialId", SqlDbType.Int).Value = material.MaterialId;
        command.Parameters.Add("@qty", SqlDbType.Int).Value = material.Quantity;

        // Жоден рядок не змінено — матеріалу немає або його бракує.
        return await command.ExecuteScalarAsync(ct) as decimal?
            ?? throw new BusinessRuleException(
                $"Недостатньо матеріалу {material.MaterialId} на складі (потрібно {material.Quantity}).");
    }

    private static async Task AddRequestMaterialAsync(
        SqlConnection connection, SqlTransaction transaction,
        int requestId, MaterialUsageInput material, decimal unitPrice, CancellationToken ct)
    {
        // Якщо матеріал уже записаний у заявку (у статусі InProgress), збільшуємо кількість.
        const string sql = """
            UPDATE RequestMaterials
            SET Quantity = Quantity + @qty
            WHERE RequestId = @requestId AND MaterialId = @materialId;

            IF @@ROWCOUNT = 0
                INSERT INTO RequestMaterials (RequestId, MaterialId, Quantity, UnitPrice)
                VALUES (@requestId, @materialId, @qty, @unitPrice);
            """;

        await using var command = new SqlCommand(sql, connection, transaction);
        command.Parameters.Add("@requestId", SqlDbType.Int).Value = requestId;
        command.Parameters.Add("@materialId", SqlDbType.Int).Value = material.MaterialId;
        command.Parameters.Add("@qty", SqlDbType.Int).Value = material.Quantity;
        AddMoneyParameter(command, "@unitPrice", unitPrice);

        await command.ExecuteNonQueryAsync(ct);
    }

    private static async Task<decimal> MarkCompletedAsync(
        SqlConnection connection, SqlTransaction transaction, int requestId, CancellationToken ct)
    {
        const string sql = """
            UPDATE ServiceRequests
            SET Status = 'Completed',
                TotalAmount =
                    (SELECT COALESCE(SUM(Price), 0) FROM WorkItems WHERE RequestId = @id)
                  + (SELECT COALESCE(SUM(Quantity * UnitPrice), 0) FROM RequestMaterials WHERE RequestId = @id)
            OUTPUT INSERTED.TotalAmount
            WHERE Id = @id;
            """;

        await using var command = new SqlCommand(sql, connection, transaction);
        command.Parameters.Add("@id", SqlDbType.Int).Value = requestId;

        return (decimal)(await command.ExecuteScalarAsync(ct))!;
    }

    private static void AddMoneyParameter(SqlCommand command, string name, decimal value)
    {
        var parameter = command.Parameters.Add(name, SqlDbType.Decimal);
        parameter.Precision = 18;
        parameter.Scale = 2;
        parameter.Value = value;
    }
}
