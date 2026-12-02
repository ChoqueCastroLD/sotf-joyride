using UnityEngine;
using Object = UnityEngine.Object;

namespace Joyride;

// A small screen on the machine itself (the excavator's cab monitor, a gauge on the boat's tiller): what it is set to,
// how much fuel is left, and on the excavator where its arm is. Drawn pixel by pixel like an old LCD, only when what it
// shows changes, and switched off when nobody is at the controls.
public sealed class Panel
{
    readonly Vehicle _v;
    readonly int _w, _h;
    readonly Texture2D _tex;
    readonly Color32[] _px;
    readonly Renderer _renderer;
    readonly Material _mat;
    string _drawn;
    float _bootAt = -10, _nextDraw;
    bool _on;

    public static float Nits = 900;
    static Shader _shader;

    static readonly Color32 Off = new(6, 9, 7, 255), Back = new(12, 26, 18, 255), Dim = new(40, 90, 60, 255),
        Lit = new(150, 245, 180, 255), Amber = new(255, 176, 40, 255), Red = new(255, 60, 40, 255);

    public Panel(Vehicle v, Transform parent, Vector3 pos, Quaternion rot, Vector2 size, int w, int h)
    {
        _v = v;
        _w = w;
        _h = h;
        _px = new Color32[w * h];
        _tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { name = "JoyridePanel", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
        var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
        go.name = "JoyridePanel";
        Object.Destroy(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localRotation = rot;
        go.transform.localScale = new Vector3(size.x, size.y, 1);
        _renderer = go.GetComponent<MeshRenderer>();
        _renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        _mat = Screen();
        if (_mat) _renderer.sharedMaterial = _mat;
        Fill(0, 0, w, h, Off);
        Push();
    }

    public Transform Transform => _renderer ? _renderer.transform : null;

    // A self-lit surface: the picture is its glow, so it reads in the dark cab and in daylight alike.
    Material Screen()
    {
        _shader ??= Shader.Find("HDRP/Unlit");
        if (!_shader) { Core.Log("no unlit shader for the panels"); return null; }
        var m = new Material(_shader) { name = "JoyridePanel" };
        m.SetTexture("_UnlitColorMap", _tex);
        m.SetColor("_UnlitColor", Color.white);
        m.SetTexture("_EmissiveColorMap", _tex);
        m.EnableKeyword("_EMISSIVE_COLOR_MAP");
        m.SetColor("_EmissiveColor", Color.white * Nits);
        m.SetFloat("_EmissiveExposureWeight", 1);
        return m;
    }

    public void Destroy()
    {
        if (_renderer) Object.Destroy(_renderer.gameObject);
        if (_tex) Object.Destroy(_tex);
        if (_mat) Object.Destroy(_mat);
    }

    // ---------------------------------------------------------------- drawing

    void Fill(int x, int y, int w, int h, Color32 c)
    {
        for (var j = Mathf.Max(0, y); j < Mathf.Min(_h, y + h); j++)
            for (var i = Mathf.Max(0, x); i < Mathf.Min(_w, x + w); i++)
                _px[j * _w + i] = c;
    }

    void Dot(int x, int y, Color32 c)
    {
        if (x >= 0 && y >= 0 && x < _w && y < _h) _px[y * _w + x] = c;
    }

    void Line(Vector2 a, Vector2 b, Color32 c, int thick = 1)
    {
        var n = Mathf.CeilToInt(Vector2.Distance(a, b)) + 1;
        for (var i = 0; i <= n; i++)
        {
            var p = Vector2.Lerp(a, b, i / (float)n);
            Fill(Mathf.RoundToInt(p.x) - thick / 2, Mathf.RoundToInt(p.y) - thick / 2, thick, thick, c);
        }
    }

    // One of the mod's icons, its white turned to the screen's colour.
    void Icon(string name, int x, int y, int size, Color32 c)
    {
        var t = Legend.Icon(name);
        if (!t) return;
        for (var j = 0; j < size; j++)
            for (var i = 0; i < size; i++)
            {
                var a = t.GetPixelBilinear((i + 0.5f) / size, (j + 0.5f) / size).a;
                if (a > 0.45f) Dot(x + i, y + j, c);
            }
    }

    // Digits 3x5, drawn s pixels per dot.
    static readonly string[] Digits =
    {
        "111101101101111", "010110010010111", "111001111100111", "111001111001111", "101101111001001",
        "111100111001111", "111100111101111", "111001001001001", "111101111101111", "111101111001111",
    };

    void Number(int n, int x, int y, int s, Color32 c)
    {
        var text = Mathf.Clamp(n, 0, 999).ToString();
        foreach (var ch in text)
        {
            var g = Digits[ch - '0'];
            for (var r = 0; r < 5; r++)
                for (var k = 0; k < 3; k++)
                    if (g[r * 3 + k] == '1') Fill(x + k * s, y + (4 - r) * s, s, s, c);
            x += 4 * s;
        }
        // The percent sign.
        Fill(x, y + 4 * s, s, s, c);
        Fill(x + 2 * s, y, s, s, c);
        Line(new Vector2(x, y), new Vector2(x + 2 * s, y + 4 * s), c, s);
    }

    void Push()
    {
        _tex.SetPixels32(_px);
        _tex.Apply(false);
    }

    // ---------------------------------------------------------------- what it shows

    public void Tick(bool driver, bool armMode)
    {
        if (!_renderer) return;
        if (driver != _on)
        {
            _on = driver;
            if (driver) _bootAt = Time.time;
            _drawn = null;
        }
        if (Time.time < _nextDraw) return;
        _nextDraw = Time.time + 0.1f;
        var fuel = Mathf.Clamp01(_v.Fuel);
        var boot = Time.time - _bootAt;
        var blink = fuel < 0.12f && Mathf.Repeat(Time.time, 1) < 0.5f;
        var a = _v.Aux;
        var state = !_on ? "off" : boot < 0.6f ? "boot" + (int)(boot * 10) : $"{armMode}{Mathf.RoundToInt(fuel * 100)}{blink}{(armMode ? $"{a[0]:0}{a[1]:0}{a[2]:0}" : "")}";
        if (state == _drawn) return;
        _drawn = state;
        if (!_on) Fill(0, 0, _w, _h, Off);
        else if (boot < 0.6f)
        {
            // Coming on: a line sweeps down the screen.
            Fill(0, 0, _w, _h, Back);
            Fill(0, Mathf.RoundToInt(_h * (1 - boot / 0.6f)), _w, 2, Lit);
        }
        else Draw(fuel, blink, armMode);
        Push();
    }

    void Draw(float fuel, bool blink, bool armMode)
    {
        Fill(0, 0, _w, _h, Back);
        var c = fuel < 0.12f ? Red : fuel < 0.3f ? Amber : Lit;
        var excavator = _v.Arm != null;
        // Left: what the levers do now.
        var iconSize = _h - 20;
        Icon(excavator ? armMode ? "arm" : "drive" : "motor", 6, 10, iconSize, Lit);
        var x0 = iconSize + 14;
        // Right: the tank, ten cells and the number.
        var cells = 10;
        var cw = (_w - x0 - 8) / cells;
        var full = Mathf.CeilToInt(fuel * cells - 0.01f);
        for (var i = 0; i < cells; i++) Fill(x0 + i * cw, 8, cw - 2, 10, i < full ? (blink ? Back : c) : Dim);
        Number(Mathf.RoundToInt(fuel * 100), x0, 24, 3, blink ? Dim : c);
        if (excavator && armMode)
        {
            // The arm, side on, as it stands: boom from the house, arm down to the bucket.
            var a = _v.Aux;
            var root = new Vector2(x0 + 40, 44);
            var boom = root + (Vector2)(Quaternion.Euler(0, 0, 40 - a[1]) * Vector2.right * 24);
            var tip = boom + (Vector2)(Quaternion.Euler(0, 0, -50 - a[1] - a[2]) * Vector2.right * 20);
            Line(root, boom, Lit, 2);
            Line(boom, tip, Lit, 2);
            Fill(Mathf.RoundToInt(tip.x) - 2, Mathf.RoundToInt(tip.y) - 2, 5, 5, Lit);
            // And which way the cab faces, as a needle on a dial.
            var dial = new Vector2(_w - 16, 48);
            for (var k = 0; k < 24; k++) Dot(Mathf.RoundToInt(dial.x + Mathf.Cos(k * Mathf.PI / 12) * 10), Mathf.RoundToInt(dial.y + Mathf.Sin(k * Mathf.PI / 12) * 10), Dim);
            Line(dial, dial + (Vector2)(Quaternion.Euler(0, 0, 90 - a[0]) * Vector2.right * 9), Lit);
        }
    }
}
