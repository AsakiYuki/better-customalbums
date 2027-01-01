using System.IO.Compression;
using BetterCustomAlbums;

var root = Directory.CreateTempSubdirectory("bca-test").FullName;
try
{
    byte[] Zip(string text)
    {
        var memory = new MemoryStream();
        using (var zip = new ZipArchive(memory, ZipArchiveMode.Create))
        using (var writer = new StreamWriter(zip.CreateEntry("info.json").Open()))
            writer.Write(text);
        return memory.ToArray();
    }

    var song = Path.Combine(root, "song.mdm");
    File.WriteAllBytes(Path.Combine(root, "old.mdm"), Zip("old"));
    var scanner = new AlbumScanner(root);
    Expect("charts present at start are not reported", scanner.Poll(), 0, 0);

    File.WriteAllBytes(song, Zip("one")[..40]);
    scanner.Poll();
    Expect("a partial copy is not loaded, even when it stalls", scanner.Poll(), 0, 0);

    File.WriteAllBytes(song, Zip("one"));
    Expect("a file that just changed waits one poll", scanner.Poll(), 0, 0);
    Expect("the finished copy is added", scanner.Poll(), 0, 1);
    Expect("it is added once", scanner.Poll(), 0, 0);

    File.WriteAllBytes(song, Zip("longer text"));
    scanner.Poll();
    Expect("a changed chart is reloaded", scanner.Poll(), 1, 1);

    File.Move(song, Path.Combine(root, "renamed.mdm"));
    Expect("a rename removes the old chart", scanner.Poll(), 1, 0);
    Expect("and adds the new one", scanner.Poll(), 0, 1);

    var folder = Directory.CreateDirectory(Path.Combine(root, "my chart")).FullName;
    File.WriteAllText(Path.Combine(folder, "info.json"), "{}");
    scanner.Poll();
    Expect("a folder chart is added", scanner.Poll(), 0, 1);
    Directory.Delete(folder, true);
    Expect("a deleted folder is removed", scanner.Poll(), 1, 0);

    var packFile = Path.Combine(root, "pack.mdp");
    File.WriteAllBytes(packFile, Zip("not a pack"));
    scanner.Poll();
    Expect("a pack without charts is not loaded", scanner.Poll(), 0, 0);
    using (var zip = new ZipArchive(File.Create(packFile), ZipArchiveMode.Create))
        foreach (var name in new[] { "pack.json", "a.mdm" })
            zip.CreateEntry(name).Open().Dispose();
    scanner.Poll();
    Expect("a pack is added", scanner.Poll(), 0, 1);

    Check("file key", AlbumScanner.AlbumKey(song) == "album_song");
    Check("folder key", AlbumScanner.AlbumKey(folder) == "album_my chart_folder");

    Chart Named(string? title, string? romanized = null) => new("abc", title, romanized, null, null, null);
    Check("a title cannot leave the folder", MdmcClient.FileName(Named("../../a/b")) == "_.._a_b.mdm");
    Check("an empty title uses the id", MdmcClient.FileName(Named("..")) == "abc.mdm");

    Check("a romanized title names the file, as on the website",
        MdmcClient.FileName(Named("少女A", "Young Girl A")) == "Young Girl A.mdm");

    if (args.Contains("--online"))
    {
        var page = await MdmcClient.Search("meteor", "latest", 1, 10);
        Check("search finds charts", page.Charts.Length > 0);
        var hard = await MdmcClient.Search("", "latest", 1, 5, 11);
        Check("the level filter works", hard.Charts.All(c => c.Sheets!.Any(s => s.Difficulty!.StartsWith("1"))));
        var chart = page.Charts[0];
        Check("not installed before", !MdmcClient.IsInstalled(chart, root));
        await MdmcClient.Download(chart, root, _ => { });
        Check("installed after, by map hash", MdmcClient.IsInstalled(chart, root));
        scanner.Poll();
        Expect("a download is picked up", scanner.Poll(), 0, 1);
    }
    Console.WriteLine("all tests passed");
}
finally
{
    Directory.Delete(root, true);
}

static void Expect(string what, (List<string> Removed, List<string> Added) result, int removed, int added) =>
    Check($"{what} (removed {result.Removed.Count}, added {result.Added.Count})",
        result.Removed.Count == removed && result.Added.Count == added);

static void Check(string what, bool ok)
{
    if (!ok) throw new Exception("FAILED: " + what);
    Console.WriteLine("ok  " + what);
}
