using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using Uploader.Api.Options;
using Uploader.Api.Storage;
using Uploader.Api.Uploads;

namespace Uploader.Api.Tests;

public class UploadServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 8, 9, 30, 15, TimeSpan.Zero);
    private static readonly UploaderUser User = new("user-oid", "Test User", new HashSet<string> { "Upload.Finance" });

    private static Destination Finance(int maxSizeMb = 1) => new()
    {
        Id = "finance-raw",
        DisplayName = "Finance raw",
        AccountName = "stfinance",
        FileSystem = "raw",
        PathPrefix = "finance/incoming",
        RequiredRole = "Upload.Finance",
        AllowedExtensions = ["csv", "xlsx"],
        MaxSizeMb = maxSizeMb,
    };

    private static (UploadService Service, FakeStore Store) Create()
    {
        var store = new FakeStore();
        return (new UploadService(store, new FixedClock(Now), NullLogger<UploadService>.Instance), store);
    }

    [Fact]
    public async Task Stores_a_valid_file_with_hash_metadata_and_dated_path()
    {
        var (service, store) = Create();
        var content = Encoding.UTF8.GetBytes("name,amount\nA,1\n");

        var outcome = await service.UploadAsync(Finance(), new MemoryStream(content), "Q3 report.csv", User, default);

        var receipt = Assert.IsType<UploadOutcome.Stored>(outcome).Receipt;
        Assert.StartsWith("finance/incoming/2026/12/08/093015-", receipt.Path);
        Assert.EndsWith("-Q3_report.csv", receipt.Path);
        Assert.Equal(content.Length, receipt.SizeBytes);
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(content)), receipt.Sha256);
        Assert.Equal(content, store.Files[receipt.Path]);
        Assert.Equal("user-oid", store.Metadata[receipt.Path]["uploadedby"]);
        Assert.Equal("text/csv", store.ContentTypes[receipt.Path]);
    }

    [Fact]
    public async Task Stores_files_larger_than_the_sniff_buffer_intact()
    {
        var (service, store) = Create();
        var content = Encoding.ASCII.GetBytes(string.Concat(Enumerable.Repeat("a,b,c\n", 5000)));

        var outcome = await service.UploadAsync(Finance(), new MemoryStream(content), "big.csv", User, default);

        var receipt = Assert.IsType<UploadOutcome.Stored>(outcome).Receipt;
        Assert.Equal(content, store.Files[receipt.Path]);
    }

    [Fact]
    public async Task Rejects_extension_not_allowed_for_destination()
    {
        var (service, store) = Create();

        var outcome = await service.UploadAsync(Finance(), new MemoryStream("{}"u8.ToArray()), "data.json", User, default);

        Assert.Equal(415, Assert.IsType<UploadOutcome.Rejected>(outcome).StatusCode);
        Assert.Empty(store.Files);
    }

    [Fact]
    public async Task Rejects_content_that_does_not_match_extension()
    {
        var (service, _) = Create();

        var outcome = await service.UploadAsync(Finance(), new MemoryStream("not a zip"u8.ToArray()), "sheet.xlsx", User, default);

        Assert.Equal(415, Assert.IsType<UploadOutcome.Rejected>(outcome).StatusCode);
    }

    [Fact]
    public async Task Rejects_empty_file()
    {
        var (service, _) = Create();

        var outcome = await service.UploadAsync(Finance(), new MemoryStream(), "empty.csv", User, default);

        Assert.Equal(400, Assert.IsType<UploadOutcome.Rejected>(outcome).StatusCode);
    }

    [Fact]
    public async Task Rejects_oversized_file_and_removes_the_partial_upload()
    {
        var (service, store) = Create();
        var content = new byte[(1024 * 1024) + 1];
        Array.Fill(content, (byte)'x');

        var outcome = await service.UploadAsync(Finance(maxSizeMb: 1), new MemoryStream(content), "huge.csv", User, default);

        Assert.Equal(413, Assert.IsType<UploadOutcome.Rejected>(outcome).StatusCode);
        Assert.Empty(store.Files);
        Assert.Single(store.Deleted);
    }

    [Fact]
    public async Task Lists_recent_files_newest_day_first()
    {
        var (service, store) = Create();
        store.Files["finance/incoming/2026/12/07/100000-aaaa-old.csv"] = [1];
        store.Files["finance/incoming/2026/12/08/090000-bbbb-new.csv"] = [1, 2];

        var files = await service.ListRecentAsync(Finance(), default);

        Assert.Equal(["090000-bbbb-new.csv", "100000-aaaa-old.csv"], files.Select(f => f.Name));
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class FakeStore : IUploadStore
    {
        public Dictionary<string, byte[]> Files { get; } = [];
        public Dictionary<string, string> ContentTypes { get; } = [];
        public Dictionary<string, IDictionary<string, string>> Metadata { get; } = [];
        public List<string> Deleted { get; } = [];

        public async Task UploadAsync(Destination destination, string path, Stream content, string contentType, CancellationToken cancellationToken)
        {
            Files[path] = []; // Real storage creates the file before the content has all arrived.
            var buffer = new MemoryStream();
            await content.CopyToAsync(buffer, cancellationToken);
            Files[path] = buffer.ToArray();
            ContentTypes[path] = contentType;
        }

        public Task SetMetadataAsync(Destination destination, string path, IDictionary<string, string> metadata, CancellationToken cancellationToken)
        {
            Metadata[path] = metadata;
            return Task.CompletedTask;
        }

        public Task DeleteIfExistsAsync(Destination destination, string path, CancellationToken cancellationToken)
        {
            Files.Remove(path);
            Deleted.Add(path);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<StoredFile>> ListFolderAsync(Destination destination, string folder, CancellationToken cancellationToken)
        {
            IReadOnlyList<StoredFile> files = Files.Keys
                .Where(p => p.StartsWith(folder + "/", StringComparison.Ordinal) && !p[(folder.Length + 1)..].Contains('/'))
                .Select(p => new StoredFile(p[(p.LastIndexOf('/') + 1)..], p, Files[p].Length, DateTimeOffset.MinValue))
                .ToList();
            return Task.FromResult(files);
        }
    }
}
