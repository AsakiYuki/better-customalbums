using Il2CppAssets.Scripts.PeroTools.Commons;
using Il2CppAssets.Scripts.PeroTools.Managers;
using MelonLoader;
using NVorbis;
using UnityEngine;
using UnityEngine.UI;
using static BetterCustomAlbums.Ui;
using Object = UnityEngine.Object;

namespace BetterCustomAlbums;

/// <summary>The in-game mdmc.moe window. Real UI objects, so clicks do not reach the menu behind it.</summary>
public sealed class Browser
{
    private const int PageSize = 10;
    private static readonly string[] Sorts = { "latest", "likes", "trending" };
    private static readonly Color Backdrop = new(0, 0, 0, 0.75f);
    private static readonly Color Window = new(0.24f, 0.16f, 0.44f);
    private static readonly Color Card = new(0.15f, 0.09f, 0.30f);
    private static readonly (string Name, int Min, int Max)[] Levels =
        { ("all", 0, 0), ("1-5", 1, 5), ("6-8", 6, 8), ("9-10", 9, 10), ("11+", 11, 0) };

    // Kept for the whole session: a download goes on when the window is closed.
    private static readonly Dictionary<string, float> Downloads = new();

    private readonly string _folder;
    private readonly MelonLogger.Instance _log;
    private readonly GameObject _root;
    private readonly Transform _window;
    private readonly Image _searchFrame;
    private readonly Text _searchText;
    private readonly Text _sortLabel;
    private readonly Text _levelLabel;
    private readonly AudioSource _demo;
    private readonly Text _status;
    private readonly List<Object> _textures = new();
    private readonly Dictionary<string, (Button Button, Text Label)> _buttons = new();
    private GameObject? _list;
    private string _query = "";
    private int _cursor;
    private bool _typing;
    private float _lastKey;
    private int _level;
    private int _demoNumber;
    private AudioClip? _demoClip;
    private Text? _demoLabel;
    private bool _musicWasMuted;
    private int _sort;
    private int _page = 1;
    private int _pages = 1;
    private int _request;

    public Browser(string folder, Action close, MelonLogger.Instance log)
    {
        _folder = folder;
        _log = log;

        _root = new GameObject("BetterCustomAlbums");
        Object.DontDestroyOnLoad(_root);
        var canvas = _root.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 30000;
        var scaler = _root.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 1;
        _root.AddComponent<GraphicRaycaster>();

        var backdrop = Box(_root.transform, Backdrop, 0, 0, 0, 0).rectTransform;
        backdrop.anchorMin = Vector2.zero;
        backdrop.anchorMax = Vector2.one;
        backdrop.sizeDelta = Vector2.zero;
        var window = Box(_root.transform, Window, 0, 0, 1600, 960).rectTransform;
        window.anchorMin = window.anchorMax = window.pivot = new Vector2(0.5f, 0.5f);
        window.anchoredPosition = Vector2.zero;
        _window = window;

        Label(_window, "mdmc.moe", 36, 30, 20, 220, 60);
        _searchFrame = Box(_window, Color.white, 226, 16, 638, 68);
        _searchText = Label(Box(_window, Card, 230, 20, 630, 60).transform, "", 28, 15, 0, 600, 60);
        MakeButton(_window, "Search", 875, 20, 130, 60, () => Load(1));
        _sortLabel = MakeButton(_window, "", 1020, 20, 240, 60, () =>
        {
            _sort = (_sort + 1) % Sorts.Length;
            Load(1);
        }).Label;
        _levelLabel = MakeButton(_window, "", 1275, 20, 220, 60, () =>
        {
            _level = (_level + 1) % Levels.Length;
            Load(1);
        }).Label;
        _demo = _root.AddComponent<AudioSource>();
        MakeButton(_window, "X", 1510, 20, 60, 60, close);
        MakeButton(_window, "< Prev", 30, 885, 160, 55, () => Load(_page - 1));
        MakeButton(_window, "Next >", 1410, 885, 160, 55, () => Load(_page + 1));
        _status = Label(_window, "", 26, 210, 885, 1180, 55, TextAnchor.MiddleCenter);
        Load(1);
    }

    private bool Alive => _root != null;

    public void Destroy()
    {
        _request++;
        ClearList();
        Object.Destroy(_root);
    }

    public void Update()
    {
        if (_demoClip != null && !_demo.isPlaying) StopDemo();
        UpdateQuery();
        if (Main.Pressed(KeyCode.Return) || Main.Pressed(KeyCode.KeypadEnter)) Load(1);
    }

    /// <summary>Not an InputField: the game takes the focus away from it when Space is pressed.</summary>
    private void UpdateQuery()
    {
        var (before, cursorBefore) = (_query, _cursor);
        var control = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
        if (Main.Pressed(KeyCode.LeftArrow)) _cursor = Math.Max(_cursor - 1, 0);
        if (Main.Pressed(KeyCode.RightArrow)) _cursor = Math.Min(_cursor + 1, _query.Length);
        if (Main.Pressed(KeyCode.Home)) _cursor = 0;
        if (Main.Pressed(KeyCode.End)) _cursor = _query.Length;
        if (Main.Pressed(KeyCode.Delete) && _cursor < _query.Length) _query = _query.Remove(_cursor, 1);
        if (control && Main.Pressed(KeyCode.V)) Insert(GUIUtility.systemCopyBuffer ?? "");
        foreach (var c in Input.inputString ?? "")
        {
            if (c != '\b')
            {
                if (!control) Insert(c.ToString());
            }
            else if (control) (_query, _cursor) = (_query[_cursor..], 0);
            else if (_cursor > 0) _query = _query.Remove(--_cursor, 1);
        }
        if (_query != before || _cursor != cursorBefore) (_typing, _lastKey) = (true, Time.unscaledTime);
        else if (Input.GetMouseButtonDown(0))
        {
            _typing = RectTransformUtility.RectangleContainsScreenPoint(_searchFrame.rectTransform, Input.mousePosition, null);
            _lastKey = Time.unscaledTime;
        }
        ShowQuery();
    }

    private void Insert(string text)
    {
        text = string.Concat(text.Where(c => !char.IsControl(c)));
        text = text[..Math.Min(text.Length, 100 - _query.Length)];
        _query = _query.Insert(_cursor, text);
        _cursor += text.Length;
    }

    /// <summary>A bright frame and a blinking cursor show that the box takes the typed text.</summary>
    private void ShowQuery()
    {
        _searchFrame.color = _typing ? Color.white : Muted;
        // Blinks only at the end of the text; further left the rest of the text would jump.
        var cursorOn = _typing && (_cursor < _query.Length || (Time.unscaledTime - _lastKey) % 1 < 0.5f);
        var hint = !_typing && _query.Length == 0;
        _searchText.text = hint ? "Click or type to search..." : cursorOn ? _query.Insert(_cursor, "|") : _query;
        _searchText.color = hint ? new Color(1, 1, 1, 0.4f) : Color.white;
    }

    private void Load(int page)
    {
        if (page < 1 || page > Math.Max(_pages, 1)) return;
        var request = ++_request;
        var (query, sort) = (_query.Trim(), Sorts[_sort]);
        var (levelName, minLevel, maxLevel) = Levels[_level];
        _sortLabel.text = "Sort: " + sort;
        _levelLabel.text = "Level: " + levelName;
        _status.text = "Loading...";
        Task.Run(async () =>
        {
            try
            {
                var result = await MdmcClient.Search(query, sort, page, PageSize, minLevel, maxLevel);
                var installed = result.Charts.Select(chart => MdmcClient.IsInstalled(chart, _folder)).ToArray();
                Main.Post(() =>
                {
                    if (request != _request) return;
                    (_page, _pages) = (page, result.TotalPages);
                    Show(result.Charts, installed, request);
                });
            }
            catch (Exception e)
            {
                _log.Warning("mdmc.moe search failed: " + e.Message);
                Main.Post(() =>
                {
                    if (request == _request) _status.text = "Could not reach mdmc.moe. Press Search to try again.";
                });
            }
        });
    }

    private void Show(Chart[] charts, bool[] installed, int request)
    {
        ClearList();
        _list = new GameObject("List");
        Place(_list.AddComponent<RectTransform>(), _window, 0, 100, 1600, 780);
        _status.text = charts.Length == 0 ? "No charts found." : $"Page {_page} / {_pages}";

        for (var i = 0; i < charts.Length; i++)
        {
            var chart = charts[i];
            var card = Box(_list.transform, Card, 30 + i % 2 * 780, i / 2 * 154, 760, 144).transform;
            var cover = new GameObject("Cover").AddComponent<RawImage>();
            Place(cover.rectTransform, card, 8, 8, 128, 128);
            cover.color = Muted;
            LoadCover(chart, cover, request);
            Text? demoLabel = null;
            demoLabel = MakeButton(card, "Play", 36, 100, 72, 34, () => ToggleDemo(chart, demoLabel!)).Label;

            var levels = string.Join(" / ", (chart.Sheets ?? Array.Empty<Sheet>())
                .OrderBy(sheet => sheet.Map).Select(sheet => sheet.Difficulty));
            Label(card, chart.Title ?? "?", 28, 150, 8, 430, 44);
            Label(card, chart.Artist ?? "", 21, 150, 52, 430, 34);
            Label(card, $"Lv. {levels}   by {chart.Charter}", 21, 150, 92, 430, 34);
            _buttons[chart.Id] = MakeButton(card, "", 592, 42, 156, 60, () => StartDownload(chart));
            SetState(chart.Id, installed[i] ? "Installed" : "Download", !installed[i]);
            if (Downloads.TryGetValue(chart.Id, out var progress)) ShowProgress(chart.Id, progress);
        }
    }

    private void LoadCover(Chart chart, RawImage image, int request) => Task.Run(async () =>
    {
        try
        {
            var bytes = await MdmcClient.Cover(chart);
            Main.Post(() =>
            {
                if (request != _request) return;
                var texture = new Texture2D(2, 2);
                _textures.Add(texture);
                if (!ImageConversion.LoadImage(texture, bytes)) return;
                image.texture = texture;
                image.color = Color.white;
            });
        }
        catch (Exception)
        {
            // A chart without a cover keeps the plain square.
        }
    });

    private void StartDownload(Chart chart)
    {
        if (!Downloads.TryAdd(chart.Id, 0)) return;
        ShowProgress(chart.Id, 0);
        var shown = 0f;
        Task.Run(async () =>
        {
            string? error = null;
            try
            {
                await MdmcClient.Download(chart, _folder, progress =>
                {
                    if (progress - shown < 0.01f) return;
                    shown = progress;
                    Main.Post(() =>
                    {
                        if (!Downloads.ContainsKey(chart.Id)) return;
                        Downloads[chart.Id] = progress;
                        ShowProgress(chart.Id, progress);
                    });
                });
                _log.Msg("Downloaded " + chart.Title);
            }
            catch (Exception e)
            {
                error = e.Message;
                _log.Warning($"Could not download {chart.Title}: {error}");
            }

            Main.Post(() =>
            {
                Downloads.Remove(chart.Id);
                SetState(chart.Id, error == null ? "Installed" : "Retry", error != null);
                if (error != null && Alive) _status.text = $"Download failed: {error}";
            });
        });
    }

    private void ShowProgress(string id, float progress) => SetState(id, $"{progress * 100:0}%", false);

    private void SetState(string id, string text, bool enabled)
    {
        if (!Alive || !_buttons.TryGetValue(id, out var button)) return;
        button.Label.text = text;
        button.Button.interactable = enabled;
        button.Button.image.color = enabled ? Accent : Muted;
    }

    private void ToggleDemo(Chart chart, Text label)
    {
        var stopOnly = _demoLabel == label;
        StopDemo();
        if (stopOnly) return;
        _demoLabel = label;
        label.text = "...";
        var music = Singleton<AudioManager>.instance.bgm;
        if (music != null) (_musicWasMuted, music.mute) = (music.mute, true);

        var number = _demoNumber;
        Task.Run(async () =>
        {
            try
            {
                var (samples, channels, rate) = Decode(await MdmcClient.Demo(chart));
                Main.Post(() =>
                {
                    if (number == _demoNumber) PlayDemo(samples, channels, rate);
                });
            }
            catch (Exception e)
            {
                _log.Warning($"Could not play the demo of {chart.Title}: {e.Message}");
                Main.Post(() =>
                {
                    if (number != _demoNumber) return;
                    StopDemo();
                    _status.text = "Could not play this demo.";
                });
            }
        });
    }

    /// <summary>Decoded here with CustomAlbums' library, because the game was built without Unity's own decoder.</summary>
    private static (float[] Samples, int Channels, int Rate) Decode(byte[] ogg)
    {
        using var reader = new VorbisReader(new MemoryStream(ogg));
        var samples = new float[reader.TotalSamples * reader.Channels];
        int read, done = 0;
        while (done < samples.Length && (read = reader.ReadSamples(samples, done, samples.Length - done)) > 0) done += read;
        return (samples, reader.Channels, reader.SampleRate);
    }

    private void PlayDemo(float[] samples, int channels, int rate)
    {
        _demoClip = AudioClip.Create("mdmc demo", samples.Length / channels, channels, rate, false);
        _demoClip.SetData(samples, 0);
        _demo.clip = _demoClip;
        _demo.volume = Singleton<AudioManager>.instance.bgmVolume;
        _demo.Play();
        _demoLabel!.text = "Stop";
    }

    private void StopDemo()
    {
        if (_demoLabel == null) return;
        _demoNumber++;
        _demoLabel.text = "Play";
        _demoLabel = null;
        _demo.Stop();
        if (_demoClip != null) Object.Destroy(_demoClip);
        _demoClip = null;
        var music = Singleton<AudioManager>.instance.bgm;
        if (music != null) music.mute = _musicWasMuted;
    }

    private void ClearList()
    {
        StopDemo();
        _buttons.Clear();
        if (_list != null) Object.Destroy(_list);
        foreach (var texture in _textures) Object.Destroy(texture);
        _textures.Clear();
    }
}
