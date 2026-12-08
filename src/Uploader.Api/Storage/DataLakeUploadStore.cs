using System.Collections.Concurrent;
using Azure;
using Azure.Core;
using Azure.Identity;
using Azure.Storage;
using Azure.Storage.Files.DataLake;
using Azure.Storage.Files.DataLake.Models;
using Microsoft.Extensions.Options;
using Uploader.Api.Options;

namespace Uploader.Api.Storage;

/// <summary>
/// Data Lake Gen2 (ADLS) implementation. Authenticates with Entra only: the managed identity
/// in Azure, or your own az login / Visual Studio sign-in when running locally.
/// No account keys or connection strings anywhere.
/// </summary>
public sealed class DataLakeUploadStore : IUploadStore
{
    private const int TransferChunkBytes = 8 * 1024 * 1024;

    private readonly TokenCredential _credential;
    private readonly ConcurrentDictionary<Uri, DataLakeServiceClient> _clients = new();

    public DataLakeUploadStore(IOptions<UploaderOptions> options)
    {
        var managedIdentityClientId = options.Value.ManagedIdentityClientId;
        _credential = new DefaultAzureCredential(new DefaultAzureCredentialOptions
        {
            ManagedIdentityClientId = string.IsNullOrWhiteSpace(managedIdentityClientId) ? null : managedIdentityClientId,
        });
    }

    public async Task UploadAsync(Destination destination, string path, Stream content, string contentType, CancellationToken cancellationToken)
    {
        var file = FileSystem(destination).GetFileClient(path);
        var options = new DataLakeFileUploadOptions
        {
            HttpHeaders = new PathHttpHeaders { ContentType = contentType },
            // Never overwrite: the request fails if anything already exists at this path.
            Conditions = new DataLakeRequestConditions { IfNoneMatch = ETag.All },
            // The incoming stream is forward-only, so append sequentially in 8 MB chunks.
            TransferOptions = new StorageTransferOptions
            {
                InitialTransferSize = TransferChunkBytes,
                MaximumTransferSize = TransferChunkBytes,
                MaximumConcurrency = 1,
            },
        };

        await file.UploadAsync(content, options, cancellationToken);
    }

    public async Task SetMetadataAsync(Destination destination, string path, IDictionary<string, string> metadata, CancellationToken cancellationToken)
    {
        var file = FileSystem(destination).GetFileClient(path);
        await file.SetMetadataAsync(metadata, cancellationToken: cancellationToken);
    }

    public async Task DeleteIfExistsAsync(Destination destination, string path, CancellationToken cancellationToken)
    {
        var file = FileSystem(destination).GetFileClient(path);
        await file.DeleteIfExistsAsync(cancellationToken: cancellationToken);
    }

    public async Task<IReadOnlyList<StoredFile>> ListFolderAsync(Destination destination, string folder, CancellationToken cancellationToken)
    {
        var files = new List<StoredFile>();
        try
        {
            await foreach (var item in FileSystem(destination).GetPathsAsync(path: folder, recursive: false, cancellationToken: cancellationToken))
            {
                if (item.IsDirectory == true) continue;
                var name = item.Name[(item.Name.LastIndexOf('/') + 1)..];
                files.Add(new StoredFile(name, item.Name, item.ContentLength ?? 0, item.LastModified));
            }
        }
        catch (RequestFailedException ex) when (ex.Status == 404)
        {
            // Nothing uploaded on that day yet.
        }

        return files;
    }

    private DataLakeFileSystemClient FileSystem(Destination destination) =>
        _clients
            .GetOrAdd(destination.DfsEndpoint, endpoint => new DataLakeServiceClient(endpoint, _credential))
            .GetFileSystemClient(destination.FileSystem);
}
