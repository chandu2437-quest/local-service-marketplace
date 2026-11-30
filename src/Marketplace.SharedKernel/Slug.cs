using System.Globalization;
using System.Text;

namespace Marketplace.SharedKernel;

public static class Slug
{
    public const int MaxLength = 80;

    /// <summary>Lower-case, ASCII, hyphen-separated slug. Returns empty when nothing usable remains.</summary>
    public static string From(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return string.Empty;
        var normalized = text.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(normalized.Length);
        var pendingHyphen = false;
        foreach (var ch in normalized)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark) continue;
            var lower = char.ToLowerInvariant(ch);
            if (lower is (>= 'a' and <= 'z') or (>= '0' and <= '9'))
            {
                if (pendingHyphen && sb.Length > 0) sb.Append('-');
                pendingHyphen = false;
                sb.Append(lower);
            }
            else pendingHyphen = true;
            if (sb.Length >= MaxLength) break;
        }
        return sb.ToString().TrimEnd('-');
    }

    public static bool IsValid(string? slug) => !string.IsNullOrEmpty(slug) && slug.Length <= MaxLength && From(slug) == slug;
}
