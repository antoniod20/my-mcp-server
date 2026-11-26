namespace AgenteMcp.Core.Data;

public sealed class SqlOptions
{
    public const string SectionName = "Sql";

    /// <summary>Connection string. Prefer Windows/integrated authentication to passwords.</summary>
    public string ConnectionString { get; set; } = "";

    /// <summary>Database user (without login) to impersonate for queries, e.g. "mcp_reader". Empty = no impersonation.</summary>
    public string? ImpersonateUser { get; set; }

    /// <summary>Max rows returned to the agent; anything beyond is truncated.</summary>
    public int MaxRows { get; set; } = 200;

    public int CommandTimeoutSeconds { get; set; } = 15;

    /// <summary>Schemas the agent may query. Everything else (sys, INFORMATION_SCHEMA, ...) is rejected.</summary>
    public string[] AllowedSchemas { get; set; } = ["dbo"];
}
