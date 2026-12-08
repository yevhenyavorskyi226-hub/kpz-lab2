using System.Data;
using Microsoft.Data.SqlClient;

namespace Kpz.Lab2.Ado;

/// <summary>
/// CRUD для двох пов'язаних сутностей — Clients та Addresses — через ADO.NET.
/// Кожен метод відкриває власне з'єднання (його повертає в пул Dispose)
/// і передає всі значення параметрами.
/// </summary>
public sealed class AdoClientRepository(string connectionString)
{
    // Номери помилок SQL Server: порушення UNIQUE та FOREIGN KEY.
    private const int UniqueViolation = 2627;
    private const int UniqueIndexViolation = 2601;
    private const int ForeignKeyViolation = 547;

    // ---------- Clients ----------

    public async Task<int> AddClientAsync(string fullName, string phone, string? email, CancellationToken ct)
    {
        const string sql = """
            INSERT INTO Clients (FullName, Phone, Email)
            OUTPUT INSERTED.Id
            VALUES (@fullName, @phone, @email);
            """;

        await using var connection = new SqlConnection(connectionString);
        await using var command = new SqlCommand(sql, connection);
        AddClientParameters(command, fullName, phone, email);

        await connection.OpenAsync(ct);
        try
        {
            return Convert.ToInt32(await command.ExecuteScalarAsync(ct));
        }
        catch (SqlException ex) when (ex.Number is UniqueViolation or UniqueIndexViolation)
        {
            throw new BusinessRuleException($"Клієнт з телефоном {phone} уже існує.", ex);
        }
    }

    public async Task<ClientDto?> GetClientAsync(int id, CancellationToken ct)
    {
        const string sql = "SELECT Id, FullName, Phone, Email FROM Clients WHERE Id = @id;";

        await using var connection = new SqlConnection(connectionString);
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.Add("@id", SqlDbType.Int).Value = id;

        await connection.OpenAsync(ct);
        await using var reader = await command.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct) ? ReadClient(reader) : null;
    }

    /// <summary>Список клієнтів з необов'язковим пошуком за ім'ям або телефоном.</summary>
    public async Task<IReadOnlyList<ClientDto>> GetClientsAsync(string? search, CancellationToken ct)
    {
        const string sql = """
            SELECT Id, FullName, Phone, Email
            FROM Clients
            WHERE @search IS NULL OR FullName LIKE @search OR Phone LIKE @search
            ORDER BY FullName, Id;
            """;

        await using var connection = new SqlConnection(connectionString);
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.Add("@search", SqlDbType.NVarChar, 152).Value =
            string.IsNullOrWhiteSpace(search) ? DBNull.Value : $"%{search}%";

        await connection.OpenAsync(ct);
        await using var reader = await command.ExecuteReaderAsync(ct);

        var clients = new List<ClientDto>();
        while (await reader.ReadAsync(ct))
            clients.Add(ReadClient(reader));
        return clients;
    }

    public async Task<bool> UpdateClientAsync(ClientDto client, CancellationToken ct)
    {
        const string sql = """
            UPDATE Clients
            SET FullName = @fullName, Phone = @phone, Email = @email
            WHERE Id = @id;
            """;

        await using var connection = new SqlConnection(connectionString);
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.Add("@id", SqlDbType.Int).Value = client.Id;
        AddClientParameters(command, client.FullName, client.Phone, client.Email);

        await connection.OpenAsync(ct);
        try
        {
            // 0 змінених рядків — клієнта з таким Id немає.
            return await command.ExecuteNonQueryAsync(ct) > 0;
        }
        catch (SqlException ex) when (ex.Number is UniqueViolation or UniqueIndexViolation)
        {
            throw new BusinessRuleException($"Телефон {client.Phone} уже належить іншому клієнту.", ex);
        }
    }

    /// <summary>
    /// Адреси клієнта видаляються каскадно, а клієнта із заявками видалити не можна
    /// (FK Restrict) — у такому разі SQL Server повертає помилку 547.
    /// </summary>
    public async Task<DeleteResult> DeleteClientAsync(int id, CancellationToken ct)
    {
        const string sql = "DELETE FROM Clients WHERE Id = @id;";
        return await DeleteAsync(sql, id, ct);
    }

    // ---------- Addresses ----------

    public async Task<int> AddAddressAsync(AddressDto address, CancellationToken ct)
    {
        const string sql = """
            INSERT INTO Addresses (ClientId, City, Street, Building, Apartment)
            OUTPUT INSERTED.Id
            VALUES (@clientId, @city, @street, @building, @apartment);
            """;

        await using var connection = new SqlConnection(connectionString);
        await using var command = new SqlCommand(sql, connection);
        AddAddressParameters(command, address);

        await connection.OpenAsync(ct);
        try
        {
            return Convert.ToInt32(await command.ExecuteScalarAsync(ct));
        }
        catch (SqlException ex) when (ex.Number == ForeignKeyViolation)
        {
            throw new BusinessRuleException($"Клієнта з Id = {address.ClientId} не існує.", ex);
        }
    }

    public async Task<IReadOnlyList<AddressDto>> GetAddressesAsync(int clientId, CancellationToken ct)
    {
        const string sql = """
            SELECT Id, ClientId, City, Street, Building, Apartment
            FROM Addresses
            WHERE ClientId = @clientId
            ORDER BY City, Street, Building;
            """;

        await using var connection = new SqlConnection(connectionString);
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.Add("@clientId", SqlDbType.Int).Value = clientId;

        await connection.OpenAsync(ct);
        await using var reader = await command.ExecuteReaderAsync(ct);

        var idOrdinal = reader.GetOrdinal("Id");
        var clientIdOrdinal = reader.GetOrdinal("ClientId");
        var cityOrdinal = reader.GetOrdinal("City");
        var streetOrdinal = reader.GetOrdinal("Street");
        var buildingOrdinal = reader.GetOrdinal("Building");
        var apartmentOrdinal = reader.GetOrdinal("Apartment");

        var addresses = new List<AddressDto>();
        while (await reader.ReadAsync(ct))
        {
            addresses.Add(new AddressDto(
                reader.GetInt32(idOrdinal),
                reader.GetInt32(clientIdOrdinal),
                reader.GetString(cityOrdinal),
                reader.GetString(streetOrdinal),
                reader.GetString(buildingOrdinal),
                reader.IsDBNull(apartmentOrdinal) ? null : reader.GetString(apartmentOrdinal)));
        }

        return addresses;
    }

    public async Task<bool> UpdateAddressAsync(AddressDto address, CancellationToken ct)
    {
        // ClientId не змінюється: адресу не можна "перенести" іншому клієнту.
        const string sql = """
            UPDATE Addresses
            SET City = @city, Street = @street, Building = @building, Apartment = @apartment
            WHERE Id = @id AND ClientId = @clientId;
            """;

        await using var connection = new SqlConnection(connectionString);
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.Add("@id", SqlDbType.Int).Value = address.Id;
        AddAddressParameters(command, address);

        await connection.OpenAsync(ct);
        return await command.ExecuteNonQueryAsync(ct) > 0;
    }

    /// <summary>Адресу, на яку є заявки, видалити не можна (FK Restrict).</summary>
    public async Task<DeleteResult> DeleteAddressAsync(int id, CancellationToken ct)
    {
        const string sql = "DELETE FROM Addresses WHERE Id = @id;";
        return await DeleteAsync(sql, id, ct);
    }

    // ---------- спільне ----------

    private async Task<DeleteResult> DeleteAsync(string sql, int id, CancellationToken ct)
    {
        await using var connection = new SqlConnection(connectionString);
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.Add("@id", SqlDbType.Int).Value = id;

        await connection.OpenAsync(ct);
        try
        {
            return await command.ExecuteNonQueryAsync(ct) > 0 ? DeleteResult.Deleted : DeleteResult.NotFound;
        }
        catch (SqlException ex) when (ex.Number == ForeignKeyViolation)
        {
            return DeleteResult.HasDependencies;
        }
    }

    private static ClientDto ReadClient(SqlDataReader reader) => new(
        reader.GetInt32(0),
        reader.GetString(1),
        reader.GetString(2),
        reader.IsDBNull(3) ? null : reader.GetString(3));

    private static void AddClientParameters(SqlCommand command, string fullName, string phone, string? email)
    {
        command.Parameters.Add("@fullName", SqlDbType.NVarChar, 150).Value = fullName;
        command.Parameters.Add("@phone", SqlDbType.NVarChar, 20).Value = phone;
        command.Parameters.Add("@email", SqlDbType.NVarChar, 256).Value = (object?)email ?? DBNull.Value;
    }

    private static void AddAddressParameters(SqlCommand command, AddressDto address)
    {
        command.Parameters.Add("@clientId", SqlDbType.Int).Value = address.ClientId;
        command.Parameters.Add("@city", SqlDbType.NVarChar, 100).Value = address.City;
        command.Parameters.Add("@street", SqlDbType.NVarChar, 150).Value = address.Street;
        command.Parameters.Add("@building", SqlDbType.NVarChar, 20).Value = address.Building;
        command.Parameters.Add("@apartment", SqlDbType.NVarChar, 20).Value =
            (object?)address.Apartment ?? DBNull.Value;
    }
}
