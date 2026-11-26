using System.Data;
using System.Text.Json;
using AgenteMcp.Core.Data;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AgenteMcp.Core.Requests;

public sealed class RequestOptions
{
    public const string SectionName = "Requests";

    /// <summary>Connection string for writes. Defaults to ConnectionStrings:SqlWriter, then ConnectionStrings:Sql.</summary>
    public string ConnectionString { get; set; } = "";

    /// <summary>Database user to impersonate for writes, e.g. "mcp_writer" (INSERT on ReviewRequests only).</summary>
    public string? ImpersonateUser { get; set; }

    /// <summary>Folder where notifications for the procurement team are written (stands in for e-mail/Teams).</summary>
    public string OutboxPath { get; set; } = "outbox";
}

public static class RequestPriorities
{
    public static readonly string[] All = ["Low", "Normal", "High"];
}

public sealed record ReviewRequest(
    int RequestId,
    string ContractCode,
    string Supplier,
    string Title,
    string Priority,
    string Status,
    DateTime CreatedAtUtc,
    bool AlreadyExisted,
    string? NotificationFile);

public sealed class RequestValidationException(string message) : Exception(message);

public sealed class RequestService(IOptions<RequestOptions> options, ILogger<RequestService> logger)
{
    private const int UniqueViolation = 2601;
    private readonly RequestOptions _options = options.Value;

    /// <summary>
    /// Opens a review request on a contract. Idempotent: if an open request already exists for the contract,
    /// it is returned instead of creating a duplicate (enforced by a filtered unique index in the database too).
    /// </summary>
    public async Task<ReviewRequest> CreateAsync(string contractCode, string title, string description, string priority, CancellationToken ct)
    {
        contractCode = contractCode.Trim();
        title = title.Trim();
        description = description.Trim();
        priority = RequestPriorities.All.FirstOrDefault(p => p.Equals(priority.Trim(), StringComparison.OrdinalIgnoreCase))
            ?? throw new RequestValidationException($"Invalid priority '{priority}'. Allowed: {string.Join(", ", RequestPriorities.All)}.");

        if (title.Length is 0 or > 200)
            throw new RequestValidationException("The title is required and must be at most 200 characters.");
        if (description.Length is 0 or > 2000)
            throw new RequestValidationException("The description is required and must be at most 2000 characters.");

        await using var connection = new SqlConnection(_options.ConnectionString);
        await connection.OpenAsync(ct);
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(IsolationLevel.Serializable, ct);

        ReviewRequest request;
        await SqlImpersonation.ExecuteAsAsync(connection, transaction, _options.ImpersonateUser, ct);
        try
        {
            var contract = await FindContractAsync(connection, transaction, contractCode, ct)
                ?? throw new RequestValidationException($"Unknown contract code '{contractCode}'. Look it up with query_data first.");

            if (contract.Status != "Active")
                throw new RequestValidationException($"Contract {contractCode} is '{contract.Status}': review requests can only be opened on active contracts.");

            var existing = await FindOpenRequestAsync(connection, transaction, contract.ContractId, ct);
            if (existing is not null)
            {
                request = existing with { AlreadyExisted = true };
            }
            else
            {
                try
                {
                    request = await InsertAsync(connection, transaction, contract.ContractId, title, description, priority, ct);
                }
                catch (SqlException ex) when (ex.Number == UniqueViolation)
                {
                    // A concurrent call created it first: return that one.
                    request = (await FindOpenRequestAsync(connection, transaction, contract.ContractId, ct))! with { AlreadyExisted = true };
                }
            }
        }
        finally
        {
            await SqlImpersonation.RevertAsync(connection, transaction, _options.ImpersonateUser);
        }

        await transaction.CommitAsync(ct);

        if (request.AlreadyExisted)
        {
            logger.LogInformation("create_request: open request {RequestId} already exists for {ContractCode}.", request.RequestId, request.ContractCode);
            return request;
        }

        logger.LogInformation("create_request: created request {RequestId} for {ContractCode}.", request.RequestId, request.ContractCode);
        return request with { NotificationFile = await WriteNotificationAsync(request, description, ct) };
    }

    private static async Task<(int ContractId, string Status)?> FindContractAsync(
        SqlConnection connection, SqlTransaction transaction, string contractCode, CancellationToken ct)
    {
        await using var command = new SqlCommand(
            "SELECT ContractId, Status FROM dbo.Contracts WHERE ContractCode = @code;", connection, transaction);
        command.Parameters.Add("@code", SqlDbType.VarChar, 20).Value = contractCode;

        await using var reader = await command.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct) ? (reader.GetInt32(0), reader.GetString(1)) : null;
    }

    private const string RequestColumns = """
        r.RequestId, c.ContractCode, s.Name, r.Title, r.Priority, r.Status, r.CreatedAtUtc
        FROM dbo.ReviewRequests r
        JOIN dbo.Contracts c ON c.ContractId = r.ContractId
        JOIN dbo.Suppliers s ON s.SupplierId = c.SupplierId
        """;

    private static async Task<ReviewRequest?> FindOpenRequestAsync(
        SqlConnection connection, SqlTransaction transaction, int contractId, CancellationToken ct)
    {
        await using var command = new SqlCommand(
            $"SELECT {RequestColumns} WHERE r.ContractId = @contractId AND r.Status = 'Open';", connection, transaction);
        command.Parameters.Add("@contractId", SqlDbType.Int).Value = contractId;

        await using var reader = await command.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct) ? Read(reader) : null;
    }

    private static async Task<ReviewRequest> InsertAsync(
        SqlConnection connection, SqlTransaction transaction, int contractId, string title, string description, string priority, CancellationToken ct)
    {
        await using var insert = new SqlCommand("""
            INSERT INTO dbo.ReviewRequests (ContractId, Title, Description, Priority)
            OUTPUT INSERTED.RequestId
            VALUES (@contractId, @title, @description, @priority);
            """, connection, transaction);
        insert.Parameters.Add("@contractId", SqlDbType.Int).Value = contractId;
        insert.Parameters.Add("@title", SqlDbType.NVarChar, 200).Value = title;
        insert.Parameters.Add("@description", SqlDbType.NVarChar, 2000).Value = description;
        insert.Parameters.Add("@priority", SqlDbType.VarChar, 10).Value = priority;
        var requestId = (int)(await insert.ExecuteScalarAsync(ct))!;

        await using var select = new SqlCommand($"SELECT {RequestColumns} WHERE r.RequestId = @id;", connection, transaction);
        select.Parameters.Add("@id", SqlDbType.Int).Value = requestId;
        await using var reader = await select.ExecuteReaderAsync(ct);
        await reader.ReadAsync(ct);
        return Read(reader);
    }

    private static ReviewRequest Read(SqlDataReader reader) => new(
        reader.GetInt32(0), reader.GetString(1), reader.GetString(2), reader.GetString(3),
        reader.GetString(4), reader.GetString(5), reader.GetDateTime(6), AlreadyExisted: false, NotificationFile: null);

    private async Task<string> WriteNotificationAsync(ReviewRequest request, string description, CancellationToken ct)
    {
        var folder = Path.IsPathRooted(_options.OutboxPath)
            ? _options.OutboxPath
            : Path.Combine(AppContext.BaseDirectory, _options.OutboxPath);
        Directory.CreateDirectory(folder);

        var file = Path.Combine(folder, $"REQ-{request.RequestId:D5}.json");
        var notification = new
        {
            to = "ufficio.acquisti@cometa.example",
            subject = $"[Revisione contratto] {request.ContractCode} - {request.Supplier} ({request.Priority})",
            request.RequestId,
            request.ContractCode,
            request.Supplier,
            request.Title,
            description,
            request.Priority,
            request.CreatedAtUtc,
        };
        await File.WriteAllTextAsync(file, JsonSerializer.Serialize(notification, new JsonSerializerOptions { WriteIndented = true }), ct);
        return file;
    }
}
