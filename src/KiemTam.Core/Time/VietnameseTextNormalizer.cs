using System.Globalization;
using System.Text;

namespace KiemTam.Core.Time;

public static class VietnameseTextNormalizer
{
    public static string NormalizeForSearch(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
            return string.Empty;

        var decomposed = input.Trim().Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposed.Length);

        foreach (var ch in decomposed)
        {
            var category = CharUnicodeInfo.GetUnicodeCategory(ch);
            if (category == UnicodeCategory.NonSpacingMark)
                continue;

            sb.Append(ch switch
            {
                'đ' => 'd',
                'Đ' => 'd',
                _ => char.ToLowerInvariant(ch)
            });
        }

        return sb.ToString().Normalize(NormalizationForm.FormC);
    }

    public static bool Contains(string? source, string? query)
    {
        var normalizedQuery = NormalizeForSearch(query);
        if (normalizedQuery.Length == 0)
            return true;

        var normalizedSource = NormalizeForSearch(source);
        return normalizedSource.Contains(normalizedQuery, StringComparison.Ordinal);
    }
}
