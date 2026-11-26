using System.ComponentModel;
using System.Text.Json;
using AgenteMcp.Core.Data;
using Microsoft.Data.SqlClient;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace AgenteMcp.Core.Tools;

[McpServerToolType]
public sealed class DataTools(SqlQueryService sql)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    [McpServerTool(Name = "get_database_schema", Title = "Database schema", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("""
        Returns the tables and columns of the procurement database (suppliers, contracts, invoices),
        with data types and foreign keys. Call this before writing a query for query_data.
        """)]
    public async Task<CallToolResult> GetDatabaseSchema(CancellationToken cancellationToken)
    {
        var columns = await sql.GetSchemaAsync(cancellationToken);
        var tables = columns
            .GroupBy(c => c.Table)
            .Select(g => new
            {
                table = g.Key,
                columns = g.Select(c => new { name = c.Column, type = c.DataType, nullable = c.Nullable, references = c.References }),
            });

        return Success(JsonSerializer.Serialize(tables, Json));
    }

    [McpServerTool(Name = "query_data", Title = "Query procurement data", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("""
        Runs a single read-only T-SQL SELECT against the procurement database (Azure SQL) and returns the rows as JSON.
        Rules: one SELECT statement only (CTEs allowed), no INSERT/UPDATE/DELETE/DDL/EXEC, only tables from get_database_schema.
        Use T-SQL syntax (TOP instead of LIMIT, GETDATE(), DATEADD, DATEDIFF). Select only the columns you need and
        aggregate in SQL rather than fetching many rows. Results are capped; "truncated": true means more rows exist.
        If the query is rejected or fails, read the error, fix the query and retry.
        """)]
    public async Task<CallToolResult> QueryData(
        [Description("A single T-SQL SELECT statement.")] string query,
        CancellationToken cancellationToken)
    {
        var validation = sql.Validate(query);
        if (!validation.IsValid)
            return Error($"Query rejected by the safety check: {validation.Error}");

        try
        {
            var result = await sql.ExecuteReadOnlyAsync(query, cancellationToken);
            return Success(JsonSerializer.Serialize(new
            {
                columns = result.Columns,
                rows = result.Rows,
                rowCount = result.RowCount,
                truncated = result.Truncated,
            }, Json));
        }
        catch (SqlException ex)
        {
            // SQL errors (wrong column, bad conversion...) go back to the model so it can self-correct.
            return Error($"SQL error {ex.Number}: {ex.Message}");
        }
    }

    private static CallToolResult Success(string text) => new() { Content = [new TextContentBlock { Text = text }] };

    private static CallToolResult Error(string text) => new() { Content = [new TextContentBlock { Text = text }], IsError = true };
}
