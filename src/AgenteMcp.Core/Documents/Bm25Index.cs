namespace AgenteMcp.Core.Documents;

/// <summary>Okapi BM25 over the chunks: the classic keyword ranking used by search engines.</summary>
public sealed class Bm25Index
{
    private const double K1 = 1.2;
    private const double B = 0.75;

    private readonly List<Dictionary<string, int>> _termFrequencies = [];
    private readonly List<int> _lengths = [];
    private readonly Dictionary<string, int> _documentFrequencies = [];
    private readonly double _averageLength;

    public Bm25Index(IEnumerable<string> texts)
    {
        foreach (var text in texts)
        {
            var tokens = TextAnalyzer.Tokenize(text);
            var tf = tokens.GroupBy(t => t).ToDictionary(g => g.Key, g => g.Count());
            _termFrequencies.Add(tf);
            _lengths.Add(tokens.Count);
            foreach (var term in tf.Keys)
                _documentFrequencies[term] = _documentFrequencies.GetValueOrDefault(term) + 1;
        }

        _averageLength = _lengths.Count == 0 ? 0 : _lengths.Average();
    }

    /// <summary>Score of every indexed text against the query (0 = no shared term).</summary>
    public double[] Score(string query)
    {
        var n = _termFrequencies.Count;
        var scores = new double[n];

        foreach (var term in TextAnalyzer.Tokenize(query).Distinct())
        {
            if (!_documentFrequencies.TryGetValue(term, out var df))
                continue;

            var idf = Math.Log(1 + (n - df + 0.5) / (df + 0.5));
            for (var i = 0; i < n; i++)
            {
                if (!_termFrequencies[i].TryGetValue(term, out var tf))
                    continue;
                var norm = tf * (K1 + 1) / (tf + K1 * (1 - B + B * _lengths[i] / _averageLength));
                scores[i] += idf * norm;
            }
        }

        return scores;
    }
}
