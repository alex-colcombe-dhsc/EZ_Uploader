using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using Uploader.Api.Uploads;

namespace Uploader.Api.Options;

/// <summary>Fails start-up with a clear message if the destination config is wrong.</summary>
public sealed partial class UploaderOptionsValidator : IValidateOptions<UploaderOptions>
{
    public const int MaxAllowedSizeMb = 4096;

    public ValidateOptionsResult Validate(string? name, UploaderOptions options)
    {
        var errors = new List<string>();

        if (string.IsNullOrWhiteSpace(options.ApiScope))
        {
            errors.Add("Uploader:ApiScope must be set.");
        }

        if (options.Destinations.Count == 0)
        {
            errors.Add("Configure at least one destination under Uploader:Destinations.");
        }

        foreach (var duplicate in options.Destinations
                     .GroupBy(d => d.Id, StringComparer.OrdinalIgnoreCase)
                     .Where(g => g.Count() > 1))
        {
            errors.Add($"Destination id '{duplicate.Key}' is used more than once.");
        }

        for (var i = 0; i < options.Destinations.Count; i++)
        {
            var d = options.Destinations[i];
            var label = $"Uploader:Destinations:{i} ('{d.Id}')";

            if (!IdPattern().IsMatch(d.Id))
                errors.Add($"{label}: Id must be 1-50 lower-case letters, digits or hyphens.");
            if (string.IsNullOrWhiteSpace(d.DisplayName))
                errors.Add($"{label}: DisplayName is required.");
            if (d.ServiceUri is null && !AccountPattern().IsMatch(d.AccountName))
                errors.Add($"{label}: AccountName must be a valid storage account name (3-24 lower-case letters or digits).");
            if (!FileSystemPattern().IsMatch(d.FileSystem) || d.FileSystem.Contains("--", StringComparison.Ordinal))
                errors.Add($"{label}: FileSystem must be a valid container name (3-63 lower-case letters, digits, single hyphens).");
            if (string.IsNullOrWhiteSpace(d.RequiredRole))
                errors.Add($"{label}: RequiredRole is required so access is always role-controlled.");
            if (d.PathPrefix.Split('/', '\\').Any(segment => segment is ".." or "."))
                errors.Add($"{label}: PathPrefix must not contain '.' or '..' segments.");
            if (d.MaxSizeMb is < 1 or > MaxAllowedSizeMb)
                errors.Add($"{label}: MaxSizeMb must be between 1 and {MaxAllowedSizeMb}.");

            var extensions = d.NormalisedExtensions.ToList();
            if (extensions.Count == 0)
                errors.Add($"{label}: AllowedExtensions must list at least one file type.");
            foreach (var unknown in extensions.Where(e => !FileRules.IsKnown(e)))
                errors.Add($"{label}: '{unknown}' is not a supported file type. Supported: {string.Join(", ", FileRules.KnownExtensions)}.");
        }

        return errors.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(errors);
    }

    [GeneratedRegex("^[a-z0-9-]{1,50}$")]
    private static partial Regex IdPattern();

    [GeneratedRegex("^[a-z0-9]{3,24}$")]
    private static partial Regex AccountPattern();

    [GeneratedRegex("^[a-z0-9][a-z0-9-]{1,61}[a-z0-9]$")]
    private static partial Regex FileSystemPattern();
}
