using System.Collections.Concurrent;
using BetterCustomAlbums;
using HarmonyLib;
using Il2CppAssets.Scripts.PeroTools.UI;
using Il2CppAssets.Scripts.UI.Panels;
using MelonLoader;
using UnityEngine;
using Object = UnityEngine.Object;

[assembly: MelonInfo(typeof(BetterCustomAlbums.Main), "BetterCustomAlbums", "1.0.0", "asakiyuki")]
[assembly: MelonGame("PeroPeroGames", "MuseDash")]
[assembly: MelonAdditionalDependencies("CustomAlbums")]

namespace BetterCustomAlbums;

public sealed class Main : MelonMod
{
    private const string MenuScene = "UISystem_PC";
    private static readonly string Folder = Path.GetFullPath("Custom_Albums");
    private static readonly ConcurrentQueue<Action> MainThread = new();

    private static MelonPreferences_Entry<KeyCode> _hotkey = null!;
    private static bool _openRequested;
    private static int _blockedUntilFrame = -1;
    private static bool _ownInput;
    private Browser? _browser;
    private bool _inMenu;
    private float _nextButtonCheck;

    /// <summary>Unity objects may be touched only on the main thread; background work returns through here.</summary>
    public static void Post(Action action) => MainThread.Enqueue(action);

    /// <summary>Like Input.GetKeyDown, but not stopped by the block that is active while the browser is open.</summary>
    public static bool Pressed(KeyCode key)
    {
        _ownInput = true;
        try
        {
            return Input.GetKeyDown(key);
        }
        finally
        {
            _ownInput = false;
        }
    }

    private static bool InputBlocked => Time.frameCount <= _blockedUntilFrame;

    private static bool UnlessBlocked() => !InputBlocked;

    private static bool KeyUnlessBlocked(ref bool __result)
    {
        if (_ownInput || !InputBlocked) return true;
        __result = false;
        return false;
    }

    public override void OnInitializeMelon()
    {
        _hotkey = MelonPreferences.CreateCategory("BetterCustomAlbums")
            .CreateEntry("BrowserHotkey", KeyCode.F8, "Key that opens the mdmc.moe browser");

        // Typing in the search box must not press the game's or another mod's hotkeys.
        var skip = new HarmonyMethod(typeof(Main), nameof(UnlessBlocked));
        HarmonyInstance.Patch(AccessTools.Method(typeof(InputKeyBinding), "Update"), skip);
        HarmonyInstance.Patch(AccessTools.Method(typeof(InputKeyBinding), "LateUpdate"), skip);
        HarmonyInstance.Patch(AccessTools.Method(typeof(Input), nameof(Input.GetKeyDown), new[] { typeof(KeyCode) }),
            new HarmonyMethod(typeof(Main), nameof(KeyUnlessBlocked)));

        HotReload.Start(HarmonyInstance, LoggerInstance, Folder);
    }

    /// <summary>
    /// Nobody finds a window that only a hotkey opens, so the song list gets a button. It is looked up once a second
    /// because a Harmony patch on PnlStage.PreWarm, which CustomAlbums patches too, crashed the game.
    /// </summary>
    private void AddMenuButton()
    {
        if (!_inMenu || _browser != null || Time.unscaledTime < _nextButtonCheck) return;
        _nextButtonCheck = Time.unscaledTime + 1;
        var songList = Object.FindObjectOfType<PnlStage>();
        if (songList != null)
            Ui.MenuButton(songList.transform, $"DOWNLOAD SONGS  [{_hotkey.Value}]", () => _openRequested = true);
    }

    public override void OnSceneWasLoaded(int buildIndex, string sceneName)
    {
        _inMenu = sceneName == MenuScene;
        if (!_inMenu) CloseBrowser();
    }

    public override void OnUpdate()
    {
        while (MainThread.TryDequeue(out var action))
        {
            try
            {
                action();
            }
            catch (Exception e)
            {
                LoggerInstance.Error(e);
            }
        }

        // After closing, stay blocked until the key is up, or Escape would also leave the menu behind the window.
        if (_browser != null || (InputBlocked && Input.anyKey)) _blockedUntilFrame = Time.frameCount + 1;

        if (_browser != null && (Pressed(KeyCode.Escape) || Pressed(_hotkey.Value))) CloseBrowser();
        else if (_browser == null && _inMenu && (_openRequested || Pressed(_hotkey.Value)))
            _browser = new Browser(Folder, CloseBrowser, LoggerInstance);
        else _browser?.Update();
        _openRequested = false;
        AddMenuButton();
    }

    private void CloseBrowser()
    {
        _browser?.Destroy();
        _browser = null;
    }
}
