using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace BetterCustomAlbums;

public sealed record Sheet(
    [property: JsonPropertyName("difficulty")] string? Difficulty,
    [property: JsonPropertyName("map")] int Map,
    [property: JsonPropertyName("hash")] string? Hash);

public sealed record Chart(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("title")] string? Title,
    [property: JsonPropertyName("titleRomanized")] string? TitleRomanized,
    [property: JsonPropertyName("artist")] string? Artist,
    [property: JsonPropertyName("charter")] string? Charter,
    [property: JsonPropertyName("sheets")] Sheet[]? Sheets);

public sealed record ChartPage(
    [property: JsonPropertyName("charts")] Chart[] Charts,
    [property: JsonPropertyName("totalPages")] int TotalPages);

public static class MdmcClient
{
    private const string Api = "https://api.mdmc.moe/v3/charts";
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(5) };

    public static async Task<ChartPage> Search(string query, string sort, int page, int limit,
        int minLevel = 0, int maxLevel = 0)
    {
        var url = $"{Api}?sort={sort}&order=desc&page={page}&limit={limit}";
        if (query.Length > 0) url += "&q=" + Uri.EscapeDataString(query);
        if (minLevel > 0) url += "&minDiff=" + minLevel;
        if (maxLevel > 0) url += "&maxDiff=" + maxLevel;
        return JsonSerializer.Deserialize<ChartPage>(await Http.GetStringAsync(url))
               ?? throw new InvalidDataException("empty answer from mdmc.moe");
    }

    public static Task<byte[]> Cover(Chart chart) => Http.GetByteArrayAsync(Cdn(chart) + "cover.png");

    public static Task<byte[]> Demo(Chart chart) => Http.GetByteArrayAsync(Cdn(chart) + "demo.ogg");

    private static string Cdn(Chart chart) => $"https://cdn.mdmc.moe/charts/{Uri.EscapeDataString(chart.Id)}/";

    /// <summary>Downloads to a .part file and renames it once it is a valid chart, so the scanner sees only whole files.</summary>
    public static async Task Download(Chart chart, string folder, Action<float> progress)
    {
        var target = Path.Combine(folder, FileName(chart));
        if (File.Exists(target)) target = AlternativePath(chart, folder);
        var part = target + ".part";
        try
        {
            using (var response = await Http.GetAsync($"{Api}/{Uri.EscapeDataString(chart.Id)}/download",
                       HttpCompletionOption.ResponseHeadersRead))
            {
                response.EnsureSuccessStatusCode();
                var total = response.Content.Headers.ContentLength ?? 0;
                await using var input = await response.Content.ReadAsStreamAsync();
                await using var output = File.Create(part);
                var buffer = new byte[81920];
                long done = 0;
                int read;
                while ((read = await input.ReadAsync(buffer)) > 0)
                {
                    await output.WriteAsync(buffer.AsMemory(0, read));
                    done += read;
                    if (total > 0) progress((float)done / total);
                }
            }

            if (!AlbumScanner.IsComplete(part)) throw new InvalidDataException("the download is not a valid chart");
            File.Move(part, target);
        }
        finally
        {
            File.Delete(part);
        }
    }

    /// <summary>Two charts can share a title, so a file with the right name counts only if its maps match.</summary>
    public static bool IsInstalled(Chart chart, string folder) =>
        File.Exists(AlternativePath(chart, folder)) || HasSameMaps(Path.Combine(folder, FileName(chart)), chart);

    private static bool HasSameMaps(string path, Chart chart)
    {
        if (!File.Exists(path)) return false;
        try
        {
            using var zip = ZipFile.OpenRead(path);
            return (chart.Sheets ?? Array.Empty<Sheet>()).All(sheet =>
            {
                var entry = zip.GetEntry($"map{sheet.Map}.bms");
                if (entry == null) return false;
                using var stream = entry.Open();
                using var md5 = MD5.Create();
                return Convert.ToHexString(md5.ComputeHash(stream))
                    .Equals(sheet.Hash, StringComparison.OrdinalIgnoreCase);
            });
        }
        catch (Exception e) when (e is IOException or InvalidDataException)
        {
            return false;
        }
    }

    private static string AlternativePath(Chart chart, string folder) =>
        Path.Combine(folder, $"{Path.GetFileNameWithoutExtension(FileName(chart))} [{SafeName(chart.Id)}].mdm");

    /// <summary>Same name as a download from the website, because CustomAlbums keys saved scores by file name.</summary>
    public static string FileName(Chart chart)
    {
        var name = SafeName(string.IsNullOrWhiteSpace(chart.TitleRomanized) ? chart.Title : chart.TitleRomanized);
        return (name.Length > 0 ? name : SafeName(chart.Id)) + ".mdm";
    }

    private static string SafeName(string? name)
    {
        var safe = string.Concat((name ?? "").Select(c => c < ' ' || "<>:\"/\\|?*".Contains(c) ? '_' : c));
        return (safe.Length > 100 ? safe[..100] : safe).Trim(' ', '.');
    }
}
