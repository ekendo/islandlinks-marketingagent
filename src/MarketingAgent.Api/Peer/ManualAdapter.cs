using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MarketingAgent.Core;
using StbImageSharp;

namespace MarketingAgent.Api.Peer;

internal sealed class ManualAdapter : IManualCampaignAdapter
{
    public byte[] Package(CampaignApproval approval, IReadOnlyList<CampaignImage> media)
    {
        using var output = new MemoryStream();
        using (var zip = new ZipArchive(output, ZipArchiveMode.Create, true))
        {
            var entries = new List<object>();
            using var draft = JsonDocument.Parse(approval.SnapshotJson);
            foreach (var creative in draft.RootElement.GetProperty("creatives").EnumerateArray())
            {
                string locale = creative.GetProperty("locale").GetString()!;
                string text = $"{creative.GetProperty("headline").GetString()}\n\n{creative.GetProperty("body").GetString()}\n\n{creative.GetProperty("cta").GetString()}\n";
                Write($"copy/{locale}.txt", Encoding.UTF8.GetBytes(text));
            }
            foreach (var (asset, index) in media.Select((item, index) => (item, index)))
            {
                ValidateImage(asset);
                Write($"media/{index:D2}-{asset.Hash}.{(asset.Mime == "image/png" ? "png" : "jpg")}", asset.Content);
            }
            Write("campaign-draft.v1.json", Encoding.UTF8.GetBytes(approval.SnapshotJson));
            Write("tracking-reference.txt", Encoding.UTF8.GetBytes($"manual:{approval.CampaignId:D}:{approval.Revision}\n"));
            AddEntry(zip, "manifest.json", JsonSerializer.SerializeToUtf8Bytes(new
            {
                schemaVersion = 1, format = "marketingagent.manual-export", campaignId = approval.CampaignId,
                revision = approval.Revision, approvalId = approval.Id, payloadSha256 = approval.Digest,
                approvedAt = approval.ApprovedUtc, entries
            }));

            void Write(string path, byte[] data)
            {
                AddEntry(zip, path, data);
                entries.Add(new { path, byteLength = data.Length, sha256 = Convert.ToHexStringLower(SHA256.HashData(data)) });
            }
        }
        return output.ToArray();
    }

    private static void ValidateImage(CampaignImage image)
    {
        if (image.Mime is not ("image/png" or "image/jpeg") ||
            Convert.ToHexStringLower(SHA256.HashData(image.Content)) != image.Hash)
            throw new RequestProblem("Approved image no longer matches its verified content.", 409);
        var bounds = ImageBounds.Read(image.Content, image.Mime);
        try
        {
            var decoded = ImageResult.FromMemory(image.Content, ColorComponents.RedGreenBlue);
            if ((decoded.Width, decoded.Height) != bounds ||
                decoded.Data.LongLength != (long)bounds.Width * bounds.Height * 3)
                throw new RequestProblem("Image decode did not match the verified dimensions.", 409);
        }
        catch (Exception error) when (error is not (RequestProblem or OutOfMemoryException))
        {
            throw new RequestProblem("Approved image cannot be decoded.", 409);
        }
    }

    private static void AddEntry(ZipArchive zip, string path, byte[] data)
    {
        var entry = zip.CreateEntry(path);
        entry.LastWriteTime = new DateTimeOffset(1980, 1, 1, 0, 0, 0, TimeSpan.Zero);
        using var stream = entry.Open();
        stream.Write(data);
    }
}
