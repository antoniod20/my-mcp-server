using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;

namespace AgenteMcp.Core.Data;

/// <summary>
/// Least privilege without passwords: the server connects with Windows authentication, then switches to a
/// database user without login (mcp_reader / mcp_writer) that only has the permissions the tool needs.
/// The database, not just our code, enforces what each tool can do.
/// </summary>
internal static partial class SqlImpersonation
{
    [GeneratedRegex("^[A-Za-z_][A-Za-z0-9_]{0,127}$")]
    private static partial Regex ValidUserName();

    public static async Task ExecuteAsAsync(SqlConnection connection, SqlTransaction transaction, string? user, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(user))
            return;

        // EXECUTE AS does not accept parameters: the name comes from configuration and is strictly validated.
        if (!ValidUserName().IsMatch(user))
            throw new InvalidOperationException($"Invalid database user name for impersonation: '{user}'.");

        await using var command = new SqlCommand($"EXECUTE AS USER = N'{user}';", connection, transaction);
        await command.ExecuteNonQueryAsync(ct);
    }

    public static async Task RevertAsync(SqlConnection connection, SqlTransaction transaction, string? user)
    {
        if (string.IsNullOrWhiteSpace(user))
            return;

        try
        {
            await using var command = new SqlCommand("REVERT;", connection, transaction.Connection is null ? null : transaction);
            await command.ExecuteNonQueryAsync(CancellationToken.None);
        }
        catch (Exception ex) when (ex is SqlException or InvalidOperationException)
        {
            // Never hand back to the pool a connection that might still run as another user.
            SqlConnection.ClearPool(connection);
        }
    }
}
