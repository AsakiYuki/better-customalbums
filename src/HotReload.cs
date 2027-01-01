using System.Collections.Concurrent;
using CustomAlbums.Data;
using CustomAlbums.Managers;
using HarmonyLib;
using MelonLoader;

namespace BetterCustomAlbums;

/// <summary>
/// CustomAlbums already knows how to add and remove a chart in the running game. This replaces its unreliable file
/// watcher, feeds its queues, and teaches it about packs (.mdp).
/// </summary>
internal static class HotReload
{
    private const string PackMember = "pack-member:";
    private static ConcurrentQueue<string> _toAdd = null!;
    private static ConcurrentQueue<string> _toDelete = null!;
    private static Dictionary<string, int> _uidHistory = null!;
    private static List<Pack> _packs = null!;

    public static void Start(HarmonyLib.Harmony harmony, MelonLogger.Instance log, string folder)
    {
        // 4.2.1 kept the names used below but changed what the delete queue takes, so the names alone prove nothing.
        var version = typeof(AlbumManager).Assembly.GetName().Version;
        if (version != new Version(4, 2, 0, 0))
        {
            log.Warning($"CustomAlbums {version} found: its own hot reload stays in use, because this mod only knows 4.2.0.");
            return;
        }

        var manager = AccessTools.TypeByName("CustomAlbums.Managers.HotReloadManager");
        var startWatcher = AccessTools.Method(manager, "OnLateInitializeMelon");
        var getByUid = AccessTools.Method(typeof(AlbumManager), "GetByUid");
        var loadOne = AccessTools.Method(typeof(AlbumManager), "LoadOne", new[] { typeof(string) });
        if (startWatcher == null || getByUid == null || loadOne == null
            || AccessTools.PropertyGetter(manager, "AlbumsToAdd")?.Invoke(null, null) is not ConcurrentQueue<string> toAdd
            || AccessTools.PropertyGetter(manager, "AlbumsToDelete")?.Invoke(null, null) is not ConcurrentQueue<string> toDelete
            || AccessTools.Field(typeof(AlbumManager), "UidHistory")?.GetValue(null) is not Dictionary<string, int> history
            || AccessTools.Field(typeof(PackManager), "Packs")?.GetValue(null) is not List<Pack> packs)
        {
            log.Error("This CustomAlbums 4.2.0 is not the expected one; hot reload is left as it was.");
            return;
        }

        (_toAdd, _toDelete, _uidHistory, _packs) = (toAdd, toDelete, history, packs);
        harmony.Patch(startWatcher, new HarmonyMethod(typeof(HotReload), nameof(SkipOriginal)));
        harmony.Patch(getByUid, new HarmonyMethod(typeof(HotReload), nameof(OnlyCustomUid)));
        harmony.Patch(loadOne, new HarmonyMethod(typeof(HotReload), nameof(LoadPackOrMember)));
        var scanner = new AlbumScanner(folder);
        new Thread(() => Watch(scanner, log)) { IsBackground = true, Name = "BetterCustomAlbums" }.Start();
    }

    private static bool SkipOriginal() => false;

    /// <summary>
    /// GetByUid cuts four characters ("999-") off any uid. For a song of the game, such as "26-5", it throws, which
    /// stops hot reload for as long as that song is selected. Skipping it gives null: not a custom chart.
    /// </summary>
    private static bool OnlyCustomUid(string uid) => uid?.StartsWith("999-") == true;

    private static void Watch(AlbumScanner scanner, MelonLogger.Instance log)
    {
        while (true)
        {
            Thread.Sleep(1000);
            try
            {
                var (removed, added) = scanner.Poll();
                if (removed.Count + added.Count == 0) continue;
                foreach (var path in removed) log.Msg("Removing " + Path.GetFileName(path));
                foreach (var path in added) log.Msg("Adding " + Path.GetFileName(path));
                // Queued together on the main thread, so a reload never adds before it removes.
                Main.Post(() =>
                {
                    foreach (var key in removed.SelectMany(KeysOf)) _toDelete.Enqueue(key);
                    foreach (var path in added) _toAdd.Enqueue(path);
                });
            }
            catch (Exception e)
            {
                log.Warning("Could not scan Custom_Albums: " + e.Message);
            }
        }
    }

    private static IEnumerable<string> KeysOf(string path) => AlbumScanner.IsPack(path)
        ? AlbumManager.LoadedAlbums.Where(album => SamePath(album.Value.Path, path)).Select(album => album.Key).ToList()
        : new List<string> { AlbumScanner.AlbumKey(path) };

    private static bool SamePath(string a, string b) =>
        Path.GetFullPath(a).Equals(Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// CustomAlbums adds one chart per queue entry. For a pack, load all of it, answer with its first chart and queue
    /// the others; they are loaded already, so their turn only hands them over.
    /// </summary>
    private static bool LoadPackOrMember(string path, ref Album? __result)
    {
        if (path.StartsWith(PackMember))
        {
            __result = AlbumManager.LoadedAlbums.GetValueOrDefault(path[PackMember.Length..]);
            return false;
        }
        if (!AlbumScanner.IsPack(path)) return true;

        _packs.RemoveAll(pack => SamePath(pack.Path, path));
        // A pack owns one unbroken range of numbers. Forget removed charts, or a reload would reuse their old numbers.
        foreach (var name in _uidHistory.Keys.Where(name => !AlbumManager.LoadedAlbums.ContainsKey(name)).ToList())
            _uidHistory.Remove(name);
        var albums = AlbumManager.LoadPack(path)?.Albums ?? new List<Album>();
        // Not reset by CustomAlbums when a pack fails to load; every later chart would count as part of it.
        AccessTools.PropertySetter(typeof(AlbumManager), "CurrentPack")?.Invoke(null, new object?[] { null });
        foreach (var album in albums.Skip(1)) _toAdd.Enqueue(PackMember + album.AlbumName);
        __result = albums.FirstOrDefault();
        return false;
    }
}
