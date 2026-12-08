using System.Globalization;
using System.Text;

namespace Uploader.Api.Uploads;

public static class StoragePaths
{
    public const int MaxFileNameLength = 100;

    /// <summary>
    /// Turns whatever the browser sent into a safe leaf name: no folders, only
    /// [A-Za-z0-9._-], no leading dots, at most 100 characters, extension kept.
    /// </summary>
    public static string SanitiseFileName(string? original)
    {
        var leaf = (original ?? "").Replace('\\', '/');
        leaf = leaf[(leaf.LastIndexOf('/') + 1)..];

        var builder = new StringBuilder(leaf.Length);
        foreach (var c in leaf)
        {
            builder.Append(char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_' ? c : '_');
        }

        var name = builder.ToString().TrimStart('.');
        var extension = Extension(name);
        var stem = extension.Length == 0 ? name : name[..^(extension.Length + 1)];
        stem = stem.Trim('_', '.');
        if (stem.Length == 0) stem = "upload";

        var suffix = extension.Length == 0 ? "" : "." + extension;
        var maxStem = Math.Max(1, MaxFileNameLength - suffix.Length);
        if (stem.Length > maxStem) stem = stem[..maxStem];

        return stem + suffix;
    }

    /// <summary>Lower-case extension without the dot, or "" if there isn't one.</summary>
    public static string Extension(string fileName)
    {
        var dot = fileName.LastIndexOf('.');
        return dot <= 0 || dot == fileName.Length - 1 ? "" : fileName[(dot + 1)..].ToLowerInvariant();
    }

    public static string NormalisePrefix(string? prefix) =>
        string.Join('/', (prefix ?? "").Split('/', '\\', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

    /// <summary>{prefix}/yyyy/MM/dd</summary>
    public static string DayFolder(string? prefix, DateTimeOffset utc)
    {
        var day = utc.UtcDateTime.ToString("yyyy'/'MM'/'dd", CultureInfo.InvariantCulture);
        var normalised = NormalisePrefix(prefix);
        return normalised.Length == 0 ? day : $"{normalised}/{day}";
    }

    /// <summary>{prefix}/yyyy/MM/dd/HHmmss-{8 hex}-{safe name}: unique, sortable, never overwrites.</summary>
    public static string BuildFilePath(string? prefix, DateTimeOffset utc, string safeFileName)
    {
        var time = utc.UtcDateTime.ToString("HHmmss", CultureInfo.InvariantCulture);
        var unique = Guid.NewGuid().ToString("N")[..8];
        return $"{DayFolder(prefix, utc)}/{time}-{unique}-{safeFileName}";
    }
}
