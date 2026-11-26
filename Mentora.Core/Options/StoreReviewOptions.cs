namespace Mentora.Core.Options;

/// <summary>
/// Lot 14ter.1: fixed login code for the store review accounts (Apple App Review, Google Play review), section
/// "StoreReview" (env vars StoreReview__Emails, StoreReview__Code). Both empty or absent = feature disabled.
/// Failure messages name the rule, never a configured value.
/// </summary>
public sealed class StoreReviewOptions
{
    public const string SectionName = "StoreReview";

    private const int MaxEmails = 4;

    private static readonly HashSet<string> RefusedCodes =
    [
        "111111", "222222", "333333", "444444", "555555", "666666", "777777", "888888", "999999",
        "123456", "654321"
    ];

    /// <summary>Comma-separated review emails (1 to 4 entries).</summary>
    public string? Emails { get; init; }

    /// <summary>Fixed 6-digit login code issued for the review emails.</summary>
    public string? Code { get; init; }

    private bool HasEmails => !string.IsNullOrWhiteSpace(Emails);

    private bool HasCode => !string.IsNullOrWhiteSpace(Code);

    /// <summary>True when both settings are present. A half-configured section fails validation at startup.</summary>
    public bool IsEnabled => HasEmails && HasCode && NormalizedEmailSet().Count > 0;

    /// <summary>Normalized review emails (split on commas, trimmed, empty entries ignored, EmailNormalizer).</summary>
    public IReadOnlySet<string> NormalizedEmailSet()
    {
        var set = new HashSet<string>(StringComparer.Ordinal);
        if (!HasEmails)
            return set;
        foreach (var part in Emails!.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var normalized = EmailNormalizer.Normalize(part);
            if (normalized.Length > 0)
                set.Add(normalized);
        }
        return set;
    }

    /// <summary>True when the email (any case, any surrounding spaces) is a review account and the feature is on.</summary>
    public bool IsReviewEmail(string? email)
        => IsEnabled && NormalizedEmailSet().Contains(EmailNormalizer.Normalize(email));

    /// <summary>Returns a failure message (never containing a configured value) or null when valid.</summary>
    public string? Validate()
    {
        if (!HasEmails && !HasCode)
            return null;
        if (HasEmails && !HasCode)
            return "StoreReview:Code is required when StoreReview:Emails is set.";
        if (HasCode && !HasEmails)
            return "StoreReview:Emails is required when StoreReview:Code is set.";

        var code = Code!;
        if (code.Length != 6 || !code.All(c => c is >= '0' and <= '9') || int.Parse(code) < 100_000)
            return "StoreReview:Code must be exactly 6 ASCII digits between 100000 and 999999.";
        if (RefusedCodes.Contains(code))
            return "StoreReview:Code is too easy to guess (repeated digit or straight sequence).";

        var entries = Emails!
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(EmailNormalizer.Normalize)
            .Where(e => e.Length > 0)
            .ToList();
        if (entries.Count is < 1 or > MaxEmails)
            return $"StoreReview:Emails must hold between 1 and {MaxEmails} entries.";
        foreach (var entry in entries)
        {
            var at = entry.IndexOf('@');
            if (at < 1 || at != entry.LastIndexOf('@') || at == entry.Length - 1)
                return "StoreReview:Emails entries must each contain exactly one @ with text on both sides.";
        }
        if (entries.Distinct(StringComparer.Ordinal).Count() != entries.Count)
            return "StoreReview:Emails must not contain duplicates.";

        return null;
    }
}
