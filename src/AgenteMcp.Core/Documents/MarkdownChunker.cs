namespace AgenteMcp.Core.Documents;

public sealed record DocumentChunk(
    string Id,
    string DocumentName,
    string ContractCode,
    string Supplier,
    string Title,
    string Section,
    string Text)
{
    /// <summary>
    /// The text that gets indexed: the section alone ("12 mesi, salvo disdetta...") is ambiguous,
    /// so every chunk carries a header saying which contract and section it comes from.
    /// </summary>
    public string IndexedText => $"{ContractCode} {Title} - {Supplier}\n{Section}\n{Text}";
}

/// <summary>Splits a contract into one chunk per "## " section. Contract clauses are short and self-contained,
/// so the section is the natural retrieval unit (no fixed-size windows cutting a clause in half).</summary>
public static class MarkdownChunker
{
    public static IReadOnlyList<DocumentChunk> Chunk(string documentName, string markdown)
    {
        var lines = markdown.Replace("\r\n", "\n").Split('\n');
        var metadata = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var start = 0;

        // Optional front matter: --- key: value ... ---
        if (lines.Length > 0 && lines[0].Trim() == "---")
        {
            var end = Array.FindIndex(lines, 1, l => l.Trim() == "---");
            if (end > 0)
            {
                foreach (var line in lines[1..end])
                {
                    var colon = line.IndexOf(':');
                    if (colon > 0)
                        metadata[line[..colon].Trim()] = line[(colon + 1)..].Trim();
                }
                start = end + 1;
            }
        }

        var contractCode = metadata.GetValueOrDefault("contract_code") ?? Path.GetFileNameWithoutExtension(documentName);
        var supplier = metadata.GetValueOrDefault("supplier") ?? "";
        var title = metadata.GetValueOrDefault("title") ?? "";

        var chunks = new List<DocumentChunk>();
        string? section = null;
        var buffer = new List<string>();

        void Flush()
        {
            var text = string.Join('\n', buffer).Trim();
            if (section is not null && text.Length > 0)
                chunks.Add(new DocumentChunk($"{contractCode}#{chunks.Count + 1}", documentName, contractCode, supplier, title, section, text));
            buffer.Clear();
        }

        foreach (var line in lines[start..])
        {
            if (line.StartsWith("## "))
            {
                Flush();
                section = line[3..].Trim();
            }
            else if (!line.StartsWith("# "))
            {
                buffer.Add(line);
            }
        }
        Flush();

        return chunks;
    }
}
