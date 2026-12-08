using Uploader.Api.Options;

namespace Uploader.Api.Storage;

public sealed record StoredFile(string Name, string Path, long SizeBytes, DateTimeOffset LastModified);

/// <summary>The only part of the app that talks to Azure Storage.</summary>
public interface IUploadStore
{
    /// <summary>Writes a new file. Must fail rather than overwrite if the path exists.</summary>
    Task UploadAsync(Destination destination, string path, Stream content, string contentType, CancellationToken cancellationToken);

    Task SetMetadataAsync(Destination destination, string path, IDictionary<string, string> metadata, CancellationToken cancellationToken);

    Task DeleteIfExistsAsync(Destination destination, string path, CancellationToken cancellationToken);

    /// <summary>Files directly inside a folder; an empty list if the folder doesn't exist.</summary>
    Task<IReadOnlyList<StoredFile>> ListFolderAsync(Destination destination, string folder, CancellationToken cancellationToken);
}
