namespace Uploader.Api.Options;

/// <summary>
/// Bound from the "Uploader" configuration section. In Container Apps this is
/// supplied as environment variables, e.g. Uploader__Destinations__0__Id.
/// </summary>
public sealed class UploaderOptions
{
    public const string SectionName = "Uploader";

    /// <summary>Delegated scope the SPA must request, e.g. "access_as_user".</summary>
    public string ApiScope { get; set; } = "access_as_user";

    /// <summary>
    /// Full scope URI the SPA requests. Defaults to api://{AzureAd:ClientId}/{ApiScope};
    /// set this if your app registration uses a custom Application ID URI.
    /// </summary>
    public string? ApiScopeUri { get; set; }

    /// <summary>Client ID of the user-assigned managed identity used to reach storage.</summary>
    public string? ManagedIdentityClientId { get; set; }

    public List<Destination> Destinations { get; set; } = [];

    public Destination? Find(string id) =>
        Destinations.FirstOrDefault(d => string.Equals(d.Id, id, StringComparison.OrdinalIgnoreCase));
}

/// <summary>A place users can upload to: one folder in one Data Lake file system.</summary>
public sealed class Destination
{
    /// <summary>URL-safe identifier, e.g. "finance-raw".</summary>
    public string Id { get; set; } = "";

    public string DisplayName { get; set; } = "";

    public string? Description { get; set; }

    /// <summary>Storage account name (must have hierarchical namespace enabled).</summary>
    public string AccountName { get; set; } = "";

    /// <summary>Optional override for the DFS endpoint (sovereign clouds, custom DNS).</summary>
    public Uri? ServiceUri { get; set; }

    /// <summary>Data Lake file system (container) name.</summary>
    public string FileSystem { get; set; } = "";

    /// <summary>Folder inside the file system; files land under {prefix}/yyyy/MM/dd/.</summary>
    public string PathPrefix { get; set; } = "";

    /// <summary>Entra app role a user must hold to see and upload to this destination.</summary>
    public string RequiredRole { get; set; } = "";

    /// <summary>Lower-case extensions without the dot, e.g. ["csv", "xlsx"].</summary>
    public List<string> AllowedExtensions { get; set; } = [];

    public int MaxSizeMb { get; set; } = 100;

    public long MaxBytes => MaxSizeMb * 1024L * 1024L;

    public Uri DfsEndpoint => ServiceUri ?? new Uri($"https://{AccountName}.dfs.core.windows.net");

    public IEnumerable<string> NormalisedExtensions =>
        AllowedExtensions.Select(e => e.Trim().TrimStart('.').ToLowerInvariant()).Where(e => e.Length > 0).Distinct();

    public bool Allows(string extension) =>
        NormalisedExtensions.Contains(extension.TrimStart('.').ToLowerInvariant());
}
