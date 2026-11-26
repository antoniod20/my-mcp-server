namespace AgenteMcp.Core.Documents;

public sealed class DocumentOptions
{
    public const string SectionName = "Documents";

    /// <summary>Folder with the Markdown contracts. Relative paths are resolved from the application folder.</summary>
    public string Path { get; set; } = "data/contracts";

    public int MaxResults { get; set; } = 10;

    public EmbeddingOptions Embeddings { get; set; } = new();
}

public sealed class EmbeddingOptions
{
    /// <summary>"None" (keyword search only) or "Ollama" (hybrid keyword + semantic search).</summary>
    public string Provider { get; set; } = "None";

    public string Endpoint { get; set; } = "http://localhost:11434";

    /// <summary>A multilingual embedding model, since the contracts are in Italian.</summary>
    public string Model { get; set; } = "embeddinggemma";
}
