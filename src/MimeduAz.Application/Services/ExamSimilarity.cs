using System.Text;

namespace MimeduAz.Application.Services;

/// <summary>
/// Sualların söz-söz oxşarlığı. Yazılış fərqi (H2O / H₂O, böyük hərf, durğu işarəsi, sözlərin və variantların sırası)
/// nəzərə alınmır. Yalnız mətni tutur: şəkil kimi yüklənmiş sual müqayisə olunmur.
/// </summary>
public static class ExamSimilarity
{
    /// <summary>Bundan qısa sual («Hesablayın») təsadüfən üst-üstə düşə bilər.</summary>
    private const int MinWords = 5;
    private const double Threshold = 0.8;

    public static HashSet<string> Words(string text, IEnumerable<string> options)
    {
        var words = new HashSet<string>();
        var word = new StringBuilder();
        void Flush()
        {
            if (word.Length > 0) words.Add(word.ToString());
            word.Clear();
        }

        // FormKC alt və üst indeksləri adi rəqəmə çevirir.
        foreach (var c in string.Join('\n', options.Prepend(text)).Normalize(NormalizationForm.FormKC))
        {
            var lower = c is 'İ' or 'I' or 'ı' ? 'i' : char.ToLowerInvariant(c);
            if (char.IsLetterOrDigit(lower)) word.Append(lower);
            else Flush();
        }

        Flush();
        return words;
    }

    /// <summary>Hər mənbə (sınaq) üçün yoxlanan sualların oxşar olanlarının nömrələri (0-dan).</summary>
    public static Dictionary<Guid, SortedSet<int>> Find(
        IReadOnlyList<HashSet<string>> questions, IReadOnlyList<(Guid Source, HashSet<string> Words)> others)
    {
        var index = new Dictionary<string, List<int>>();
        var wanted = questions.Where(q => q.Count >= MinWords).SelectMany(q => q).ToHashSet();
        for (var i = 0; i < others.Count; i++)
        {
            foreach (var word in others[i].Words.Where(wanted.Contains))
            {
                if (!index.TryGetValue(word, out var list)) index[word] = list = new List<int>();
                list.Add(i);
            }
        }

        var found = new Dictionary<Guid, SortedSet<int>>();
        for (var n = 0; n < questions.Count; n++)
        {
            if (questions[n].Count < MinWords) continue;
            var common = new Dictionary<int, int>();
            foreach (var word in questions[n])
            {
                if (!index.TryGetValue(word, out var list)) continue;
                foreach (var i in list) common[i] = common.GetValueOrDefault(i) + 1;
            }

            foreach (var (i, count) in common)
            {
                var union = questions[n].Count + others[i].Words.Count - count;
                if (count < Threshold * union) continue;
                if (!found.TryGetValue(others[i].Source, out var set)) found[others[i].Source] = set = new SortedSet<int>();
                set.Add(n);
            }
        }

        return found;
    }
}
