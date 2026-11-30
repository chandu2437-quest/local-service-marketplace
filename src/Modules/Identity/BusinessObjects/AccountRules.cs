namespace Marketplace.Modules.Identity.BusinessObjects;

/// <summary>
/// What makes a password acceptable. Length matters most; on top of that the obvious
/// guesses are refused: common passwords, keyboard runs, repeats, and the person's own
/// email or name. ASP.NET Core Identity enforces the length rules again as a backstop.
/// </summary>
public static class PasswordRules
{
    public const int MinLength = 12;
    public const int MaxLength = 128;
    public const int MinUniqueCharacters = 4;
    public const string TooGuessable = "Choose a password that is harder to guess. Avoid common words, keyboard patterns and repeats.";
    public const string ContainsPersonalDetail = "Do not use your name or email address in your password.";

    private static readonly HashSet<string> CommonBases =
    [
        "password", "passwort", "passphrase", "qwerty", "qwertz", "azerty", "welcome", "letmein", "admin", "administrator",
        "iloveyou", "monkey", "dragon", "football", "baseball", "basketball", "sunshine", "princess", "superman", "batman",
        "master", "login", "changeme", "secret", "trustno", "starwars", "whatever", "freedom", "shadow", "michael",
        "jennifer", "computer", "internet", "samsung", "google", "facebook", "summer", "winter", "spring", "autumn",
        "abc", "test", "testing", "guest", "user", "default", "temp", "temporary", "hello", "access", "mustang",
        "marketplace", "localservices", "localservice",
    ];

    private static readonly string[] Runs =
    [
        "abcdefghijklmnopqrstuvwxyz", "qwertyuiopasdfghjklzxcvbnm", "qwertzuiopasdfghjklyxcvbnm", "01234567890123456789",
    ];

    /// <summary>Every problem with the password, in plain language. Empty when it is acceptable.</summary>
    public static IReadOnlyList<string> Problems(string? password, string? email, string? displayName)
    {
        if (string.IsNullOrEmpty(password)) return ["Enter a password."];
        var problems = new List<string>();
        if (password.Length < MinLength) problems.Add($"Use at least {MinLength} characters.");
        if (password.Length > MaxLength) problems.Add($"Use {MaxLength} characters or fewer.");
        if (password.Distinct().Count() < MinUniqueCharacters) problems.Add($"Use at least {MinUniqueCharacters} different characters.");
        if (problems.Count > 0) return problems;

        static string Compact(string text) => new([.. text.Where(char.IsLetterOrDigit)]);
        var lowered = password.ToLowerInvariant();
        // Symbols standing in for letters ("p@$$word") are read as those letters when looking for common words.
        var disguised = Compact(lowered.Replace('@', 'a').Replace('$', 's'));
        if (ContainsPersonalDetail_(Compact(lowered), email, displayName)) problems.Add(ContainsPersonalDetail);
        else if (IsGuessable(Compact(lowered)) || IsGuessable(disguised)) problems.Add(TooGuessable);
        return problems;
    }

    private static bool ContainsPersonalDetail_(string normalized, string? email, string? displayName)
    {
        static string Letters(string value) => new([.. value.ToLowerInvariant().Where(char.IsLetterOrDigit)]);
        var details = new List<string>();
        if (!string.IsNullOrWhiteSpace(email))
        {
            details.Add(Letters(email));
            details.Add(Letters(email.Split('@')[0]));
        }
        if (!string.IsNullOrWhiteSpace(displayName))
            details.AddRange(displayName.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Select(Letters));
        return details.Any(detail => detail.Length >= 4 && normalized.Contains(detail));
    }

    private static bool IsGuessable(string normalized)
    {
        if (normalized.Length == 0) return true;

        // "Password1234!", "2024welcome", "passw0rd99": a common word dressed up with digits.
        var word = Unleet(normalized.Trim("0123456789".ToCharArray()));
        if (word.Length == 0 || CommonBases.Contains(word)) return true;
        // Two common words glued together, or one repeated: "passwordqwerty", "welcomewelcome".
        if (CommonBases.Any(first => word.StartsWith(first, StringComparison.Ordinal)
                                     && (CommonBases.Contains(word[first.Length..]) || word[first.Length..].Length <= 3)))
            return true;

        // One short unit repeated: "abcabcabcabc", "12341234123412".
        for (var unit = 1; unit <= normalized.Length / 2; unit++)
            if (normalized.Length % unit == 0 && string.Concat(Enumerable.Repeat(normalized[..unit], normalized.Length / unit)) == normalized)
                return true;

        // Mostly a keyboard or alphabet run: "qwertyuiop12", "abcdefghijkl", "0987654321ab".
        return LongestRun(normalized) >= Math.Max(8, normalized.Length - 4);
    }

    private static int LongestRun(string text)
    {
        var longest = 0;
        foreach (var run in Runs.SelectMany(run => new[] { run, new string([.. run.Reverse()]) }))
            for (var start = 0; start < text.Length; start++)
            {
                var length = 0;
                while (start + length < text.Length && length < run.Length
                       && run.Contains(text.Substring(start, length + 1), StringComparison.Ordinal)) length++;
                longest = Math.Max(longest, length);
            }
        return longest;
    }

    private static string Unleet(string text) =>
        text.Replace('0', 'o').Replace('1', 'i').Replace('3', 'e').Replace('4', 'a').Replace('5', 's').Replace('7', 't');
}

public static class DisplayNameRules
{
    public const int MaxLength = 200;

    public static string? Problem(string? displayName)
    {
        if (string.IsNullOrWhiteSpace(displayName)) return "Enter your name.";
        var name = displayName.Trim();
        if (name.Length > MaxLength) return $"Use {MaxLength} characters or fewer.";
        if (name.Any(char.IsControl) || name.Contains('<') || name.Contains('>')) return "Remove unusual characters such as < and >.";
        return name.Any(char.IsLetter) ? null : "Enter your name using letters.";
    }
}
