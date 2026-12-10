using Sons.Crafting.Structures;
using Sons.Gameplay;
using Sons.Gui;
using Sons.Gui.Input;
using SonsSdk;
using TheForest.Utils;
using UnityEngine;

namespace Joyride;

// What you see and hear: the one prompt, the engine, bumps and splashes. All sounds are the game's own
// (the golf cart's engine and impacts, the raft's paddle), looked up once.
public static class Fx
{
    static Texture _hand;
    static bool _handSearched;
    static string _engine, _rpm, _impact, _splash, _outboard;
    static Texture _grab;
    static bool _soundsSearched;
    static readonly Dictionary<Vehicle, FMOD.Studio.EventInstance> _engines = new();
    static float _nextSmash;
    static bool _engineLogged;

    public static void Clear()
    {
        foreach (var e in _engines.Values) Stop(e);
        _engines.Clear();
        _soundsSearched = false;
        _engine = _rpm = _impact = _splash = _outboard = null;
    }

    // Root of a pooled forest tree, from one of its trunk colliders.
    public static Transform TreeOf(Collider c)
    {
        if (!c || !c.name.StartsWith("_Tree")) return null;
        var t = c.transform;
        while (t && !(t.name.StartsWith("Tree") && t.name.Contains("(Clone)"))) t = t.parent;
        return t;
    }

    // The game's own icons: a bottle for fuel, an open hand to push, a grabbing hand for a seat or a hitch.
    public const int Grab = -1, MotorIcon = -2;

    static Texture Icon(int item)
    {
        if (item > 0) return Sons.Items.Core.ItemDatabaseManager.ItemById(item)?._uiData?._icon;
        if (item == MotorIcon && Legend.Icon("motor") is { } motor) return motor;
        if (!_handSearched)
        {
            _handSearched = true;
            foreach (var t in Resources.FindObjectsOfTypeAll<Texture2D>())
            {
                if (t.name == "PushHandIcon") _hand = t;
                else if (t.name == "GrabIcon") _grab = t;
                if (_hand && _grab) break;
            }
        }
        return item == Grab && _grab ? _grab : _hand;
    }

    // The game's own key prompt, with a word. text null hides it.
    public static void Prompt(ref Transform ui, Vector3 at, int item, string text)
    {
        var show = text != null;
        if (!ui)
        {
            if (!show) return;
            ui = SonsUiTools.CreateLinkUi(null, "screen.interact", 4.5f, true);
        }
        if (show)
        {
            var l = ui.GetComponent<LinkUiElement>();
            var icon = Icon(item);
            if (l._texture != icon || l._text != text)
            {
                ui.gameObject.SetActive(false);
                l.SetApplyTexture(true);
                l.SetTexture(icon);
                l._applyText = true;
                l.SetText(text);
            }
            ui.position = at;
        }
        if (ui.gameObject.activeSelf != show) ui.gameObject.SetActive(show);
    }

    // ---------------------------------------------------------------- sound

    static bool Studio(out FMOD_StudioSystem fm) => FMOD_StudioSystem.TryGetInstance(out fm, false) && fm;

    static void Sounds()
    {
        // (A dedicated server hears nothing.)
        if (_soundsSearched || Core.Ds) return;
        _soundsSearched = true;
        try
        {
            var def = Resources.FindObjectsOfTypeAll<GolfCartControllerDefinition>().FirstOrDefault();
            if (def)
            {
                _engine = def.AudioEngineEvent;
                _impact = def.ImpactGeneralEvent;
            }
            var oar = Resources.FindObjectsOfTypeAll<RaftDriverController>().FirstOrDefault(r => r && !string.IsNullOrEmpty(r._oarWaterSplashSfx));
            if (oar) _splash = oar._oarWaterSplashSfx;
            // The outboard has its own running sound in the game: boats and yachts use it.
            var motor = Resources.FindObjectsOfTypeAll<BoatEngine>().FirstOrDefault(m => m && !string.IsNullOrEmpty(m._idleEngineEvent));
            if (motor) _outboard = motor._idleEngineEvent;
        }
        catch (Exception e) { Core.Err(e); }
        Core.Log($"sounds engine={_engine} rpm={_rpm} impact={_impact} splash={_splash} outboard={_outboard}");
    }

    static void Shot(string path, Vector3 at, float volume = 1, float pitch = 1)
    {
        if (Core.Ds || string.IsNullOrEmpty(path) || !Studio(out var fm)) return;
        try
        {
            var e = fm.PlayOneShot(path, at, null);
            if (!e.isValid()) return;
            e.setVolume(volume);
            e.setPitch(pitch);
        }
        catch (Exception x) { Core.Err(x); }
    }

    static void Stop(FMOD.Studio.EventInstance e)
    {
        try
        {
            if (!e.isValid()) return;
            e.stop(FMOD.Studio.STOP_MODE.ALLOWFADEOUT);
            e.release();
        }
        catch (Exception x) { Core.Err(x); }
    }

    public static void Bump(Vehicle v)
    {
        Sounds();
        Shot(_impact, v.Pos + Vector3.up, 1, v.S.Tracks || v.S.Kind == Kind.Yacht ? 0.6f : 1);
        // Whoever is aboard feels it.
        if (Rider.V == v && LocalPlayer.Transform) LocalPlayer.CameraShakeRadius(LocalPlayer.Transform.position, 5, 0.35f);
    }
    public static void Shove(Vehicle v) { Sounds(); Shot(v.S.Water && v.Afloat ? _splash : _impact, v.Pos + Vector3.up * 0.5f, 0.5f, 1.3f); }
    public static void Door(Vehicle v) { Sounds(); Shot(v.S.Water ? _splash : _impact, v.Pos + Vector3.up, 0.35f, 1.6f); }
    public static void Click(Vehicle v) { Sounds(); Shot(_impact, v.Pos + Vector3.up * 2, 0.3f, 2); }
    // A motor lifted or set down: a dull knock of metal.
    public static void Lift(Vector3 at) { Sounds(); Shot(_impact, at, 0.45f, 0.8f); }
    // The arm comes up hard against something: a heavy metal knock where it touched.
    public static void Clunk(Vehicle v, Vector3 at) { Sounds(); Shot(_impact, at, 0.8f, 0.55f); }
    public static void Pour(Vehicle v) { Sounds(); Shot(_splash, v.Pos + Vector3.up, 0.7f, 1.5f); }
    public static void Paddle(Vehicle v) { Sounds(); Shot(_splash, v.Pos, 0.6f, UnityEngine.Random.Range(0.9f, 1.1f)); }

    // For the status command and the tests: every running engine, its state and how audible the sound engine rates it.
    public static string Report()
    {
        var lines = new List<string>();
        foreach (var (v, e) in _engines)
        {
            try
            {
                e.getPlaybackState(out var state);
                e.getVolume(out var volume);
                e.getPitch(out var pitch);
                var heard = -1f;
                if (e.getChannelGroup(out var group) == FMOD.RESULT.OK) group.getAudibility(out heard);
                lines.Add($"{v.S.Label}: {state} volume={volume:0.00} pitch={pitch:0.00} audibility={heard:0.000}");
            }
            catch (Exception x) { lines.Add($"{v.S.Label}: {x.Message}"); }
        }
        return lines.Count == 0 ? "no engine running" : string.Join("; ", lines);
    }

    // Every vehicle with someone at the wheel and fuel in the tank hums; paddled ones splash as they go.
    public static void Engines()
    {
        foreach (var v in Garage.Adopted)
        {
            var on = v.Rig && v.S.Engine && v.S.Speed > 0 && v.Seats[0] != 0 && v.Fuel > 0 && v.Rig.gameObject.activeSelf;
            var has = _engines.TryGetValue(v, out var e);
            if (!on)
            {
                if (has) { Stop(e); _engines.Remove(v); }
                if (v.Rig && !v.S.Engine && v.S.Water && v.Afloat && Mathf.Abs(v.Speed) > 0.8f && Time.time >= v.NextSplash)
                {
                    v.NextSplash = Time.time + 1.1f;
                    Paddle(v);
                }
                continue;
            }
            try
            {
                if (!has)
                {
                    Sounds();
                    // A combustion engine for everything (the game's outboard loop); its golf cart's electric hum only if that is missing.
                    var path = !string.IsNullOrEmpty(_outboard) ? _outboard : _engine;
                    if (string.IsNullOrEmpty(path) || !Studio(out var fm)) continue;
                    e = fm.GetEvent(path);
                    if (!e.isValid()) continue;
                    e.start();
                    _engines[v] = e;
                    if (!_engineLogged) { _engineLogged = true; e.getPlaybackState(out var state); Core.Log($"engine sound started ({state})"); }
                }
                var k = Mathf.Clamp01(Mathf.Abs(v.Speed) / Mathf.Max(1, v.S.Speed));
                // Heard from where the engine is for whoever drives: just behind the driver's seat.
                e.set3DAttributes(FMODUnity.RuntimeUtils.To3DAttributes(v.SeatPos(0) + Vector3.up * 0.6f - v.Forward * 1.2f));
                // Working the arm loads the engine; the last drops of fuel make it stumble.
                var load = v.Arm != null && Time.time - v.Arm.WorkedAt < 0.3f ? 0.45f : 0;
                var rev = Mathf.Max(k, load);
                var cough = v.Fuel < 0.04f ? Mathf.PerlinNoise(Time.time * 9, v.Id) * 0.3f - 0.15f : 0;
                if (string.IsNullOrEmpty(_outboard))
                {
                    e.setParameterByName("GolfCart_Velocity", k, false);
                    e.setParameterByName("Motor_Load", rev, false);
                }
                // A big diesel turns over lower than an outboard; all of them rise with the revs.
                e.setPitch((v.S.Tracks ? 0.62f : v.S.Kind == Kind.Yacht ? 0.78f : 1) * (0.85f + 0.45f * rev) + cough);
                // (Levels set by recording the game's output: the engine sits clearly over the forest and the surf, well short of clipping.)
                // (Measured by switching it on and off against the game's own background: it came out no louder than the forest.
                // Raised by 4 dB so the engine is plainly the loudest thing while you drive.)
                e.setVolume((v.S.Tracks ? 4.1f : 5.2f) * (0.7f + 0.3f * rev));
            }
            catch (Exception x) { Core.Err(x); }
        }
    }

    // The bucket lands on something built: furniture and small structures break (host), with a thud for everyone near.
    public static void Smash(Collider c, Vector3 at, Vector3 dir)
    {
        if (Time.time < _nextSmash) return;
        var d = c.GetComponentInParent<ScrewStructureDestruction>();
        if (!d) return;
        _nextSmash = Time.time + 0.5f;
        Sounds();
        Shot(_impact, at, 1, 0.7f);
        if (!Core.Host) { Net.Smash(at); return; }
        Break(at);
    }

    public static void Break(Vector3 at)
    {
        var done = new HashSet<IntPtr>();
        foreach (var c in Physics.OverlapSphere(at, 1.4f, Core.Solid, QueryTriggerInteraction.Ignore))
        {
            var d = c ? c.GetComponentInParent<ScrewStructureDestruction>() : null;
            if (!d || !done.Add(d.Pointer)) continue;
            // A bucket is not an axe: each bite counts as several blows.
            try { for (var i = 0; i < 4 && d && d._currentHp > 0; i++) d.ProcessImpact(60, ImpactType.Melee, at, 1.4f); }
            catch (Exception e) { Core.Err(e); }
        }
    }
}
