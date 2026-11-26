using AgenteMcp.Core.Data;
using AgenteMcp.Core.Documents;
using AgenteMcp.Core.Requests;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OllamaSharp;

namespace AgenteMcp.Core;

public static class ServiceCollectionExtensions
{
    /// <summary>Registers the services behind the MCP tools, shared by every host.</summary>
    public static IServiceCollection AddAgenteMcpCore(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<SqlOptions>()
            .Bind(configuration.GetSection(SqlOptions.SectionName))
            .Configure(o =>
            {
                // Also accept the standard ConnectionStrings:Sql (and its env var ConnectionStrings__Sql).
                if (string.IsNullOrWhiteSpace(o.ConnectionString))
                    o.ConnectionString = configuration.GetConnectionString("Sql") ?? "";
            })
            .Validate(o => !string.IsNullOrWhiteSpace(o.ConnectionString), "Missing SQL connection string (ConnectionStrings:Sql).")
            .ValidateOnStart();

        services.AddOptions<RequestOptions>()
            .Bind(configuration.GetSection(RequestOptions.SectionName))
            .Configure(o =>
            {
                if (string.IsNullOrWhiteSpace(o.ConnectionString))
                    o.ConnectionString = configuration.GetConnectionString("SqlWriter") ?? configuration.GetConnectionString("Sql") ?? "";
            })
            .Validate(o => !string.IsNullOrWhiteSpace(o.ConnectionString), "Missing SQL connection string for requests.")
            .ValidateOnStart();

        var documents = configuration.GetSection(DocumentOptions.SectionName);
        services.AddOptions<DocumentOptions>().Bind(documents);

        var embeddings = documents.GetSection("Embeddings").Get<EmbeddingOptions>() ?? new EmbeddingOptions();
        if (embeddings.Provider.Equals("Ollama", StringComparison.OrdinalIgnoreCase))
        {
            services.AddSingleton<IEmbeddingGenerator<string, Embedding<float>>>(
                _ => new OllamaApiClient(new Uri(embeddings.Endpoint), embeddings.Model));
        }

        services.AddSingleton<SqlQueryService>();
        services.AddSingleton<DocumentSearchService>();
        services.AddSingleton<RequestService>();
        return services;
    }
}
