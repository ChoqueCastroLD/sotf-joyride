using TheForest.Utils;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Joyride;

// The fuel gauge: a slim bar at the bottom of the screen, only while you are in (or filling) something with a tank.
// It slides in and out, drains smoothly, turns amber when low and pulses red when nearly dry.
public static class Hud
{
    static GameObject _root;
    static CanvasGroup _group;
    static RectTransform _fill, _panel;
    static Image _fillImage;
    static RawImage _icon;
    static float _shown, _alpha, _level = -1;
    static Vehicle _for;
    const float Width = 210, Height = 9;

    public static void Clear()
    {
        if (_root) Object.Destroy(_root);
        _root = null;
        _for = null;
        _alpha = 0;
    }

    // Asked for every frame it should be up; a frame without a call lets it fade.
    public static void Show(Vehicle v)
    {
        if (v == null || !v.S.Engine) return;
        _for = v;
        _shown = Time.time;
    }

    static Image Box(string name, Transform parent, Color c)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var img = go.AddComponent<Image>();
        img.color = c;
        img.raycastTarget = false;
        return img;
    }

    static void Build()
    {
        _root = new GameObject("JoyrideHud");
        Object.DontDestroyOnLoad(_root);
        var canvas = _root.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 40;
        var scaler = _root.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 1;
        _group = _root.AddComponent<CanvasGroup>();
        _group.alpha = 0;
        _group.interactable = false;
        _group.blocksRaycasts = false;
        var panel = new GameObject("Fuel");
        panel.transform.SetParent(_root.transform, false);
        _panel = panel.AddComponent<RectTransform>();
        _panel.anchorMin = _panel.anchorMax = new Vector2(0.5f, 0);
        _panel.pivot = new Vector2(0.5f, 0);
        _panel.sizeDelta = new Vector2(Width + 40, 30);
        // A soft dark plate, the track of the bar, then the bar itself.
        var plate = Box("Plate", _panel, new Color(0, 0, 0, 0.35f)).rectTransform;
        plate.anchorMin = Vector2.zero;
        plate.anchorMax = Vector2.one;
        plate.offsetMin = plate.offsetMax = Vector2.zero;
        var track = Box("Track", _panel, new Color(1, 1, 1, 0.16f)).rectTransform;
        track.anchorMin = track.anchorMax = new Vector2(0, 0.5f);
        track.pivot = new Vector2(0, 0.5f);
        track.anchoredPosition = new Vector2(34, 0);
        track.sizeDelta = new Vector2(Width, Height);
        _fillImage = Box("Fill", track, Color.white);
        _fill = _fillImage.rectTransform;
        _fill.anchorMin = new Vector2(0, 0);
        _fill.anchorMax = new Vector2(0, 1);
        _fill.pivot = new Vector2(0, 0.5f);
        _fill.offsetMin = _fill.offsetMax = Vector2.zero;
        // Quarter marks: one bottle is a quarter of a tank.
        for (var i = 1; i < 4; i++)
        {
            var tick = Box("Tick", track, new Color(0, 0, 0, 0.55f)).rectTransform;
            tick.anchorMin = new Vector2(i / 4f, 0);
            tick.anchorMax = new Vector2(i / 4f, 1);
            tick.sizeDelta = new Vector2(2, 0);
        }
        // What goes in the tank, as the game draws it.
        var ig = new GameObject("Icon");
        ig.transform.SetParent(_panel, false);
        _icon = ig.AddComponent<RawImage>();
        _icon.raycastTarget = false;
        _icon.texture = Sons.Items.Core.ItemDatabaseManager.ItemById(Garage.FuelItem)?._uiData?._icon;
        var ir = _icon.rectTransform;
        ir.anchorMin = ir.anchorMax = new Vector2(0, 0.5f);
        ir.pivot = new Vector2(0, 0.5f);
        ir.anchoredPosition = new Vector2(5, 0);
        ir.sizeDelta = new Vector2(24, 24);
        if (!_icon.texture) _icon.enabled = false;
    }

    public static void Tick()
    {
        var want = _for != null && Time.time - _shown < 0.25f && LocalPlayer.IsInWorld;
        if (!want && _alpha <= 0) { if (_root && _root.activeSelf) _root.SetActive(false); return; }
        if (!_root) Build();
        if (!_root.activeSelf) _root.SetActive(true);
        var dt = Time.unscaledDeltaTime;
        _alpha = Mathf.MoveTowards(_alpha, want ? 1 : 0, dt * 4);
        _group.alpha = _alpha;
        // Slides up from under the edge of the screen.
        _panel.anchoredPosition = new Vector2(0, Mathf.Lerp(-34, 46, Mathf.SmoothStep(0, 1, _alpha)));
        if (_for == null) return;
        var fuel = Mathf.Clamp01(_for.Fuel);
        _level = _level < 0 ? fuel : Mathf.MoveTowards(_level, fuel, dt * Mathf.Max(0.25f, Mathf.Abs(fuel - _level) * 3));
        _fill.sizeDelta = new Vector2(Width * _level, 0);
        var c = _level < 0.12f ? Color.Lerp(new Color(0.95f, 0.16f, 0.1f), new Color(0.45f, 0.05f, 0.03f), Mathf.PingPong(Time.unscaledTime * 2.2f, 1))
            : _level < 0.3f ? new Color(0.98f, 0.66f, 0.15f)
            : new Color(0.93f, 0.93f, 0.9f);
        _fillImage.color = c;
        if (!want && _alpha <= 0) { _for = null; _level = -1; }
    }
}
