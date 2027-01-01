using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace BetterCustomAlbums;

/// <summary>Small builders for Unity UI objects.</summary>
internal static class Ui
{
    public static readonly Color Accent = new(0.80f, 0.10f, 0.70f);
    public static readonly Color Muted = new(0.35f, 0.30f, 0.45f);
    private const string MenuButtonName = "BetterCustomAlbumsButton";

    /// <summary>The button on the song list, under the game's back arrow.</summary>
    public static void MenuButton(Transform panel, string text, Action click)
    {
        if (panel.Find(MenuButtonName) != null) return;
        MakeButton(panel, text, 30, 130, 330, 60, click).Button.gameObject.name = MenuButtonName;
    }

    private static Font? _font;

    private static Font GameFont => _font != null ? _font : _font = FindFont();

    private static Font FindFont()
    {
        // The song list must show Japanese, Chinese and Korean titles, so borrow the font the menu uses most.
        var used = Object.FindObjectsOfType<Text>().Where(text => text.font != null)
            .GroupBy(text => text.font.name).OrderByDescending(group => group.Count()).FirstOrDefault();
        return used?.First().font ?? Resources.GetBuiltinResource<Font>("Arial.ttf");
    }

    public static (Button Button, Text Label) MakeButton(Transform parent, string text, float x, float y, float width,
        float height, Action click)
    {
        var box = Box(parent, Accent, x, y, width, height);
        var button = box.gameObject.AddComponent<Button>();
        button.targetGraphic = box;
        // No keyboard focus moves: arrow keys must not select buttons.
        button.navigation = new Navigation { mode = Navigation.Mode.None };
        button.onClick.AddListener((Action)(() =>
        {
            // A clicked button stays selected, and then Space or Enter would press it again.
            UnityEngine.EventSystems.EventSystem.current?.SetSelectedGameObject(null);
            click();
        }));
        return (button, Label(box.transform, text, 26, 0, 0, width, height, TextAnchor.MiddleCenter));
    }

    public static Image Box(Transform parent, Color color, float x, float y, float width, float height)
    {
        var image = new GameObject("Box").AddComponent<Image>();
        image.color = color;
        Place(image.rectTransform, parent, x, y, width, height);
        return image;
    }

    public static Text Label(Transform parent, string content, int size, float x, float y, float width, float height,
        TextAnchor anchor = TextAnchor.MiddleLeft)
    {
        var text = new GameObject("Label").AddComponent<Text>();
        text.font = GameFont;
        text.fontSize = size;
        text.alignment = anchor;
        text.color = Color.white;
        text.supportRichText = false;
        text.raycastTarget = false;
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        text.verticalOverflow = VerticalWrapMode.Truncate;
        text.resizeTextForBestFit = true;
        text.resizeTextMinSize = 14;
        text.resizeTextMaxSize = size;
        text.text = content;
        Place(text.rectTransform, parent, x, y, width, height);
        return text;
    }

    /// <summary>Position from the top left corner of the parent.</summary>
    public static void Place(RectTransform rect, Transform parent, float x, float y, float width, float height)
    {
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
        rect.anchoredPosition = new Vector2(x, -y);
        rect.sizeDelta = new Vector2(width, height);
    }
}
