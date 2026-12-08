using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Options;
using Microsoft.Identity.Web;
using Uploader.Api.Api;
using Uploader.Api.Options;
using Uploader.Api.Storage;
using Uploader.Api.Uploads;

var builder = WebApplication.CreateBuilder(args);

// Configuration ---------------------------------------------------------------
builder.Services.AddSingleton<IValidateOptions<UploaderOptions>, UploaderOptionsValidator>();
builder.Services
    .AddOptions<UploaderOptions>()
    .Bind(builder.Configuration.GetSection(UploaderOptions.SectionName))
    .ValidateOnStart();

var azureAd = builder.Configuration.GetSection("AzureAd");
var requiredScope = builder.Configuration[$"{UploaderOptions.SectionName}:ApiScope"] ?? "access_as_user";

// Authentication: Entra ID (workforce tenant) bearer tokens -------------------
builder.Services.AddMicrosoftIdentityWebApiAuthentication(builder.Configuration, "AzureAd");
builder.Services.AddAuthorizationBuilder()
    .AddPolicy(AuthPolicies.ApiAccess, policy => policy
        .RequireAuthenticatedUser()
        .RequireAssertion(ctx => UploaderUser.HasScope(ctx.User, requiredScope)));

// App services ----------------------------------------------------------------
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<IUploadStore, DataLakeUploadStore>();
builder.Services.AddSingleton<UploadService>();
builder.Services.AddProblemDetails();

// Container Apps terminates TLS at its ingress and forwards the original scheme.
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
});

var app = builder.Build();

var loginHost = new Uri(azureAd["Instance"] ?? "https://login.microsoftonline.com/").GetLeftPart(UriPartial.Authority);
var contentSecurityPolicy = string.Join("; ",
    "default-src 'self'",
    "script-src 'self'",
    "style-src 'self'",
    "img-src 'self' data:",
    $"connect-src 'self' {loginHost}",
    $"frame-src {loginHost}",
    "frame-ancestors 'none'",
    "base-uri 'self'",
    "form-action 'self'",
    "object-src 'none'");

app.UseForwardedHeaders();
app.UseExceptionHandler();
app.Use(async (context, next) =>
{
    var headers = context.Response.Headers;
    headers.ContentSecurityPolicy = contentSecurityPolicy;
    headers.XContentTypeOptions = "nosniff";
    headers.XFrameOptions = "DENY";
    headers["Referrer-Policy"] = "no-referrer";
    await next();
});

app.UseDefaultFiles();
app.UseStaticFiles();
app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/healthz", () => Results.Ok(new { status = "ok" })).AllowAnonymous();

// Public sign-in settings for the SPA, so one image works in every environment.
app.MapGet("/config.json", (IOptions<UploaderOptions> options) =>
{
    var clientId = azureAd["ClientId"];
    var tenantId = azureAd["TenantId"];
    var instance = (azureAd["Instance"] ?? "https://login.microsoftonline.com/").TrimEnd('/');
    var scope = options.Value.ApiScopeUri ?? $"api://{clientId}/{options.Value.ApiScope}";
    return Results.Ok(new { clientId, authority = $"{instance}/{tenantId}", scopes = new[] { scope } });
}).AllowAnonymous();

app.MapUploaderApi();
app.MapFallback("/api/{**rest}", () => Results.NotFound());
app.MapFallbackToFile("index.html");

app.Run();

/// <summary>Exposed for integration tests.</summary>
public partial class Program;
