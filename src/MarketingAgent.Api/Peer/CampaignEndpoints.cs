using System.Text.Json;
using MarketingAgent.Core;

namespace MarketingAgent.Api.Peer;

internal static class CampaignEndpoints
{
    public static void MapCampaignEndpoints(this RouteGroupBuilder api)
    {
        api.MapGet("/campaigns", (ICampaignPort campaigns, CancellationToken ct) => campaigns.ListCampaigns(ct));
        api.MapGet("/campaigns/{id:guid}/performance", async (Guid id, IPerformanceDataPort performance, CancellationToken ct) =>
            await performance.Read(id, ct) is { } observation ? Results.Ok(observation) : Results.NotFound());
        api.MapPost("/campaigns", async (HttpRequest request, CampaignWorkflow workflow, CancellationToken ct) =>
        {
            using var draft = await ReadJson(request, ct);
            return Results.Ok(await workflow.Save(draft.RootElement, null, null, ct));
        });
        api.MapPost("/campaigns/import", async (HttpRequest request, CampaignWorkflow workflow, CancellationToken ct) =>
        {
            using var draft = await ReadJson(request, ct);
            return Results.Ok(await workflow.Save(draft.RootElement, null, null, ct));
        });
        api.MapPut("/campaigns/{id:guid}", async (Guid id, int revision, HttpRequest request, CampaignWorkflow workflow, CancellationToken ct) =>
        {
            using var draft = await ReadJson(request, ct);
            return Results.Ok(await workflow.Save(draft.RootElement, id, revision, ct));
        });
        api.MapGet("/campaigns/{id:guid}", (Guid id, CampaignWorkflow workflow, CancellationToken ct) => workflow.Read(id, ct));
        api.MapGet("/campaigns/{id:guid}/creatives",
            (Guid id, CampaignWorkflow workflow, CancellationToken ct) => workflow.ReadCreatives(id, ct));
        api.MapPut("/campaigns/{id:guid}/creatives", async (Guid id, int revision, HttpRequest request, CampaignWorkflow workflow, CancellationToken ct) =>
        {
            using var creatives = await ReadJson(request, ct);
            return Results.Ok(await workflow.ReplaceCreatives(id, revision, creatives.RootElement, ct));
        });
        api.MapGet("/campaigns/{id:guid}/preview", (Guid id, CampaignWorkflow workflow, CancellationToken ct) => workflow.Preview(id, ct));
        api.MapPost("/campaigns/{id:guid}/approval", async (Guid id, HttpRequest request, CampaignWorkflow workflow, CancellationToken ct) =>
        {
            using var review = await ReadJson(request, ct);
            return Results.Ok(await workflow.Approve(id, review.RootElement, ct));
        });
        api.MapPost("/campaigns/{id:guid}/export", async (Guid id, int revision, CampaignWorkflow workflow, CancellationToken ct) =>
            Results.File(await workflow.Export(id, revision, ct), "application/zip", $"campaign-{id:D}-v{revision}.zip"));
        api.MapGet("/campaigns/{id:guid}/recommendation", async (Guid id, ICampaignRecommendationService service, CancellationToken ct) =>
            await service.Recommend(id, ct) is { } suggestion ? Results.Ok(suggestion) : Results.NotFound());
        api.MapPost("/commercial-agreements", async (HttpRequest request, CampaignWorkflow workflow, CancellationToken ct) =>
        {
            using var agreement = await ReadJson(request, ct);
            return Results.Ok(await workflow.RegisterAgreement(agreement.RootElement, ct));
        });
    }

    private static async Task<JsonDocument> ReadJson(HttpRequest request, CancellationToken ct)
    {
        const int limit = 256 * 1024;
        if (!request.HasJsonContentType())
            throw new RequestProblem("Use application/json.", 415);
        if (request.ContentLength > limit)
            throw new RequestProblem("Campaign request exceeds its size limit.", 413);
        using var payload = new MemoryStream();
        byte[] buffer = new byte[8192];
        int count;
        while ((count = await request.Body.ReadAsync(buffer, ct)) != 0)
        {
            if (payload.Length + count > limit)
                throw new RequestProblem("Campaign request exceeds its size limit.", 413);
            payload.Write(buffer, 0, count);
        }
        return JsonDocument.Parse(payload.ToArray(), new JsonDocumentOptions { MaxDepth = 24 });
    }
}
