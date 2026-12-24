namespace RealtimeChat.Domain;

public sealed class Guest
{
    public const int MaxNameLength = 30;
    public const int MaxInterests = 5;
    public const int MaxInterestLength = 24;

    private Guest(Guid id, string displayName, string[] interests, DateTimeOffset createdAt)
    {
        Id = id;
        DisplayName = displayName;
        Interests = interests;
        CreatedAt = createdAt;
    }

    public Guid Id { get; private init; }
    public string DisplayName { get; private init; }
    public string[] Interests { get; private init; }
    public DateTimeOffset CreatedAt { get; private init; }

    public static Guest Create(string? displayName, IEnumerable<string>? interests, DateTimeOffset now)
    {
        var name = displayName?.Trim();
        if (string.IsNullOrEmpty(name) || name.Length > MaxNameLength)
        {
            throw new ChatRuleException($"Choose a name of 1 to {MaxNameLength} characters.");
        }

        var normalized = (interests ?? [])
            .Select(i => i.Trim().ToLowerInvariant())
            .Where(i => i.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        if (normalized.Length > MaxInterests)
        {
            throw new ChatRuleException($"Choose up to {MaxInterests} interests.");
        }

        if (normalized.Any(i => i.Length > MaxInterestLength))
        {
            throw new ChatRuleException($"Keep each interest under {MaxInterestLength + 1} characters.");
        }

        return new Guest(Guid.CreateVersion7(now), name, normalized, now);
    }
}
