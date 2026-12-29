using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.Json;
using MarketingAgent.Api;
using MarketingAgent.Api.Infrastructure;
using MarketingAgent.Api.Integrator;
using MarketingAgent.Api.Peer;
using MarketingAgent.Api.Vendor;
using MarketingAgent.Core;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

SqliteProvider.Initialize();
var builder = WebApplication.CreateBuilder(args);
builder.WebHost.UseUrls("http://127.0.0.1:5088");
builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = SellReadyImport.UploadLimit + 1024 * 1024);
builder.Services.Configure<FormOptions>(options => options.MultipartBodyLengthLimit = SellReadyImport.UploadLimit);
var database = builder.Configuration["DatabasePath"] ?? Path.Combine(builder.Environment.ContentRootPath, "marketingagent.sqlite");
builder.Services.AddDbContext<Store>(options => options.UseSqlite(new SqliteConnectionStringBuilder { DataSource = database }.ConnectionString));

builder.Services.AddScoped<EfCampaignPorts>();
builder.Services.AddScoped<ICatalogPort>(p => p.GetRequiredService<EfCampaignPorts>());
builder.Services.AddScoped<ICampaignPort>(p => p.GetRequiredService<EfCampaignPorts>());
builder.Services.AddScoped<ILedgerReadPort>(p => p.GetRequiredService<EfCampaignPorts>());
builder.Services.AddScoped<IMediaPort>(p => p.GetRequiredService<EfCampaignPorts>());
builder.Services.AddScoped<IPerformanceDataPort>(p => p.GetRequiredService<EfCampaignPorts>());
builder.Services.AddScoped<ICampaignRecommendationService, LocalRecommendation>();
builder.Services.AddScoped<CampaignWorkflow>();
builder.Services.AddSingleton<IManualCampaignAdapter, ManualAdapter>();
builder.Services.AddSingleton(TimeProvider.System);

var app = builder.Build();
app.Use(async (context, next) =>
{
    var address = context.Connection.RemoteIpAddress;
    var host = context.Request.Host.Host;
    if (address is null || !IPAddress.IsLoopback(address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address) ||
        host is not ("127.0.0.1" or "localhost"))
    {
        context.Response.StatusCode = 403;
        return;
    }
    if (!HttpMethods.IsGet(context.Request.Method) && context.Request.Headers["X-MarketingAgent-Local"] != "1")
    {
        context.Response.StatusCode = 403;
        return;
    }
    try
    {
        await next();
    }
    catch (RequestProblem error)
    {
        await Results.Problem(error.Message, statusCode: error.Status).ExecuteAsync(context);
    }
    catch (Exception error) when (error is JsonException or ArgumentException or FormatException or InvalidDataException or Microsoft.VisualBasic.FileIO.MalformedLineException ||
        (error is KeyNotFoundException or InvalidOperationException && (context.Request.Path == "/api/v1/catalog/import" ||
            context.Request.Path.StartsWithSegments("/api/v1/campaigns") ||
            context.Request.Path == "/api/v1/commercial-agreements")))
    {
        await Results.Problem("The submitted record or archive is invalid.", statusCode: 400).ExecuteAsync(context);
    }
    catch (Exception error) when ((error is SqliteException or DbUpdateException) &&
        (error is SqliteException sqlite ? sqlite : error.InnerException as SqliteException)?.SqliteErrorCode is 5 or 6 or 19)
    {
        await Results.Problem("The write conflicts with existing or concurrent state. Recheck it before retrying.", statusCode: 409).ExecuteAsync(context);
    }
});

await using (var scope = app.Services.CreateAsyncScope())
    await scope.ServiceProvider.GetRequiredService<Store>().Database.MigrateAsync();

app.MapGet("/health", () => Results.Ok(new { status = "healthy" }));
app.MapGet("/ready", async (Store store, CancellationToken ct) =>
    await store.Database.CanConnectAsync(ct) ? Results.Ok(new { status = "ready" }) : Results.StatusCode(503));

var api = app.MapGroup("/api/v1");
api.MapGet("/catalog", async (Store store, CancellationToken ct) =>
    await store.Products.AsNoTracking().Where(x => !x.Archived).OrderBy(x => x.Name).Include(x => x.Copy).Include(x => x.Media).ToListAsync(ct));
api.MapGet("/catalog/{id:guid}", async (Guid id, Store store, CancellationToken ct) =>
    await store.Products.AsNoTracking().Include(x => x.Copy).Include(x => x.Media).SingleOrDefaultAsync(x => x.Id == id, ct)
        is { } product ? Results.Ok(product) : Results.NotFound());
api.MapGet("/media/{hash}", async (string hash, Store store, CancellationToken ct) =>
    await store.Blobs.AsNoTracking().SingleOrDefaultAsync(x => x.Hash == hash, ct)
        is { } blob ? Results.File(blob.Content, blob.Mime) : Results.NotFound());
api.MapPost("/catalog/manual/{kind}", async (string kind, ManualProduct input, Store store, CancellationToken ct) =>
{
    if (kind is not ("physical" or "digital"))
        return Results.NotFound();

    var product = CreateManualProduct(kind, input);
    store.Products.Add(product);
    await store.SaveChangesAsync(ct);
    return Results.Created($"/api/v1/catalog/{product.Id}", product);
});
api.MapPost("/catalog/software", async (Software input, Store store, CancellationToken ct) =>
{
    var product = new Product { Kind = "software" };
    UpdateSoftware(product, input);
    store.Products.Add(product);
    await store.SaveChangesAsync(ct);
    return Results.Created($"/api/v1/catalog/{product.Id}", product);
});
api.MapPut("/catalog/software/{id:guid}", async (Guid id, Software input, Store store, CancellationToken ct) =>
{
    var product = await store.Products.SingleOrDefaultAsync(x => x.Id == id && x.Kind == "software" && !x.Archived, ct);
    if (product is null)
        return Results.NotFound();
    UpdateSoftware(product, input);
    await store.SaveChangesAsync(ct);
    return Results.Ok(product);
});
api.MapDelete("/catalog/software/{id:guid}", async (Guid id, Store store, CancellationToken ct) =>
{
    var product = await store.Products.SingleOrDefaultAsync(x => x.Id == id && x.Kind == "software", ct);
    if (product is null)
        return Results.NotFound();
    product.Archived = true;
    await store.SaveChangesAsync(ct);
    return Results.NoContent();
});
api.MapPost("/catalog/import", async (HttpRequest request, Store store, CancellationToken ct) =>
{
    if (!request.HasFormContentType)
        return Results.StatusCode(415);
    var form = await request.ReadFormAsync(ct);
    var file = form.Files.GetFile("catalog");
    if (file is null || form.Files.Count != 1 || file.Length is < 1 or > SellReadyImport.UploadLimit ||
        !Guid.TryParse(form["sourceInstance"], out var source))
        throw new RequestProblem("Supply a bounded catalog file and sourceInstance UUID.");
    HashSet<Guid> selected = [];
    foreach (string? item in form["selectedId"])
        if (!Guid.TryParse(item, out var id) || !selected.Add(id) || selected.Count > 100)
            throw new RequestProblem("selectedId must contain distinct item UUIDs (maximum 100).");
    using var stream = file.OpenReadStream();
    bool zip = file.FileName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);
    if (!zip && !file.FileName.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
        return Results.StatusCode(415);
    return Results.Ok(await SellReadyImport.Import(store, stream, zip, source, selected, ct));
});
api.MapGet("/ledger", (ILedgerReadPort ledger, CancellationToken ct) => ledger.ListSales(ct));
api.MapPost("/ledger", async (LedgerCommand command, Store store, CancellationToken ct) =>
    Results.Ok(await RecordLedger.Apply(store, command, ct)));
api.MapGet("/ledger/{saleId:guid}", async (Guid saleId, Store store, CancellationToken ct) =>
    await store.Ledger.AsNoTracking().Where(x => x.SaleId == saleId).OrderBy(x => x.Id).ToListAsync(ct));
api.MapCampaignEndpoints();
await app.RunAsync();

static Product CreateManualProduct(string kind, ManualProduct input)
{
    if (string.IsNullOrWhiteSpace(input.Name) || input.Name.Length > 200 ||
        input.Sku?.Length > 120 || input.CostMinor is < 0 or > Profitability.MaximumWireMinor ||
        input.AskingMinor is < 0 or > Profitability.MaximumWireMinor ||
        (input.Currency is not null && (input.Currency.Length != 3 || input.Currency.Any(c => c is < 'A' or > 'Z'))) ||
        (input.Currency is null && (input.CostMinor is not null || input.AskingMinor is not null)))
        throw new RequestProblem("Supply a name and valid single-currency prices.");

    if (kind == "digital" && input.DigitalFormat is not ("software" or "ebook" or "video" or "music" or "course" or "other") ||
        kind == "physical" && (input.DigitalFormat is not null || input.DownloadUrl is not null))
        throw new RequestProblem("Supply a supported format for a digital product.");

    string? link = null;
    if (input.DownloadUrl is { } value)
    {
        if (value.Length > 2048 || !Uri.TryCreate(value, UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps || uri.UserInfo.Length != 0)
            throw new RequestProblem("Download links must use HTTPS without credentials.");
        link = uri.AbsoluteUri;
    }
    return new Product
    {
        Kind = kind, Name = input.Name.Trim(), Sku = input.Sku?.Trim(), DigitalFormat = input.DigitalFormat,
        DownloadUrl = link, CostMinor = input.CostMinor, AskingMinor = input.AskingMinor, Currency = input.Currency
    };
}

static void UpdateSoftware(Product product, Software input)
{
    if (string.IsNullOrWhiteSpace(input.Name) || input.Name.Length > 200 ||
        string.IsNullOrWhiteSpace(input.DownloadUrl) || input.DownloadUrl.Length > 2048 ||
        !Uri.TryCreate(input.DownloadUrl, UriKind.Absolute, out var uri) ||
        uri.Scheme != Uri.UriSchemeHttps || uri.UserInfo.Length > 0 ||
        (input.CostMinor is not null && input.CostMinor is < 0 or > Profitability.MaximumWireMinor) ||
        (input.CostMinor is not null && (input.Currency is not { Length: 3 } ||
            input.Currency.Any(c => c is < 'A' or > 'Z'))))
        throw new RequestProblem("Software requires a name, HTTPS download link and valid optional cost basis.");
    product.DigitalFormat = "software";
    product.Name = input.Name.Trim();
    product.DownloadUrl = uri.AbsoluteUri;
    product.CostMinor = input.CostMinor;
    product.Currency = input.Currency;
}

internal sealed record Software(string Name, string DownloadUrl, long? CostMinor, string? Currency);

internal sealed record ManualProduct(string Name, string? Sku, string? DigitalFormat, string? DownloadUrl,
    long? CostMinor, long? AskingMinor, string? Currency);
