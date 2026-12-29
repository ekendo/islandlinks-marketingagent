using MarketingAgent.Core;

namespace MarketingAgent.Api.Integrator;

internal sealed class LocalRecommendation(IPerformanceDataPort observations) : ICampaignRecommendationService
{
    public async Task<RecommendationV1?> Recommend(Guid campaignId, CancellationToken ct)
    {
        var data = await observations.Read(campaignId, ct);
        if (data is null)
            return null;
        bool unknown = data.Impressions is null || data.SpendMinor is null;
        return new(1, campaignId, "local-baseline-v1", data.Provenance,
            unknown ? "collect-observations" : "review-observations",
            unknown ? "Some performance measurements are unknown. Record verified observations before comparing results."
                : "Compare recorded observations with the approved budget before proposing any changes.",
            data.SpendMinor);
    }
}
