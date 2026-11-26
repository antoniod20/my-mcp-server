using System.Globalization;
using System.Text;

namespace AgenteMcp.Core.Documents;

/// <summary>Italian-aware tokenizer for keyword search: lowercase, no accents, no stopwords, light stemming.</summary>
public static class TextAnalyzer
{
    private static readonly HashSet<string> StopWords =
    [
        "il", "lo", "la", "i", "gli", "le", "un", "uno", "una", "di", "da", "in", "con", "su", "per", "tra", "fra",
        "del", "dello", "della", "dei", "degli", "delle", "al", "allo", "alla", "ai", "agli", "alle",
        "dal", "dallo", "dalla", "dai", "dagli", "dalle", "nel", "nello", "nella", "nei", "negli", "nelle",
        "sul", "sullo", "sulla", "sui", "sugli", "sulle", "e", "ed", "o", "od", "che", "chi", "cui", "non",
        "si", "ne", "ci", "se", "come", "quale", "quali", "questo", "questa", "quello", "quella", "sono",
        "essere", "ha", "hanno", "ogni", "cosa", "anche", "piu", "nessun", "qualsiasi", "suo", "sua", "loro",
    ];

    // Longest first: strip one derivational ending, then the final vowel.
    private static readonly string[] Suffixes =
        ["amente", "imente", "mente", "azioni", "azione", "zioni", "zione", "ato", "ata", "ati", "ate", "ito", "ita", "iti", "ite"];

    public static List<string> Tokenize(string text)
    {
        var tokens = new List<string>();
        var current = new StringBuilder();

        foreach (var ch in RemoveDiacritics(text.ToLowerInvariant()))
        {
            if (char.IsLetterOrDigit(ch))
            {
                current.Append(ch);
            }
            else if (current.Length > 0)
            {
                Add(current.ToString());
                current.Clear();
            }
        }
        if (current.Length > 0)
            Add(current.ToString());

        return tokens;

        void Add(string token)
        {
            if (StopWords.Contains(token) || (token.Length < 2 && !char.IsDigit(token[0])))
                return;
            tokens.Add(Stem(token));
        }
    }

    public static string Stem(string token)
    {
        if (token.Length <= 4 || !token.All(char.IsLetter))
            return token;

        foreach (var suffix in Suffixes)
        {
            if (token.EndsWith(suffix) && token.Length - suffix.Length >= 4)
            {
                token = token[..^suffix.Length];
                break;
            }
        }

        while (token.Length > 4 && "aeiou".Contains(token[^1]))
            token = token[..^1];

        return token;
    }

    private static string RemoveDiacritics(string text)
    {
        var builder = new StringBuilder(text.Length);
        foreach (var ch in text.Normalize(NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark)
                builder.Append(ch);
        return builder.ToString().Normalize(NormalizationForm.FormC);
    }
}
