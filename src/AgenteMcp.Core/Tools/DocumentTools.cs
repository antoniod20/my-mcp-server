using System.ComponentModel;
using System.Text.Json;
using AgenteMcp.Core.Documents;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace AgenteMcp.Core.Tools;

[McpServerToolType]
public sealed class DocumentTools(DocumentSearchService search)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    [McpServerTool(Name = "search_documents", Title = "Search contract documents", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("""
        Searches the full text of the supplier contracts (in Italian) and returns the most relevant clauses:
        renewal and cancellation terms, notice periods, price revisions, SLAs and penalties, termination, data protection.
        Use it for questions about WHAT a contract says; use query_data for numbers, dates and lists.
        Each result has contractCode, documentName and section: cite them in the answer.
        To read the clauses of a specific contract, pass its contractCode (e.g. "CTR-2024-002", from query_data).
        Write the query in Italian with the key terms, e.g. "rinnovo tacito disdetta preavviso".
        """)]
    public async Task<CallToolResult> SearchDocuments(
        [Description("What to look for, in Italian.")] string query,
        [Description("Optional contract code to restrict the search to one contract, e.g. CTR-2024-002.")] string? contractCode = null,
        [Description("Number of passages to return (1-10).")] int top = 5,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(query))
            return new() { Content = [new TextContentBlock { Text = "The query is empty." }], IsError = true };

        var hits = await search.SearchAsync(query, string.IsNullOrWhiteSpace(contractCode) ? null : contractCode.Trim(), top, cancellationToken);

        var payload = new
        {
            resultCount = hits.Count,
            results = hits.Select(h => new
            {
                contractCode = h.Chunk.ContractCode,
                supplier = h.Chunk.Supplier,
                documentName = h.Chunk.DocumentName,
                section = h.Chunk.Section,
                text = h.Chunk.Text,
                score = h.Score,
                matchedBy = h.MatchedBy,
            }),
            hint = hits.Count == 0
                ? "No matching passage. Try different Italian keywords or check the contract code with query_data."
                : null,
        };

        return new() { Content = [new TextContentBlock { Text = JsonSerializer.Serialize(payload, Json) }] };
    }
}
