using System.Security.Claims;
using System.Text;
using Uploader.Api.Options;
using Uploader.Api.Uploads;

namespace Uploader.Api.Tests;

public class StoragePathsTests
{
    [Theory]
    [InlineData("report.csv", "report.csv")]
    [InlineData("../../etc/passwd.csv", "passwd.csv")]
    [InlineData(@"C:\Users\me\Q3 (final).xlsx", "Q3__final.xlsx")]
    [InlineData(".hidden.csv", "hidden.csv")]
    [InlineData("élan.csv", "lan.csv")]
    [InlineData("", "upload")]
    [InlineData(null, "upload")]
    [InlineData("noextension", "noextension")]
    public void Sanitises_file_names(string? input, string expected) =>
        Assert.Equal(expected, StoragePaths.SanitiseFileName(input));

    [Fact]
    public void Keeps_extension_when_truncating_long_names()
    {
        var name = StoragePaths.SanitiseFileName(new string('a', 300) + ".parquet");

        Assert.Equal(StoragePaths.MaxFileNameLength, name.Length);
        Assert.EndsWith(".parquet", name);
    }

    [Theory]
    [InlineData("/finance//incoming/", "finance/incoming/2026/01/05")]
    [InlineData("", "2026/01/05")]
    public void Builds_day_folders(string prefix, string expected) =>
        Assert.Equal(expected, StoragePaths.DayFolder(prefix, new DateTimeOffset(2026, 1, 5, 23, 0, 0, TimeSpan.Zero)));

    [Fact]
    public void File_paths_are_unique()
    {
        var now = DateTimeOffset.UtcNow;
        Assert.NotEqual(StoragePaths.BuildFilePath("x", now, "a.csv"), StoragePaths.BuildFilePath("x", now, "a.csv"));
    }
}

public class FileRulesTests
{
    [Theory]
    [InlineData("csv", "a,b\n1,2")]
    [InlineData("json", "\uFEFF  {\"a\":1}")]
    [InlineData("json", "\n[1,2]")]
    [InlineData("parquet", "PAR1....")]
    [InlineData("pdf", "%PDF-1.7")]
    public void Accepts_matching_content(string extension, string content)
    {
        Assert.True(FileRules.TryGet(extension, out var rule));
        Assert.True(rule.Matches(Encoding.UTF8.GetBytes(content)));
    }

    [Theory]
    [InlineData("json", "hello")]
    [InlineData("xlsx", "PK")]
    [InlineData("parquet", "PAR")]
    public void Rejects_mismatched_content(string extension, string content)
    {
        Assert.True(FileRules.TryGet(extension, out var rule));
        Assert.False(rule.Matches(Encoding.UTF8.GetBytes(content)));
    }

    [Fact]
    public void Accepts_windows_1252_csv_but_not_binary()
    {
        Assert.True(FileRules.LooksLikeText([(byte)'a', 0xA3, (byte)'5'])); // "a£5" in Windows-1252
        Assert.False(FileRules.LooksLikeText([(byte)'a', 0x00, (byte)'b']));
    }
}

public class StreamTests
{
    [Fact]
    public void Prefixed_stream_replays_prefix_then_rest()
    {
        using var stream = new PrefixedStream("abc"u8.ToArray(), new MemoryStream("def"u8.ToArray()));
        using var reader = new StreamReader(stream);

        Assert.Equal("abcdef", reader.ReadToEnd());
    }

    [Fact]
    public void Limited_stream_throws_once_limit_passed()
    {
        using var stream = new LimitedHashingStream(new MemoryStream(new byte[11]), maxBytes: 10);

        Assert.Throws<FileTooLargeException>(() => stream.CopyTo(Stream.Null));
        Assert.True(stream.LimitExceeded);
    }

    [Fact]
    public void Limited_stream_allows_exactly_the_limit()
    {
        using var stream = new LimitedHashingStream(new MemoryStream(new byte[10]), maxBytes: 10);

        stream.CopyTo(Stream.Null);

        Assert.Equal(10, stream.BytesRead);
        Assert.False(stream.LimitExceeded);
    }
}

public class UploaderUserTests
{
    [Fact]
    public void Reads_roles_and_scope_in_short_and_long_claim_forms()
    {
        var principal = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim("http://schemas.microsoft.com/identity/claims/objectidentifier", "oid-1"),
            new Claim("roles", "Upload.Finance"),
            new Claim(ClaimTypes.Role, "Upload.HR"),
            new Claim("http://schemas.microsoft.com/identity/claims/scope", "User.Read access_as_user"),
        ], "test"));

        var user = UploaderUser.From(principal);

        Assert.Equal("oid-1", user.ObjectId);
        Assert.True(user.HasRole("Upload.Finance"));
        Assert.True(user.HasRole("Upload.HR"));
        Assert.True(UploaderUser.HasScope(principal, "access_as_user"));
        Assert.False(UploaderUser.HasScope(principal, "access"));
    }
}

public class UploaderOptionsValidatorTests
{
    private static Destination Valid() => new()
    {
        Id = "finance-raw",
        DisplayName = "Finance",
        AccountName = "stfinance",
        FileSystem = "raw",
        RequiredRole = "Upload.Finance",
        AllowedExtensions = ["csv"],
    };

    [Fact]
    public void Accepts_valid_config() =>
        Assert.True(new UploaderOptionsValidator().Validate(null, new UploaderOptions { Destinations = [Valid()] }).Succeeded);

    [Fact]
    public void Reports_each_problem()
    {
        var bad = Valid();
        bad.Id = "Finance Raw";
        bad.RequiredRole = "";
        bad.AllowedExtensions = ["exe"];
        bad.PathPrefix = "a/../b";

        var result = new UploaderOptionsValidator().Validate(null, new UploaderOptions { Destinations = [bad, Valid(), Valid()] });

        Assert.True(result.Failed);
        var failures = result.Failures!.ToList();
        Assert.Contains(failures, f => f.Contains("Id must be"));
        Assert.Contains(failures, f => f.Contains("RequiredRole"));
        Assert.Contains(failures, f => f.Contains("'exe' is not a supported"));
        Assert.Contains(failures, f => f.Contains("PathPrefix"));
        Assert.Contains(failures, f => f.Contains("used more than once"));
    }
}
