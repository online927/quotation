using System.IO.Compression;
using System.Text.RegularExpressions;

namespace Quotation.Desktop.Services;

/// <summary>
/// Round 44 (N12): English spell check (US and British spellings, from the SCOWL word lists; Assets/Spell). Item names,
/// part numbers, brands and customer names are never marked: words with digits or capitals inside, all-capital words,
/// short words, words from the catalogue (<see cref="AddKnown"/>), words added to this PC's dictionary and words ignored
/// in this quotation are all accepted.
/// </summary>
public sealed partial class SpellChecker
{
    private static readonly Lazy<HashSet<string>> Words = new(LoadWords);
    private readonly HashSet<string> _known = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _ignored = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _personal = new(StringComparer.OrdinalIgnoreCase);
    private readonly string? _personalFile;

    public SpellChecker(string? personalFile = null)
    {
        _personalFile = personalFile;
        try
        {
            if (personalFile is not null && File.Exists(personalFile))
                foreach (var w in File.ReadAllLines(personalFile)) if (w.Trim().Length > 0) _personal.Add(w.Trim());
        }
        catch (IOException) { }
    }

    /// <summary>The one checker of this PC (its own dictionary next to the app's settings).</summary>
    public static SpellChecker Shared { get; set; } = new();

    private static HashSet<string> LoadWords()
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var stream = Avalonia.Platform.AssetLoader.Open(new Uri("avares://TSQuotation/Assets/Spell/words.txt.gz"));
            using var gz = new GZipStream(stream, CompressionMode.Decompress);
            using var reader = new StreamReader(gz);
            while (reader.ReadLine() is { } line) if (line.Length > 0) set.Add(line);
        }
        catch (Exception)
        {
            // no dictionary: nothing is marked
        }
        return set;
    }

    public static bool HasDictionary => Words.Value.Count > 0;

    [GeneratedRegex(@"[A-Za-z][A-Za-z']*[A-Za-z]|[A-Za-z]")]
    private static partial Regex WordRegex();

    /// <summary>The words of the catalogue (item names, brands, customers) and this quotation: never marked.</summary>
    public void AddKnown(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        foreach (Match m in WordRegex().Matches(text)) _known.Add(m.Value);
    }

    public void Ignore(string word) => _ignored.Add(word);
    public void ClearIgnored() => _ignored.Clear();

    // ------------------------------------------------------------------ SD-2 (Round 48): the shared dictionary

    private HashSet<string> _shared = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The words of the shared dictionary (from the server), accepted for every user.</summary>
    public void SetShared(IEnumerable<string> words) => _shared = new HashSet<string>(words, StringComparer.OrdinalIgnoreCase);

    /// <summary>A word taken out of the shared dictionary (also from this PC's own list, so it is marked again).</summary>
    public void RemoveShared(string word)
    {
        _shared.Remove(word);
        if (!_personal.Remove(word) || _personalFile is null) return;
        try { File.WriteAllLines(_personalFile, _personal); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    /// <summary>The words this PC added before the dictionary was shared (sent to the server once).</summary>
    public IReadOnlyList<string> PersonalWords => [.. _personal];

    /// <summary>A word was added on this PC: it goes to the shared dictionary too.</summary>
    public event Action<string>? WordAdded;

    public void AddToDictionary(string word)
    {
        _shared.Add(word);
        WordAdded?.Invoke(word);
        if (!_personal.Add(word) || _personalFile is null) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_personalFile)!);
            File.AppendAllLines(_personalFile, [word]);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    public bool IsCorrect(string word)
    {
        if (!HasDictionary) return true;
        if (word.Length < 3) return true;
        if (word.Any(char.IsDigit)) return true;
        if (word.All(c => !char.IsLetter(c) || char.IsUpper(c))) return true;       // codes, abbreviations (MOQ, HSN)
        if (word.Skip(1).Any(char.IsUpper)) return true;                              // brands (iPhone, McAfee)
        var plain = word.Trim('\'');
        if (plain.EndsWith("'s", StringComparison.OrdinalIgnoreCase)) plain = plain[..^2];
        return Words.Value.Contains(plain) || _known.Contains(plain) || _ignored.Contains(plain) || _personal.Contains(plain) || _shared.Contains(plain);
    }

    /// <summary>The mistakes in <paramref name="text"/>: (start, length) of each wrongly spelt word.</summary>
    public IReadOnlyList<(int Start, int Length, string Word)> Mistakes(string? text)
    {
        if (string.IsNullOrEmpty(text) || !HasDictionary) return [];
        var list = new List<(int, int, string)>();
        foreach (Match m in WordRegex().Matches(text))
        {
            // Part of something like "ABC-12" or an e-mail / web address: not a word.
            var before = m.Index > 0 ? text[m.Index - 1] : ' ';
            var after = m.Index + m.Length < text.Length ? text[m.Index + m.Length] : ' ';
            if (char.IsDigit(before) || char.IsDigit(after) || before is '@' or '.' or '/' or '_' || after is '@' or '_') continue;
            if (!IsCorrect(m.Value)) list.Add((m.Index, m.Length, m.Value));
        }
        return list;
    }

    /// <summary>Up to <paramref name="max"/> suggestions, closest first, in the word's own capitals.</summary>
    public IReadOnlyList<string> Suggest(string word, int max = 5)
    {
        var lower = word.ToLowerInvariant();
        var found = new List<(string Word, int Distance)>();
        foreach (var w in Words.Value)
        {
            if (Math.Abs(w.Length - lower.Length) > 2) continue;
            var d = Distance(lower, w, 2);
            if (d <= 2) found.Add((w, d + (w[0] == lower[0] ? 0 : 1)));
        }
        return found.OrderBy(f => f.Distance).ThenBy(f => Math.Abs(f.Word.Length - lower.Length)).ThenBy(f => f.Word, StringComparer.Ordinal)
            .Select(f => Case(word, f.Word)).Distinct().Take(max).ToList();
    }

    private static string Case(string original, string suggestion) =>
        original.All(c => !char.IsLetter(c) || char.IsUpper(c)) ? suggestion.ToUpperInvariant()
        : char.IsUpper(original[0]) ? char.ToUpperInvariant(suggestion[0]) + suggestion[1..]
        : suggestion;

    /// <summary>Damerau-Levenshtein distance, stopping early above <paramref name="limit"/>.</summary>
    public static int Distance(string a, string b, int limit)
    {
        var d = new int[a.Length + 1, b.Length + 1];
        for (var i = 0; i <= a.Length; i++) d[i, 0] = i;
        for (var j = 0; j <= b.Length; j++) d[0, j] = j;
        for (var i = 1; i <= a.Length; i++)
        {
            var rowMin = int.MaxValue;
            for (var j = 1; j <= b.Length; j++)
            {
                var cost = a[i - 1] == b[j - 1] ? 0 : 1;
                var v = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + cost);
                if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1]) v = Math.Min(v, d[i - 2, j - 2] + 1);
                d[i, j] = v;
                rowMin = Math.Min(rowMin, v);
            }
            if (rowMin > limit) return limit + 1;
        }
        return d[a.Length, b.Length];
    }
}
