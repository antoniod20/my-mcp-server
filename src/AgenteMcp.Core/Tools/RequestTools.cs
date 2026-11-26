using System.ComponentModel;
using System.Text.Json;
using AgenteMcp.Core.Requests;
using Microsoft.Data.SqlClient;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace AgenteMcp.Core.Tools;

[McpServerToolType]
public sealed class RequestTools(RequestService requests)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    [McpServerTool(Name = "create_request", Title = "Open contract review request", ReadOnly = false, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("""
        Opens a review request on an active contract in the procurement workflow and notifies the procurement team.
        This is an ACTION with side effects: call it only when the user explicitly asks to open/create a request.
        Only one open request per contract is allowed: if one already exists it is returned ("alreadyExisted": true)
        and nothing new is created. Get the contract code from query_data first.
        """)]
    public async Task<CallToolResult> CreateRequest(
        [Description("Contract code, e.g. CTR-2024-002.")] string contractCode,
        [Description("Short title of the request (max 200 characters), in Italian.")] string title,
        [Description("Why the review is needed, with the facts found (dates, values, clauses). Max 2000 characters, in Italian.")] string description,
        [Description("Priority: Low, Normal or High.")] string priority = "Normal",
        CancellationToken cancellationToken = default)
    {
        try
        {
            var request = await requests.CreateAsync(contractCode, title, description, priority, cancellationToken);
            return new() { Content = [new TextContentBlock { Text = JsonSerializer.Serialize(request, Json) }] };
        }
        catch (Exception ex) when (ex is RequestValidationException or SqlException)
        {
            return new() { Content = [new TextContentBlock { Text = $"Request not created: {ex.Message}" }], IsError = true };
        }
    }
}
