using Uploader.Api.Options;
using Uploader.Api.Storage;

namespace Uploader.Api.Uploads;

public sealed record UploadReceipt(
    string DestinationId,
    string AccountName,
    string FileSystem,
    string Path,
    string FileName,
    long SizeBytes,
    string Sha256,
    DateTimeOffset UploadedAt);

public abstract record UploadOutcome
{
    private UploadOutcome() { }

    public sealed record Stored(UploadReceipt Receipt) : UploadOutcome;

    public sealed record Rejected(int StatusCode, string Title, string Detail) : UploadOutcome;
}

/// <summary>
/// Validates and streams one file into a destination. Nothing is buffered beyond the first
/// 4 KB (used to check the file really is the type its extension claims).
/// </summary>
public sealed class UploadService(IUploadStore store, TimeProvider clock, ILogger<UploadService> logger)
{
    public const int SniffBytes = 4096;
    public const int RecentDaysToScan = 31;
    public const int RecentFilesLimit = 50;

    public async Task<UploadOutcome> UploadAsync(
        Destination destination,
        Stream content,
        string? originalFileName,
        UploaderUser user,
        CancellationToken cancellationToken)
    {
        var safeName = StoragePaths.SanitiseFileName(originalFileName);
        var extension = StoragePaths.Extension(safeName);

        if (!destination.Allows(extension) || !FileRules.TryGet(extension, out var rule))
        {
            var shown = extension.Length == 0 ? "Files without an extension" : $"'.{extension}' files";
            return new UploadOutcome.Rejected(
                StatusCodes.Status415UnsupportedMediaType,
                "File type not allowed",
                $"{shown} can't be uploaded to {destination.DisplayName}. Allowed: {string.Join(", ", destination.NormalisedExtensions)}.");
        }

        var head = new byte[SniffBytes];
        var headLength = await content.ReadAtLeastAsync(head, SniffBytes, throwOnEndOfStream: false, cancellationToken);
        if (headLength == 0)
        {
            return new UploadOutcome.Rejected(StatusCodes.Status400BadRequest, "Empty file", "The file has no content.");
        }

        if (!rule.Matches(head.AsSpan(0, headLength)))
        {
            return new UploadOutcome.Rejected(
                StatusCodes.Status415UnsupportedMediaType,
                "File content doesn't match its type",
                $"'{safeName}' doesn't look like a .{extension} file.");
        }

        var uploadedAt = clock.GetUtcNow();
        var path = StoragePaths.BuildFilePath(destination.PathPrefix, uploadedAt, safeName);

        await using var body = new LimitedHashingStream(new PrefixedStream(head.AsMemory(0, headLength), content), destination.MaxBytes);
        try
        {
            await store.UploadAsync(destination, path, body, rule.ContentType, cancellationToken);
        }
        catch (Exception ex) when (body.LimitExceeded || ex is FileTooLargeException)
        {
            await TryDeleteAsync(destination, path);
            return new UploadOutcome.Rejected(
                StatusCodes.Status413PayloadTooLarge,
                "File too large",
                $"{destination.DisplayName} accepts files up to {destination.MaxSizeMb} MB.");
        }
        catch
        {
            // Cancelled or failed part-way: don't leave a truncated file behind.
            await TryDeleteAsync(destination, path);
            throw;
        }

        var sha256 = body.HashHex();
        await store.SetMetadataAsync(destination, path, new Dictionary<string, string>
        {
            ["uploadedby"] = user.ObjectId,
            ["uploadedat"] = uploadedAt.UtcDateTime.ToString("O"),
            ["originalname"] = Uri.EscapeDataString(Truncate(originalFileName ?? safeName, 200)),
            ["sha256"] = sha256,
        }, cancellationToken);

        logger.LogInformation(
            "Upload stored. Destination {DestinationId}, path {Path}, {SizeBytes} bytes, sha256 {Sha256}, user {UserObjectId}",
            destination.Id, path, body.BytesRead, sha256, user.ObjectId);

        return new UploadOutcome.Stored(new UploadReceipt(
            destination.Id, destination.AccountName, destination.FileSystem, path, safeName, body.BytesRead, sha256, uploadedAt));
    }

    /// <summary>Newest files first, walking back one day folder at a time.</summary>
    public async Task<IReadOnlyList<StoredFile>> ListRecentAsync(Destination destination, CancellationToken cancellationToken)
    {
        var results = new List<StoredFile>();
        var today = clock.GetUtcNow();

        for (var daysBack = 0; daysBack < RecentDaysToScan && results.Count < RecentFilesLimit; daysBack++)
        {
            var folder = StoragePaths.DayFolder(destination.PathPrefix, today.AddDays(-daysBack));
            var files = await store.ListFolderAsync(destination, folder, cancellationToken);
            results.AddRange(files.OrderByDescending(f => f.LastModified));
        }

        return results.Take(RecentFilesLimit).ToList();
    }

    private async Task TryDeleteAsync(Destination destination, string path)
    {
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            await store.DeleteIfExistsAsync(destination, path, timeout.Token);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Couldn't remove partial upload {Path} in {DestinationId}", path, destination.Id);
        }
    }

    private static string Truncate(string value, int max) => value.Length <= max ? value : value[..max];
}
