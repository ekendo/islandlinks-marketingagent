using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using Json.Schema;
using Microsoft.EntityFrameworkCore;
using MarketingAgent.Api.Infrastructure;
using MarketingAgent.Core;
using Microsoft.VisualBasic.FileIO;

namespace MarketingAgent.Api.Peer;

internal static partial class SellReadyImport
{
    private const int MiB = 1024 * 1024;
    public const int UploadLimit = 100 * MiB;
    private static readonly JsonSchema Schema = ReadSchema();

    public static async Task<object> Import(Store store, Stream input, bool zip, Guid source, HashSet<Guid> selected, CancellationToken ct)
    {
        if (source == Guid.Empty || selected.Count is < 1 or > 100)
            throw new RequestProblem("Supply a source instance and one to 100 selected item IDs.");
        Dictionary<string, MediaBlob> blobs = new(StringComparer.Ordinal);
        using var catalog = zip ? ReadZip(input, blobs, selected) : ReadJson(ReadBounded(input, 16 * MiB));
        var root = catalog.RootElement;
        ValidateCatalog(root);
        var products = Project(root, blobs, source, selected);
        if (products.Count != selected.Count)
            throw new RequestProblem("Some selected items are missing from the catalog.");
        await using var tx = await store.Database.BeginTransactionAsync(ct);
        var existing = await store.Products.Where(p => p.SourceInstance == source && p.SourceItem != null &&
            selected.Contains(p.SourceItem.Value)).ToDictionaryAsync(p => p.SourceItem!.Value, ct);
        int added = 0;
        var ids = new List<Guid>();
        foreach (var product in products)
        {
            if (existing.TryGetValue(product.SourceItem!.Value, out var prior))
            {
                if (prior.ProjectionDigest != product.ProjectionDigest)
                    throw new RequestProblem("The selected item conflicts with the existing projection. No items were imported.", 409);
                ids.Add(prior.Id);
                continue;
            }
            foreach (var reference in product.Media)
            {
                if (store.Blobs.Local.Any(b => b.Hash == reference.BlobHash) ||
                    await store.Blobs.AnyAsync(b => b.Hash == reference.BlobHash, ct))
                    continue;
                store.Blobs.Add(blobs[reference.BlobHash]);
            }
            store.Products.Add(product);
            ids.Add(product.Id);
            added++;
        }
        await store.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return new { added, unchanged = ids.Count - added, ids };
    }

    private static void ValidateCatalog(JsonElement root)
    {
        if (!Schema.Evaluate(root, new EvaluationOptions { RequireFormatValidation = true }).IsValid)
            throw new RequestProblem("Catalog does not match the SellReady v1 JSON schema.");
        var items = root.GetProperty("items").EnumerateArray().Select(Id).ToHashSet();
        if (items.Count != root.GetProperty("items").GetArrayLength())
            throw new RequestProblem("Duplicate item ID.");
        foreach (string name in new[] { "media", "localizedContents", "listingDrafts", "inventoryLedger", "saleEvents" })
        {
            if (!root.TryGetProperty(name, out var records))
                continue;
            HashSet<Guid> seen = [];
            foreach (var record in records.EnumerateArray())
                if (!seen.Add(Id(record)) || !items.Contains(record.GetProperty("itemId").GetGuid()))
                    throw new RequestProblem("Duplicate record ID or missing item reference.");
        }
        var media = root.GetProperty("media").EnumerateArray().ToDictionary(Id, row => row.GetProperty("itemId").GetGuid());
        foreach (var draft in root.GetProperty("listingDrafts").EnumerateArray())
            foreach (var reference in draft.GetProperty("mediaIds").EnumerateArray())
                if (!media.TryGetValue(reference.GetGuid(), out var owner) || owner != draft.GetProperty("itemId").GetGuid())
                    throw new RequestProblem("A listing references missing media or media owned by another item.");
    }

    private static List<Product> Project(JsonElement root, Dictionary<string, MediaBlob> blobs, Guid source, HashSet<Guid> selected)
    {
        List<Product> products = [];
        var localized = root.GetProperty("localizedContents").EnumerateArray().ToLookup(x => x.GetProperty("itemId").GetGuid());
        var drafts = root.GetProperty("listingDrafts").EnumerateArray().ToLookup(x => x.GetProperty("itemId").GetGuid());
        var assets = root.GetProperty("media").EnumerateArray().ToLookup(x => x.GetProperty("itemId").GetGuid());
        foreach (var item in root.GetProperty("items").EnumerateArray().Where(x => selected.Contains(Id(x))))
        {
            var cost = Money(item, "acquisitionCostPerUnit");
            var price = Money(item, "askingPrice");
            if (price.Currency is not null && cost.Currency is not null && price.Currency != cost.Currency)
                throw new RequestProblem("Selected item money uses inconsistent currencies.");
            var product = new Product
            {
                SourceInstance = source, SourceItem = Id(item), SourceRevision = item.GetProperty("updatedAt").GetString(),
                Kind = "physical", Name = item.GetProperty("name").GetString()!, Sku = item.GetProperty("sku").GetString(),
                Archived = item.GetProperty("archived").GetBoolean(), CostMinor = cost.Minor,
                AskingMinor = price.Minor, Currency = price.Currency ?? cost.Currency
            };
            foreach (var row in localized[Id(item)].Concat(drafts[Id(item)]))
            {
                string locale = row.GetProperty("locale").GetString()!;
                product.Copy.Add(new CreativeCopy
                {
                    Locale = locale == "zh-Hans-CN" ? "zh-CN" : locale,
                    Channel = row.TryGetProperty("marketplace", out var channel) ? channel.GetString()! : "",
                    Title = row.GetProperty("title").GetString()!, Description = row.GetProperty("description").GetString()!
                });
            }
            if (product.Copy.Select(x => (x.Locale, x.Channel)).Distinct().Count() != product.Copy.Count)
                throw new RequestProblem("Duplicate localized copy for a channel.");
            foreach (var row in assets[Id(item)].OrderBy(x => x.GetProperty("position").GetInt32()))
            {
                string sha = row.GetProperty("sha256").GetString()!;
                if (!blobs.TryGetValue(sha, out var blob))
                    throw new RequestProblem("Selected product references media. Import its full SellReady backup ZIP.");
                if (row.GetProperty("byteLength").GetInt64() != blob.Content.LongLength ||
                    row.GetProperty("mimeType").GetString() != blob.Mime ||
                    ImageBounds.Read(blob.Content, blob.Mime) != (row.GetProperty("width").GetInt32(), row.GetProperty("height").GetInt32()))
                    throw new RequestProblem("Media does not match the catalog metadata.");
                product.Media.Add(new ProductMedia { Position = row.GetProperty("position").GetInt32(), BlobHash = sha });
            }
            if (product.Media.Select(x => x.Position).Distinct().Count() != product.Media.Count)
                throw new RequestProblem("Duplicate media position.");
            var digest = JsonSerializer.SerializeToElement(new
            {
                product.Name, product.Sku, product.SourceRevision, product.Archived, product.CostMinor,
                product.AskingMinor, product.Currency,
                Copy = product.Copy.OrderBy(x => x.Locale, StringComparer.Ordinal).ThenBy(x => x.Channel, StringComparer.Ordinal)
                    .Select(x => new { x.Locale, x.Channel, x.Title, x.Description }),
                Media = product.Media.Select(x => new { x.Position, x.BlobHash })
            });
            product.ProjectionDigest = ApprovalDigest.Compute(digest);
            products.Add(product);
        }
        return products;
    }

    private static JsonDocument ReadZip(Stream data, Dictionary<string, MediaBlob> blobs, HashSet<Guid> selected)
    {
        ZipEnvelope.Check(data);
        using var zip = new ZipArchive(data, ZipArchiveMode.Read, leaveOpen: true);
        if (zip.Entries.Count is < 1 or > 1000)
            throw new RequestProblem("Unexpected number of ZIP entries.");
        var entries = new Dictionary<string, ZipArchiveEntry>(StringComparer.Ordinal);
        var caseFolded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long expanded = 0;
        foreach (var entry in zip.Entries)
        {
            if (!caseFolded.Add(entry.FullName) || (entry.ExternalAttributes >> 16 & 0xf000) == 0xa000 ||
                (entry.ExternalAttributes & 0x10) != 0)
                throw new RequestProblem("Duplicate paths, directories and symlinks are not allowed.");
            if (entry.Length > 16 * MiB || entry.Length > entry.CompressedLength * 100 ||
                (expanded += entry.Length) > 250L * MiB)
                throw new RequestProblem("ZIP entry is too large or compressed beyond the limit.");
            entries.Add(entry.FullName, entry);
        }
        if (!entries.TryGetValue("manifest.json", out var manifestEntry))
        {
            bool share = entries.Keys.Any(name => name.EndsWith(".md", StringComparison.OrdinalIgnoreCase));
            throw new RequestProblem(share
                ? "This is a shareable listing ZIP without inventory IDs. Export a SellReady catalog backup instead."
                : "SellReady catalog ZIP requires manifest.json.", 415);
        }
        if (!entries.TryGetValue("catalog.v1.json", out var catalogEntry) || !entries.ContainsKey("catalog.csv"))
            throw new RequestProblem("SellReady ZIP requires catalog.v1.json and catalog.csv.");
        using var manifest = ReadJson(ReadEntry(manifestEntry, MiB));
        var root = manifest.RootElement;
        RequireProperties(root, "format", "version", "exportedAt", "entries");
        if (root.GetProperty("format").GetString() != "sellready.catalog.zip" ||
            root.GetProperty("version").GetInt32() != 1 ||
            root.GetProperty("entries").GetArrayLength() != entries.Count - 1)
            throw new RequestProblem("Invalid SellReady manifest version or entry list.");
        byte[] catalogBytes = ReadEntry(catalogEntry, 16 * MiB);
        using var catalog = ReadJson(catalogBytes);
        ValidateCatalog(catalog.RootElement);
        if (root.GetProperty("exportedAt").GetString() != catalog.RootElement.GetProperty("exportedAt").GetString())
            throw new RequestProblem("Manifest and catalog timestamps differ.");
        var mediaRows = catalog.RootElement.GetProperty("media").EnumerateArray().ToArray();
        var mediaPaths = mediaRows.Select(row => "media/" + row.GetProperty("sha256").GetString() +
            (row.GetProperty("mimeType").GetString() == "image/png" ? ".png" : ".jpg")).ToHashSet(StringComparer.Ordinal);
        var originalPaths = mediaRows.Where(row => row.TryGetProperty("privateOriginal", out var original) &&
            original.GetBoolean() && row.TryGetProperty("sourceSha256", out _))
            .Select(row => "originals/" + row.GetProperty("sourceSha256").GetString() + ".bin").ToHashSet(StringComparer.Ordinal);
        var draftIds = catalog.RootElement.GetProperty("listingDrafts").EnumerateArray().Select(Id).ToHashSet();
        var selectedHashes = mediaRows.Where(row => selected.Contains(row.GetProperty("itemId").GetGuid()))
            .Select(row => row.GetProperty("sha256").GetString()!).ToHashSet(StringComparer.Ordinal);

        HashSet<string> seen = new(StringComparer.Ordinal);
        long retained = 0;
        foreach (var record in root.GetProperty("entries").EnumerateArray())
        {
            RequireProperties(record, "path", "role", "byteLength", "sha256");
            string path = record.GetProperty("path").GetString()!;
            string role = Role(path);
            if (role != record.GetProperty("role").GetString() || !seen.Add(path) || !entries.TryGetValue(path, out var entry))
                throw new RequestProblem("Unexpected or duplicate manifest entry.");
            if ((role == "media" && !mediaPaths.Contains(path)) || (role == "original" && !originalPaths.Contains(path)) ||
                ((role == "draftCsv" || role == "draftJson") && !draftIds.Contains(Guid.ParseExact(Path.GetFileNameWithoutExtension(path), "D"))))
                throw new RequestProblem("Archive entry has no corresponding catalog record.");
            byte[] bytes = path == "catalog.v1.json" ? catalogBytes : ReadEntry(entry, role is "media" or "original" ? 15 * MiB : 2 * MiB);
            string sha = Convert.ToHexStringLower(SHA256.HashData(bytes));
            if (sha != record.GetProperty("sha256").GetString() || bytes.LongLength != record.GetProperty("byteLength").GetInt64())
                throw new RequestProblem("Manifest checksum or length mismatch.");
            if (role is "media" or "original")
            {
                if (!path.EndsWith("/" + sha + path[^4..], StringComparison.Ordinal))
                    throw new RequestProblem("Content-addressed file has the wrong digest.");
                if (role == "original" && !(bytes.AsSpan().StartsWith(new byte[] { 0xff, 0xd8, 0xff }) ||
                    bytes.AsSpan().StartsWith(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 })))
                    throw new RequestProblem("Unsupported original image signature.");
                if (role == "media" && selectedHashes.Contains(sha))
                {
                    string mime = path.EndsWith(".png", StringComparison.Ordinal) ? "image/png" : "image/jpeg";
                    if ((retained += bytes.Length) > 64L * MiB)
                        throw new RequestProblem("Selected media exceeds the import limit.");
                    _ = ImageBounds.Read(bytes, mime);
                    blobs.Add(sha, new MediaBlob { Hash = sha, Mime = mime, Content = bytes });
                }
            }
            else if (role == "draftJson")
            {
                using var draft = ReadJson(bytes);
                if (draft.RootElement.ValueKind != JsonValueKind.Object)
                    throw new RequestProblem("Invalid draft JSON.");
            }
            else if (role is "summary" or "draftCsv")
            {
                string csv = new System.Text.UTF8Encoding(false, true).GetString(bytes);
                if (csv.Length == 0 || csv.Contains('\0'))
                    throw new RequestProblem("Invalid CSV entry.");
                if (role == "summary")
                    VerifySummary(csv, catalog.RootElement);
            }
        }
        if (!mediaPaths.IsSubsetOf(seen) || !originalPaths.IsSubsetOf(seen))
            throw new RequestProblem("Backup omits catalog media.");
        return ReadJson(catalogBytes);
    }

    private static void VerifySummary(string text, JsonElement catalog)
    {
        using var csv = new TextFieldParser(new StringReader(text.TrimStart('\ufeff'))) { TrimWhiteSpace = false };
        csv.SetDelimiters(",");
        string[] expected = ["catalog_version", "item_id", "sku", "name", "updated_at", "archived", "asking_currency", "asking_price_minor"];
        if (csv.ReadFields() is not { } header || !header.SequenceEqual(expected))
            throw new RequestProblem("Unexpected SellReady catalog CSV header.");
        var items = catalog.GetProperty("items").EnumerateArray().ToDictionary(Id);
        while (!csv.EndOfData)
        {
            if (csv.ReadFields() is not { Length: 8 } fields || fields[0] != "1" ||
                !Guid.TryParseExact(fields[1], "D", out var id) || !items.Remove(id, out var item))
                throw new RequestProblem("Invalid or duplicate catalog CSV row.");
            var price = Money(item, "askingPrice");
            if (fields[2] != SpreadsheetCell(item.GetProperty("sku").GetString()!) ||
                fields[3] != SpreadsheetCell(item.GetProperty("name").GetString()!) ||
                fields[4] != item.GetProperty("updatedAt").GetString() ||
                fields[5] != (item.GetProperty("archived").GetBoolean() ? "true" : "false") ||
                fields[6] != (price.Currency ?? "") ||
                fields[7] != (price.Minor?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? ""))
                throw new RequestProblem("Catalog CSV row differs from the authoritative JSON.");
        }
        if (items.Count != 0)
            throw new RequestProblem("Catalog CSV is missing item rows.");
    }

    private static string SpreadsheetCell(string value)
    {
        var first = value.FirstOrDefault(c => !char.IsWhiteSpace(c) && !char.IsControl(c) &&
            char.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.Format);
        return value.StartsWith('\'') || first is '=' or '+' or '-' or '@' ? "'" + value : value;
    }

    private static string Role(string path) => path switch
    {
        "catalog.v1.json" => "catalog",
        "catalog.csv" => "summary",
        _ when MediaPath().IsMatch(path) => "media",
        _ when OriginalPath().IsMatch(path) => "original",
        _ when DraftPath().IsMatch(path) => path.EndsWith(".csv", StringComparison.Ordinal) ? "draftCsv" : "draftJson",
        _ => throw new RequestProblem("Unsupported archive path.")
    };

    [GeneratedRegex(@"\Amedia/[a-f0-9]{64}\.(jpg|png)\z", RegexOptions.CultureInvariant)]
    private static partial Regex MediaPath();
    [GeneratedRegex(@"\Aoriginals/[a-f0-9]{64}\.bin\z", RegexOptions.CultureInvariant)]
    private static partial Regex OriginalPath();
    [GeneratedRegex(@"\Adrafts/ebay/[0-9a-fA-F-]{36}\.(csv|json)\z", RegexOptions.CultureInvariant)]
    private static partial Regex DraftPath();

    private static Guid Id(JsonElement value) => value.GetProperty("id").GetGuid();

    private static (string? Currency, long? Minor) Money(JsonElement item, string field) =>
        item.TryGetProperty(field, out var money) && money.ValueKind == JsonValueKind.Object
            ? (money.GetProperty("currency").GetString(), money.GetProperty("minorUnits").GetInt64()) : (null, null);

    private static byte[] ReadEntry(ZipArchiveEntry entry, int limit)
    {
        if (entry.Length > limit)
            throw new RequestProblem("Archive entry exceeds its role limit.");
        using var stream = entry.Open();
        byte[] bytes = ReadBounded(stream, limit);
        if (bytes.LongLength != entry.Length)
            throw new RequestProblem("Archive entry length mismatch.");
        return bytes;
    }

    private static byte[] ReadBounded(Stream stream, int ceiling)
    {
        using var output = new MemoryStream();
        var buffer = new byte[16 * 1024];
        int count;
        while ((count = stream.Read(buffer)) != 0)
        {
            if (output.Length + count > ceiling)
                throw new RequestProblem("Import payload exceeds its limit.", 413);
            output.Write(buffer, 0, count);
        }
        return output.ToArray();
    }

    private static JsonDocument ReadJson(byte[] bytes)
    {
        var reader = new Utf8JsonReader(bytes);
        var fields = new Stack<HashSet<string>>();
        while (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.StartObject)
                fields.Push(new(StringComparer.Ordinal));
            else if (reader.TokenType == JsonTokenType.EndObject)
                fields.Pop();
            else if (reader.TokenType == JsonTokenType.PropertyName && !fields.Peek().Add(reader.GetString()!))
                throw new RequestProblem("Duplicate JSON field.");
        }
        return JsonDocument.Parse(bytes);
    }

    private static void RequireProperties(JsonElement element, params string[] names)
    {
        if (element.ValueKind != JsonValueKind.Object ||
            !element.EnumerateObject().Select(p => p.Name).ToHashSet(StringComparer.Ordinal).SetEquals(names))
            throw new RequestProblem("Unexpected manifest fields.");
    }

    private static JsonSchema ReadSchema()
    {
        using var stream = typeof(SellReadyImport).Assembly.GetManifestResourceStream("SellReadyCatalogV1.json")!;
        using var reader = new StreamReader(stream);
        return JsonSchema.FromText(reader.ReadToEnd());
    }
}
