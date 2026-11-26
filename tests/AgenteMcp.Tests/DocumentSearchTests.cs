using AgenteMcp.Core.Documents;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace AgenteMcp.Tests;

public class DocumentSearchTests
{
    private static readonly DocumentSearchService Search = new(
        Options.Create(new DocumentOptions { Path = Path.Combine(FindRepoRoot(), "data", "contracts") }),
        NullLogger<DocumentSearchService>.Instance);

    // Retrieval evaluation: for each question, the contract that must come first.
    [Theory]
    [InlineData("rinnovo tacito di 36 mesi con penale per recesso anticipato", "CTR-2023-008")]
    [InlineData("proroga tecnica in attesa della procedura competitiva", "CTR-2024-002")]
    [InlineData("al rinnovo il prezzo diventa variabile indicizzato al PUN", "CTR-2021-006")]
    [InlineData("obiettivi RPO e RTO del disaster recovery", "CTR-2024-009")]
    [InlineData("non conformità HACCP nella mensa", "CTR-2024-010")]
    [InlineData("conguaglio true-up sugli utenti attivi", "CTR-2025-011")]
    [InlineData("risoluzione se la puntualità OTD resta sotto il 92%", "CTR-2026-013")]
    [InlineData("opzione di rinnovo esercitabile dal solo Committente", "CTR-2024-004")]
    public async Task Finds_the_right_contract_first(string query, string expectedContract)
    {
        var hits = await Search.SearchAsync(query, contractCode: null, top: 3, CancellationToken.None);

        Assert.NotEmpty(hits);
        Assert.Equal(expectedContract, hits[0].Chunk.ContractCode);
    }

    [Fact]
    public async Task Contract_filter_returns_only_that_contract_and_the_renewal_clause_first()
    {
        var hits = await Search.SearchAsync("rinnovo e disdetta", "CTR-2024-002", top: 5, CancellationToken.None);

        Assert.All(hits, h => Assert.Equal("CTR-2024-002", h.Chunk.ContractCode));
        Assert.Equal("Rinnovo e disdetta", hits[0].Chunk.Section);
    }

    [Fact]
    public async Task Unrelated_query_returns_nothing()
    {
        var hits = await Search.SearchAsync("xyzzy quantistico", null, 5, CancellationToken.None);
        Assert.Empty(hits);
    }

    [Fact]
    public void Chunker_splits_sections_and_reads_front_matter()
    {
        const string markdown = """
            ---
            contract_code: CTR-1
            supplier: ACME
            title: Test
            ---

            # CTR-1 - Test

            ## Oggetto

            Primo paragrafo.

            ## Rinnovo e disdetta

            Secondo paragrafo.
            """;

        var chunks = MarkdownChunker.Chunk("CTR-1.md", markdown);

        Assert.Equal(2, chunks.Count);
        Assert.Equal(["Oggetto", "Rinnovo e disdetta"], chunks.Select(c => c.Section));
        Assert.All(chunks, c => Assert.Equal("ACME", c.Supplier));
        Assert.Contains("CTR-1 Test - ACME", chunks[1].IndexedText);
    }

    [Theory]
    [InlineData("rinnovo", "rinnov")]
    [InlineData("rinnovi", "rinnov")]
    [InlineData("rinnovato", "rinnov")]
    [InlineData("tacitamente", "tacit")]
    [InlineData("tacito", "tacit")]
    public void Stemmer_merges_word_variants(string word, string stem) => Assert.Equal(stem, TextAnalyzer.Stem(word));

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "AgenteMcp.slnx")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }
}
