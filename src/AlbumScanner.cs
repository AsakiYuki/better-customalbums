using System.IO.Compression;

namespace BetterCustomAlbums;

/// <summary>
/// Finds added, changed and removed charts by comparing directory snapshots.
/// Polling instead of FileSystemWatcher: a native Linux process copying into the folder is not stopped by
/// Wine file locks, so an event can arrive while the archive is still incomplete.
/// </summary>
public sealed class AlbumScanner
{
    private readonly string _root;
    private readonly Dictionary<string, string> _known;
    private Dictionary<string, string> _previous = new();

    public AlbumScanner(string root)
    {
        _root = root;
        _known = Snapshot();
    }

    /// <summary>A changed chart is in both lists: remove first, then add.</summary>
    public (List<string> Removed, List<string> Added) Poll()
    {
        var current = Snapshot();
        var removed = _known.Keys.Where(path => !current.ContainsKey(path)).ToList();
        var added = new List<string>();
        foreach (var path in removed) _known.Remove(path);

        foreach (var (path, stamp) in current)
        {
            _known.TryGetValue(path, out var knownStamp);
            if (knownStamp == stamp) continue;
            // Wait for two equal snapshots and a readable chart, so a running copy is never loaded.
            if (_previous.GetValueOrDefault(path) != stamp || !IsComplete(path)) continue;
            if (knownStamp != null) removed.Add(path);
            added.Add(path);
            _known[path] = stamp;
        }

        _previous = current;
        return (removed, added);
    }

    /// <summary>The key CustomAlbums gives a chart that is not in a pack.</summary>
    public static string AlbumKey(string path) => path.EndsWith(".mdm", StringComparison.OrdinalIgnoreCase)
        ? "album_" + Path.GetFileNameWithoutExtension(path)
        : "album_" + Path.GetFileName(path) + "_folder";

    public static bool IsPack(string path) => path.EndsWith(".mdp", StringComparison.OrdinalIgnoreCase);

    public static bool IsComplete(string path)
    {
        try
        {
            if (Directory.Exists(path)) return new FileInfo(Path.Combine(path, "info.json")).Length > 0;
            // The zip directory is at the end of the file, so a partial copy fails to open.
            using var zip = ZipFile.OpenRead(path);
            return IsPack(path)
                ? zip.Entries.Any(entry => entry.Name.EndsWith(".mdm")) && zip.Entries.Any(entry => entry.Name.EndsWith(".json"))
                : zip.GetEntry("info.json") != null;
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private Dictionary<string, string> Snapshot()
    {
        var result = new Dictionary<string, string>();
        foreach (var file in new DirectoryInfo(_root).EnumerateFiles()
                     .Where(file => file.Extension.ToLowerInvariant() is ".mdm" or ".mdp"))
            result[file.FullName] = Stamp(file);
        foreach (var folder in new DirectoryInfo(_root).EnumerateDirectories())
        {
            if (!File.Exists(Path.Combine(folder.FullName, "info.json"))) continue;
            result[folder.FullName] = string.Join('|', folder.EnumerateFiles()
                .OrderBy(file => file.Name, StringComparer.Ordinal)
                .Select(file => file.Name + Stamp(file)));
        }
        return result;
    }

    private static string Stamp(FileInfo file) => $":{file.Length}:{file.LastWriteTimeUtc.Ticks}";
}
