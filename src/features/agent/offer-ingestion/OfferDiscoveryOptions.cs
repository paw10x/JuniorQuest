namespace JuniorQuest.OfferIngestion;

/// <summary>Application-wide discovery scope, supplied when creating the agent.</summary>
public sealed record OfferDiscoveryOptions
{
    /// <summary>Areas of work, not employers' industries. Empty means unrestricted.</summary>
    public IReadOnlyList<string> Industries { get; init; } = ["IT"];

    /// <summary>Empty means all seniority levels.</summary>
    public IReadOnlyList<SeniorityLevel> SeniorityLevels { get; init; } =
        [SeniorityLevel.Intern, SeniorityLevel.Junior];

    /// <summary>Countries, regions or cities. Empty means unrestricted.</summary>
    public IReadOnlyList<string> Locations { get; init; } = [];

    public int MaxOffersPerRun { get; init; } = 50;
    public int MaxSearchesPerRun { get; init; } = 10;
    public int MaxPageReadsPerRun { get; init; } = 50;

    public int MaxModelTurnsPerRun { get; init; } = 150;

    internal OfferDiscoveryOptions Snapshot()
    {
        Validate();

        return this with
        {
            Industries = Industries.ToArray(),
            SeniorityLevels = SeniorityLevels.ToArray(),
            Locations = Locations.ToArray()
        };
    }

    /// <summary>Called by the agent during construction, before using any tools.</summary>
    public void Validate()
    {
        ArgumentNullException.ThrowIfNull(Industries);
        ArgumentNullException.ThrowIfNull(SeniorityLevels);
        ArgumentNullException.ThrowIfNull(Locations);

        if (MaxOffersPerRun <= 0)
            throw new ArgumentOutOfRangeException(nameof(MaxOffersPerRun));

        if (MaxSearchesPerRun <= 0)
            throw new ArgumentOutOfRangeException(nameof(MaxSearchesPerRun));

        if (MaxPageReadsPerRun <= 0)
            throw new ArgumentOutOfRangeException(nameof(MaxPageReadsPerRun));

        if (MaxModelTurnsPerRun <= 0)
            throw new ArgumentOutOfRangeException(nameof(MaxModelTurnsPerRun));

        if (Industries.Any(string.IsNullOrWhiteSpace) || Locations.Any(string.IsNullOrWhiteSpace))
            throw new ArgumentException("Scope filters must not contain blank values.");

        if (SeniorityLevels.Any(level => !Enum.IsDefined(level)))
            throw new ArgumentException("Scope contains an unknown seniority level.");
    }
}
