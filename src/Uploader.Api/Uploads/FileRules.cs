using System.Diagnostics.CodeAnalysis;

namespace Uploader.Api.Uploads;

public delegate bool SignatureCheck(ReadOnlySpan<byte> head);

/// <summary>What a file type looks like: its content type and a check on its first bytes.</summary>
public sealed record FileRule(string Extension, string ContentType, SignatureCheck Matches);

/// <summary>
/// Allow-list of file types the uploader understands. The extension is never trusted on its
/// own: the first few KB of the file must also look like that type.
/// </summary>
public static class FileRules
{
    private static readonly byte[] Zip = [0x50, 0x4B, 0x03, 0x04];
    private static readonly byte[] Gzip = [0x1F, 0x8B];
    private static readonly byte[] Parquet = "PAR1"u8.ToArray();
    private static readonly byte[] Pdf = "%PDF-"u8.ToArray();
    private static readonly byte[] Utf8Bom = [0xEF, 0xBB, 0xBF];

    private static readonly Dictionary<string, FileRule> Rules = new FileRule[]
    {
        new("csv", "text/csv", LooksLikeText),
        new("tsv", "text/tab-separated-values", LooksLikeText),
        new("txt", "text/plain", LooksLikeText),
        new("json", "application/json", LooksLikeJson),
        new("xlsx", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", h => h.StartsWith(Zip)),
        new("zip", "application/zip", h => h.StartsWith(Zip)),
        new("gz", "application/gzip", h => h.StartsWith(Gzip)),
        new("parquet", "application/vnd.apache.parquet", h => h.StartsWith(Parquet)),
        new("pdf", "application/pdf", h => h.StartsWith(Pdf)),
    }.ToDictionary(r => r.Extension, StringComparer.OrdinalIgnoreCase);

    public static IEnumerable<string> KnownExtensions => Rules.Keys.Order();

    public static bool IsKnown(string extension) => Rules.ContainsKey(extension.TrimStart('.'));

    public static bool TryGet(string extension, [NotNullWhen(true)] out FileRule? rule) =>
        Rules.TryGetValue(extension.TrimStart('.'), out rule);

    /// <summary>
    /// Plain text: no NUL bytes. Deliberately doesn't insist on UTF-8, because Excel's default
    /// "CSV" export is Windows-1252 (a £ sign is not valid UTF-8).
    /// </summary>
    public static bool LooksLikeText(ReadOnlySpan<byte> head) => head.IndexOf((byte)0) < 0;

    public static bool LooksLikeJson(ReadOnlySpan<byte> head)
    {
        if (!LooksLikeText(head)) return false;
        if (head.StartsWith(Utf8Bom)) head = head[Utf8Bom.Length..];

        foreach (var b in head)
        {
            if (b is (byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n') continue;
            return b is (byte)'{' or (byte)'[';
        }

        return false;
    }
}
