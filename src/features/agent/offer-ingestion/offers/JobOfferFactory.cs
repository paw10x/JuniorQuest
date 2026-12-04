using System.Security.Cryptography;
using System.Text;

namespace JuniorQuest.OfferIngestion;

/// <summary>Validates extracted facts and supplies application-owned metadata.</summary>
public sealed class JobOfferFactory
{
    private readonly OfferDiscoveryOptions options;
    private readonly TimeProvider clock;

    public JobOfferFactory(OfferDiscoveryOptions options, TimeProvider? clock = null)
    {
        this.options = options.Snapshot();
        this.clock = clock ?? TimeProvider.System;
    }

    public JobOffer? Create(JobOffer details, string sourceUrl)
    {
        var url = OfferUrl.Normalize(sourceUrl);

        if (url is null || !IsValid(details)) return null;

        return details with
        {
            Id = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(url))),
            PostingUrl = url,
            DiscoveredAt = clock.GetUtcNow(),
            Title = details.Title.Trim(),
            Company = details.Company.Trim(),
            Description = details.Description.Trim(),
            Industry = details.Industry?.Trim()
        };
    }

    private bool IsValid(JobOffer offer)
    {
        if (string.IsNullOrWhiteSpace(offer.Title) || string.IsNullOrWhiteSpace(offer.Company) ||
            string.IsNullOrWhiteSpace(offer.Description) || !Enum.IsDefined(offer.Status) ||
            offer.Status == OfferStatus.Closed ||
            offer.ApplicationDeadline is { } deadline && deadline < clock.GetUtcNow()) return false;

        if (options.Industries.Count > 0 &&
            !options.Industries.Contains(offer.Industry, StringComparer.OrdinalIgnoreCase)) return false;

        if (options.SeniorityLevels.Count > 0 &&
            (offer.SeniorityLevel is not { } level || !options.SeniorityLevels.Contains(level))) return false;

        // Semantic location eligibility is checked by IOfferExtractor.
        return Valid(offer.SeniorityLevel) && Valid(offer.WorkplaceType) &&
            Valid(offer.EmploymentType) && Valid(offer.WorkSchedule) &&
            Valid(offer.Compensation?.Basis) &&
            offer.ContractTypes is not null && offer.ContractTypes.All(value => Enum.IsDefined(value)) &&
            new[] { offer.Locations, offer.Specializations, offer.RequiredLanguages, offer.Requirements,
                offer.RequiredSkills, offer.PreferredSkills }
                .All(list => list is not null && list.All(value => !string.IsNullOrWhiteSpace(value))) &&
            !(offer.Compensation is { Minimum: { } min, Maximum: { } max } && min > max);
    }

    private static bool Valid<T>(T? value) where T : struct, Enum =>
        value is null || Enum.IsDefined(value.Value);

}
