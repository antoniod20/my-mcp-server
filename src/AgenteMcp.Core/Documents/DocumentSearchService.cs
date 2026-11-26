using System.Numerics.Tensors;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AgenteMcp.Core.Documents;

public sealed record SearchHit(DocumentChunk Chunk, double Score, IReadOnlyList<string> MatchedBy);

/// <summary>
/// Hybrid retrieval over the contracts: BM25 keyword ranking, plus semantic ranking when an embedding
/// generator is configured, merged with Reciprocal Rank Fusion. Without embeddings it degrades to BM25 only.
/// The index is built in memory on first use: a few hundred chunks need no external vector database.
/// </summary>
public sealed class DocumentSearchService(
    IOptions<DocumentOptions> options,
    ILogger<DocumentSearchService> logger,
    IEmbeddingGenerator<string, Embedding<float>>? embeddingGenerator = null)
{
    private const int RrfK = 60;
    private const int CandidatesPerRetriever = 20;

    private readonly DocumentOptions _options = options.Value;
    private readonly SemaphoreSlim _buildLock = new(1, 1);
    private SearchIndex? _index;

    public int MaxResults => _options.MaxResults;

    public async Task<IReadOnlyList<SearchHit>> SearchAsync(string query, string? contractCode, int top, CancellationToken ct)
    {
        var index = await GetIndexAsync(ct);
        top = Math.Clamp(top, 1, _options.MaxResults);

        var allowed = Enumerable.Range(0, index.Chunks.Count)
            .Where(i => contractCode is null || index.Chunks[i].ContractCode.Equals(contractCode, StringComparison.OrdinalIgnoreCase))
            .ToHashSet();

        var rankings = new Dictionary<string, List<int>>();

        var bm25 = index.Keyword.Score(query);
        rankings["keyword"] = allowed.Where(i => bm25[i] > 0)
            .OrderByDescending(i => bm25[i]).Take(CandidatesPerRetriever).ToList();

        if (index.Vectors is not null && embeddingGenerator is not null)
        {
            try
            {
                var queryVector = await embeddingGenerator.GenerateVectorAsync(query, cancellationToken: ct);
                rankings["semantic"] = allowed
                    .Select(i => (i, similarity: TensorPrimitives.CosineSimilarity(queryVector.Span, index.Vectors[i].Span)))
                    .OrderByDescending(x => x.similarity).Take(CandidatesPerRetriever).Select(x => x.i).ToList();
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Query embedding failed, falling back to keyword search only.");
            }
        }

        // Reciprocal Rank Fusion: robust to the different score scales of BM25 and cosine similarity.
        var fused = new Dictionary<int, (double score, List<string> matchedBy)>();
        foreach (var (retriever, ranking) in rankings)
        {
            for (var rank = 0; rank < ranking.Count; rank++)
            {
                var entry = fused.GetValueOrDefault(ranking[rank], (score: 0d, matchedBy: new List<string>()));
                entry.score += 1.0 / (RrfK + rank + 1);
                entry.matchedBy.Add(retriever);
                fused[ranking[rank]] = entry;
            }
        }

        return fused
            .OrderByDescending(kv => kv.Value.score)
            .Take(top)
            .Select(kv => new SearchHit(index.Chunks[kv.Key], Math.Round(kv.Value.score, 4), kv.Value.matchedBy))
            .ToList();
    }

    private async Task<SearchIndex> GetIndexAsync(CancellationToken ct)
    {
        if (_index is not null)
            return _index;

        await _buildLock.WaitAsync(ct);
        try
        {
            return _index ??= await BuildIndexAsync(ct);
        }
        finally
        {
            _buildLock.Release();
        }
    }

    private async Task<SearchIndex> BuildIndexAsync(CancellationToken ct)
    {
        var folder = System.IO.Path.IsPathRooted(_options.Path)
            ? _options.Path
            : System.IO.Path.Combine(AppContext.BaseDirectory, _options.Path);

        if (!Directory.Exists(folder))
            throw new DirectoryNotFoundException($"Document folder not found: {folder}");

        var chunks = new List<DocumentChunk>();
        foreach (var file in Directory.EnumerateFiles(folder, "*.md").Order())
            chunks.AddRange(MarkdownChunker.Chunk(System.IO.Path.GetFileName(file), await File.ReadAllTextAsync(file, ct)));

        var keyword = new Bm25Index(chunks.Select(c => c.IndexedText));

        IReadOnlyList<ReadOnlyMemory<float>>? vectors = null;
        if (embeddingGenerator is not null)
        {
            try
            {
                var embeddings = await embeddingGenerator.GenerateAsync(chunks.Select(c => c.IndexedText), cancellationToken: ct);
                vectors = embeddings.Select(e => e.Vector).ToList();
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Embedding generation failed (is Ollama running?). Using keyword search only.");
            }
        }

        logger.LogInformation("Indexed {Chunks} chunks from {Folder} (semantic search: {Semantic}).",
            chunks.Count, folder, vectors is not null ? "on" : "off");

        return new SearchIndex(chunks, keyword, vectors);
    }

    private sealed record SearchIndex(
        IReadOnlyList<DocumentChunk> Chunks,
        Bm25Index Keyword,
        IReadOnlyList<ReadOnlyMemory<float>>? Vectors);
}
