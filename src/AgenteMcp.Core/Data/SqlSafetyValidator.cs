using Microsoft.SqlServer.TransactSql.ScriptDom;

namespace AgenteMcp.Core.Data;

public sealed record SqlValidationResult(bool IsValid, string? Error)
{
    public static readonly SqlValidationResult Ok = new(true, null);
    public static SqlValidationResult Fail(string error) => new(false, error);
}

/// <summary>
/// First line of defence for model-generated SQL: parses the text with the real T-SQL parser
/// (no regex) and accepts only a single read-only SELECT on the allowed schemas.
/// The second line of defence is the database itself: the server connects with an identity
/// that only has db_datareader, and every query runs inside a transaction that is rolled back.
/// </summary>
public sealed class SqlSafetyValidator(IEnumerable<string> allowedSchemas)
{
    private readonly HashSet<string> _allowedSchemas = new(allowedSchemas, StringComparer.OrdinalIgnoreCase);

    public SqlValidationResult Validate(string sql)
    {
        if (string.IsNullOrWhiteSpace(sql))
            return SqlValidationResult.Fail("The query is empty.");

        var parser = new TSql170Parser(initialQuotedIdentifiers: true);
        var fragment = parser.Parse(new StringReader(sql), out var errors);

        if (errors.Count > 0)
            return SqlValidationResult.Fail(
                "Syntax error: " + string.Join("; ", errors.Select(e => $"line {e.Line}, col {e.Column}: {e.Message}")));

        var statements = ((TSqlScript)fragment).Batches.SelectMany(b => b.Statements).ToList();

        if (statements.Count != 1)
            return SqlValidationResult.Fail($"Exactly one statement is allowed, found {statements.Count}.");

        if (statements[0] is not SelectStatement select)
            return SqlValidationResult.Fail($"Only SELECT statements are allowed, found {statements[0].GetType().Name}.");

        if (select.Into is not null)
            return SqlValidationResult.Fail("SELECT ... INTO is not allowed.");

        var visitor = new ForbiddenConstructVisitor(_allowedSchemas);
        select.Accept(visitor);

        return visitor.Error is null ? SqlValidationResult.Ok : SqlValidationResult.Fail(visitor.Error);
    }

    private sealed class ForbiddenConstructVisitor(HashSet<string> allowedSchemas) : TSqlFragmentVisitor
    {
        public string? Error { get; private set; }

        public override void Visit(TSqlFragment node)
        {
            if (Error is not null)
                return;

            switch (node)
            {
                // OPENROWSET, OPENQUERY, OPENDATASOURCE: reach outside the database.
                case OpenRowsetTableReference or BulkOpenRowset or InternalOpenRowset
                    or OpenQueryTableReference or AdHocTableReference:
                    Error = "External data access (OPENROWSET/OPENQUERY/OPENDATASOURCE) is not allowed.";
                    break;

                // NEXT VALUE FOR advances a sequence: a write hidden inside a SELECT.
                case NextValueForExpression:
                    Error = "NEXT VALUE FOR is not allowed.";
                    break;

                case SchemaObjectName { ServerIdentifier: not null } or SchemaObjectName { DatabaseIdentifier: not null }:
                    Error = "Cross-database and linked-server references are not allowed.";
                    break;

                case NamedTableReference { SchemaObject.SchemaIdentifier: { } schema }
                    when !allowedSchemas.Contains(schema.Value):
                    Error = $"Schema '{schema.Value}' is not allowed. Allowed schemas: {string.Join(", ", allowedSchemas)}.";
                    break;
            }
        }
    }
}
