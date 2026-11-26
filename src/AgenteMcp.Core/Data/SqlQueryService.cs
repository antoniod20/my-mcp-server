using System.Data;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AgenteMcp.Core.Data;

public sealed record QueryResult(IReadOnlyList<string> Columns, IReadOnlyList<object?[]> Rows, bool Truncated)
{
    public int RowCount => Rows.Count;
}

public sealed record SchemaColumn(string Table, string Column, string DataType, bool Nullable, string? References);

public sealed class SqlQueryService(IOptions<SqlOptions> options, ILogger<SqlQueryService> logger)
{
    private readonly SqlOptions _options = options.Value;

    public SqlValidationResult Validate(string sql) => new SqlSafetyValidator(_options.AllowedSchemas).Validate(sql);

    /// <summary>Runs an already validated SELECT as the read-only user, inside a transaction that is always rolled back.</summary>
    public Task<QueryResult> ExecuteReadOnlyAsync(string sql, CancellationToken ct)
    {
        logger.LogInformation("query_data executing: {Sql}", sql);

        return RunReadOnlyAsync(async (connection, transaction) =>
        {
            await using var command = new SqlCommand(sql, connection, transaction)
            {
                CommandTimeout = _options.CommandTimeoutSeconds,
            };
            await using var reader = await command.ExecuteReaderAsync(ct);

            var columns = Enumerable.Range(0, reader.FieldCount).Select(reader.GetName).ToList();
            var rows = new List<object?[]>();
            var truncated = false;

            while (await reader.ReadAsync(ct))
            {
                if (rows.Count == _options.MaxRows)
                {
                    truncated = true;
                    break;
                }

                var values = new object[reader.FieldCount];
                reader.GetValues(values);
                rows.Add(values.Select(v => v is DBNull ? null : v).ToArray());
            }

            return new QueryResult(columns, rows, truncated);
        }, ct);
    }

    /// <summary>Tables, columns and foreign keys of the allowed schemas, so the agent can write correct SQL.</summary>
    public async Task<IReadOnlyList<SchemaColumn>> GetSchemaAsync(CancellationToken ct)
    {
        const string sql = """
            SELECT c.TABLE_SCHEMA + '.' + c.TABLE_NAME AS TableName,
                   c.COLUMN_NAME,
                   c.DATA_TYPE + CASE
                       WHEN c.DATA_TYPE IN ('decimal', 'numeric')
                           THEN CONCAT('(', c.NUMERIC_PRECISION, ',', c.NUMERIC_SCALE, ')')
                       WHEN c.CHARACTER_MAXIMUM_LENGTH = -1 THEN '(max)'
                       ELSE COALESCE('(' + CAST(c.CHARACTER_MAXIMUM_LENGTH AS varchar(10)) + ')', '')
                   END,
                   CASE c.IS_NULLABLE WHEN 'YES' THEN 1 ELSE 0 END,
                   fk.Ref
            FROM INFORMATION_SCHEMA.COLUMNS c
            JOIN INFORMATION_SCHEMA.TABLES t
              ON t.TABLE_SCHEMA = c.TABLE_SCHEMA AND t.TABLE_NAME = c.TABLE_NAME AND t.TABLE_TYPE = 'BASE TABLE'
            OUTER APPLY (
                SELECT TOP 1 OBJECT_SCHEMA_NAME(fkc.referenced_object_id) + '.' + OBJECT_NAME(fkc.referenced_object_id)
                             + '.' + COL_NAME(fkc.referenced_object_id, fkc.referenced_column_id) AS Ref
                FROM sys.foreign_key_columns fkc
                WHERE fkc.parent_object_id = OBJECT_ID(QUOTENAME(c.TABLE_SCHEMA) + '.' + QUOTENAME(c.TABLE_NAME))
                  AND COL_NAME(fkc.parent_object_id, fkc.parent_column_id) = c.COLUMN_NAME
            ) fk
            WHERE c.TABLE_SCHEMA IN (SELECT value FROM STRING_SPLIT(@schemas, ','))
            ORDER BY c.TABLE_SCHEMA, c.TABLE_NAME, c.ORDINAL_POSITION;
            """;

        // Runs as the read-only user too: the agent only sees the tables it is actually allowed to query.
        return await RunReadOnlyAsync(async (connection, transaction) =>
        {
            await using var command = new SqlCommand(sql, connection, transaction) { CommandTimeout = _options.CommandTimeoutSeconds };
            command.Parameters.AddWithValue("@schemas", string.Join(',', _options.AllowedSchemas));

            var result = new List<SchemaColumn>();
            await using var reader = await command.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                result.Add(new SchemaColumn(
                    reader.GetString(0),
                    reader.GetString(1),
                    reader.GetString(2),
                    reader.GetInt32(3) == 1,
                    reader.IsDBNull(4) ? null : reader.GetString(4)));
            }

            return (IReadOnlyList<SchemaColumn>)result;
        }, ct);
    }

    private async Task<T> RunReadOnlyAsync<T>(Func<SqlConnection, SqlTransaction, Task<T>> body, CancellationToken ct)
    {
        await using var connection = new SqlConnection(_options.ConnectionString);
        await connection.OpenAsync(ct);
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);

        try
        {
            await SqlImpersonation.ExecuteAsAsync(connection, transaction, _options.ImpersonateUser, ct);
            try
            {
                return await body(connection, transaction);
            }
            finally
            {
                await SqlImpersonation.RevertAsync(connection, transaction, _options.ImpersonateUser);
            }
        }
        finally
        {
            // A severe SQL error may already have rolled back the transaction (Connection is then null).
            if (transaction.Connection is not null)
                await transaction.RollbackAsync(CancellationToken.None);
        }
    }
}
