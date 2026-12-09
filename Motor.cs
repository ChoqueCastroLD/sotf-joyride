using Sons.Ai.Vail;
using Sons.Gameplay;
using TheForest.Utils;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Joyride;

// Outboard motors: the ones lying about the island and the one a heavy cannibal swings (once he is dead) can be picked
// up and carried in both hands, put down again, and fitted to the back of a boat, which only then runs. Not an
// inventory item: taking anything in hand drops it. The host keeps where every motor is, and saves it.
public static class Motors
{
    // A motor that has left the spot the game put it on: in someone's hands, on the ground, or on a boat.
    public sealed class State
    {
        public int Id;
        public ulong Holder;
        public int Boat;
        public Vector3 Pos;
        public Quaternion Rot = Quaternion.identity;
        // Where it came from (the game's prop there is hidden, for everyone).
        public Vector3 From;
        public Transform Model;
        // Host: slow ticks in a row its carrier was not among the players.
        public int Missed;
    }

    // The game's own loose motors, as found when the island loads.
    sealed class Spot
    {
        public Transform T;
        public Vector3 Home;
        public bool Gone;
    }

    static readonly List<Spot> Spots = new();
    public static readonly Dictionary<int, State> Moved = new();
    static readonly List<BoatEngine> _cannibal = new();
    static readonly HashSet<IntPtr> _cannibalSeen = new();
    static bool _cannibalScanned;
    static Transform _ui;

    public const int WorldTag = 0x10000000, CannibalTag = 0x20000000, SpareTag = 0x30000000;

    // Where a carried motor sits in front of the camera, and in front of another player's chest.
    public static Vector3 HoldAt = new(0.48f, -1.02f, 1.05f), HoldRot = new(-8, 100, -20), OtherAt = new(0, 1.05f, 0.5f);

    public static int Mine
    {
        get
        {
            foreach (var m in Moved.Values) if (m.Holder != 0 && m.Holder == Net.Me) return m.Id;
            return 0;
        }
    }

    public static bool Carrying => Mine != 0;

    public static void Clear()
    {
        foreach (var m in Moved.Values) if (m.Model) Object.Destroy(m.Model.gameObject);
        Moved.Clear();
        Spots.Clear();
        _cannibal.Clear();
        _cannibalSeen.Clear();
        _cannibalScanned = false;
        if (_ui) Object.Destroy(_ui.gameObject);
        _ui = null;
    }

    static int Key(int tag, Vector3 p) => tag | ((Mathf.RoundToInt(p.x) * 73856093) ^ (Mathf.RoundToInt(p.y) * 19349663) ^ (Mathf.RoundToInt(p.z) * 83492791)) & 0x0FFFFFFF;

    // ---------------------------------------------------------------- finding them

    // A root object of the story spots named BoatEngine: one of the motors lying about.
    public static void Found(Transform t)
    {
        foreach (var s in Spots) if (s.T == t) return;
        var spot = new Spot { T = t, Home = t.position };
        Spots.Add(spot);
        foreach (var m in Moved.Values) if ((m.From - spot.Home).sqrMagnitude < 4) Hide(spot);
    }

    static void Hide(Spot s)
    {
        s.Gone = true;
        if (!s.T) return;
        Garage.Release(s.T.gameObject);
        s.T.gameObject.SetActive(false);
    }

    // The heavy cannibal's motor, once he lies dead (or it fell from his hands).
    static IEnumerable<BoatEngine> Loose()
    {
        // One scan per world (FindObjectsOfTypeAll costs ~150 ms); after that the OnEnable hook adds new ones.
        if (!_cannibalScanned)
        {
            _cannibalScanned = true;
            try { foreach (var e in Resources.FindObjectsOfTypeAll<BoatEngine>()) Seen(e); }
            catch (Exception x) { Core.Err(x); }
        }
        for (var i = _cannibal.Count - 1; i >= 0; i--)
            if (!_cannibal[i]) { _cannibalSeen.Remove(_cannibal[i].Pointer); _cannibal.RemoveAt(i); }
        foreach (var e in _cannibal)
        {
            if (!e.gameObject.activeInHierarchy) continue;
            // (The motors lying about are their own spots, not this.)
            if (Spots.Any(s => s.T && e.transform.IsChildOf(s.T))) continue;
            VailActor actor = null;
            try { actor = e._actor; } catch { }
            if (actor && !actor.IsDead()) continue;
            yield return e;
        }
    }

    // A motor in the world (the heavy cannibal's comes and goes with him).
    public static void Seen(BoatEngine e)
    {
        if (!e || !e.gameObject.scene.IsValid() || !_cannibalSeen.Add(e.Pointer)) return;
        _cannibal.Add(e);
    }

    // Every motor near a point that is free to pick up: where it is, and how to name it.
    public static void Near(Vector3 eye, Action<Vector3, int, Vector3> each)
    {
        foreach (var s in Spots)
        {
            if (s.Gone || !s.T || !s.T.gameObject.activeInHierarchy) continue;
            var p = s.T.position;
            if ((p - eye).sqrMagnitude < 16) each(p + Vector3.up * 0.2f, Key(WorldTag, s.Home), s.Home);
        }
        foreach (var e in Loose())
        {
            var p = e.transform.position;
            if ((p - eye).sqrMagnitude < 16) each(p + Vector3.up * 0.2f, Key(CannibalTag, p), p);
        }
        foreach (var m in Moved.Values)
        {
            if (m.Holder != 0 || m.Boat != 0 || !m.Model) continue;
            if ((m.Pos - eye).sqrMagnitude < 16) each(m.Pos + Vector3.up * 0.25f, m.Id, m.From);
        }
    }

    // ---------------------------------------------------------------- what players do (asked of the host)

    public enum Op : byte { Take, Drop, Fit, Unfit }

    public static void Ask(Op op, int id, Vector3 from, Vector3 pos, Quaternion rot, int boat)
    {
        if (Core.Host) Do(op, id, from, pos, rot, boat, Net.Me);
        else Net.MotorAsk(op, id, from, pos, rot, boat);
    }

    // Host: one player does one thing with one motor. Everyone hears what came of it.
    public static void Do(Op op, int id, Vector3 from, Vector3 pos, Quaternion rot, int boat, ulong who)
    {
        if (who == 0) return;
        foreach (var o in Moved.Values) if (o.Holder == who && op is Op.Take or Op.Unfit) return;
        State m;
        switch (op)
        {
            case Op.Take:
                if (Moved.TryGetValue(id, out m))
                {
                    if (m.Holder != 0 || m.Boat != 0) return;
                }
                else m = new State { Id = id, From = from, Pos = from };
                m.Holder = who;
                break;
            case Op.Drop:
                if (!Moved.TryGetValue(id, out m) || m.Holder != who) return;
                m.Holder = 0;
                m.Pos = pos;
                m.Rot = rot;
                break;
            case Op.Fit:
            {
                if (!Moved.TryGetValue(id, out m) || m.Holder != who) return;
                var v = Garage.Find(boat);
                if (v == null || v.S.Kind != Kind.OldBoat || v.Motor != 0) return;
                m.Holder = 0;
                m.Boat = boat;
                break;
            }
            case Op.Unfit:
            {
                var v = Garage.Find(boat);
                if (v == null || v.Motor == 0 || v.Seats[0] != 0 || !Moved.TryGetValue(v.Motor, out m)) return;
                m.Boat = 0;
                m.Holder = who;
                m.Pos = v.Pos;
                break;
            }
            default: return;
        }
        Set(m);
        Net.Motor(m);
    }

    // Everyone: how one motor stands now.
    public static void Set(State m, bool quiet = false)
    {
        if (Moved.TryGetValue(m.Id, out var had) && had != m)
        {
            had.Holder = m.Holder;
            had.Boat = m.Boat;
            had.Pos = m.Pos;
            had.Rot = m.Rot;
            had.From = m.From;
            m = had;
        }
        Moved[m.Id] = m;
        // The game's prop it came from is gone from where it lay.
        foreach (var s in Spots) if (!s.Gone && (s.Home - m.From).sqrMagnitude < 4) Hide(s);
        if ((m.Id & 0x70000000) == CannibalTag)
            foreach (var e in Loose().ToList()) if ((e.transform.position - m.From).sqrMagnitude < 16) e.gameObject.SetActive(false);
        // On a boat: the boat's own outboard shows it.
        foreach (var v in Garage.All)
        {
            var has = v.Motor == m.Id;
            if (has == (m.Boat == v.Id)) continue;
            v.Motor = has ? 0 : m.Id;
            v.Helm?.Outboard(v.Motor != 0);
            if (v.Motor != 0 && !quiet) Fx.Clunk(v, v.Pos);
        }
        Show(m, quiet);
    }

    // The loose motor model: in someone's arms or on the ground (none while it is on a boat).
    static void Show(State m, bool quiet = false)
    {
        var want = m.Boat == 0;
        if (!want)
        {
            if (m.Model) Object.Destroy(m.Model.gameObject);
            m.Model = null;
            return;
        }
        if (!m.Model)
        {
            m.Model = Helm.EngineModel(null, out _);
            if (!m.Model) return;
            m.Model.name = "JoyrideMotor";
        }
        if (m.Holder != 0)
        {
            foreach (var c in m.Model.GetComponentsInChildren<Collider>()) Object.Destroy(c);
            var mine = m.Holder == Net.Me;
            var holder = mine ? LocalPlayer.MainCamTr : Core.PlayerById(m.Holder);
            if (!holder) { m.Model.gameObject.SetActive(false); return; }
            m.Model.gameObject.SetActive(true);
            m.Model.SetParent(holder, false);
            m.Model.localPosition = mine ? HoldAt : OtherAt;
            m.Model.localRotation = Quaternion.Euler(HoldRot);
            if (!quiet) Fx.Lift(holder.position);
        }
        else
        {
            m.Model.SetParent(null, false);
            m.Model.SetPositionAndRotation(m.Pos, m.Rot);
            m.Model.gameObject.SetActive(true);
            if (!m.Model.GetComponentInChildren<Collider>())
            {
                // Solid where it lies (players walk round it).
                var body = m.Model.GetChild(0);
                var mf = body ? body.GetComponent<MeshFilter>() : null;
                if (mf && mf.sharedMesh)
                {
                    var box = body.gameObject.AddComponent<BoxCollider>();
                    box.center = mf.sharedMesh.bounds.center;
                    box.size = mf.sharedMesh.bounds.size;
                }
            }
            if (!quiet) Fx.Lift(m.Pos);
        }
    }

    // ---------------------------------------------------------------- every frame

    static int _held;
    static float _heldAt, _askedDrop = -10;

    public static void Tick()
    {
        var id = Mine;
        if (id != _held) { _held = id; _heldAt = Time.time; _askedDrop = -10; }
        if (id == 0) return;
        // (Asked to put it down already: the host's answer is on its way.)
        if (Time.time - _askedDrop < 1) return;
        var m = Moved[id];
        if (!m.Model || !m.Model.parent) Show(m, true);
        // Both hands are full: whatever is taken in hand, the motor goes down first. So it does on a seat, or dying.
        var inv = LocalPlayer.Inventory;
        var busy = false;
        // (What was in hand when it was picked up takes a moment to be put away.)
        try { busy = Time.time - _heldAt > 1 && inv && (inv.RightHandItem != null || !inv.IsLeftHandEmpty()); }
        catch { }
        var dead = LocalPlayer.Vitals && LocalPlayer.Vitals.GetHealth() <= 0;
        if (busy || dead || Rider.Seated || LocalPlayer.IsInWorld && Sons.Input.InputSystem.InputMapping.@default.Drop.WasPressedThisFrame()) PutDown(m);
    }

    // Down on the ground in front of the player, on its side as the game's own motors lie.
    static void PutDown(State m)
    {
        var me = LocalPlayer.Transform;
        var fwd = Core.Flat(LocalPlayer.MainCamTr ? LocalPlayer.MainCamTr.forward : me.forward).normalized;
        if (fwd.sqrMagnitude < 0.1f) fwd = me.forward;
        var at = me.position + fwd * 1.25f;
        // Not into a hull: beside whatever it would land in.
        foreach (var v in Garage.All)
        {
            if ((v.Pos - at).sqrMagnitude > (v.HalfL + 2) * (v.HalfL + 2)) continue;
            var local = Quaternion.Inverse(v.Rot) * (at - v.Pos);
            if (Mathf.Abs(local.x) > v.HalfW + 0.3f || Mathf.Abs(local.z) > v.HalfL + 0.3f) continue;
            local.x = (local.x < 0 ? -1 : 1) * (v.HalfW + 0.6f);
            at = v.Pos + v.Rot * local;
            break;
        }
        if (Physics.Raycast(at + Vector3.up * 1.5f, Vector3.down, out var hit, 4, Core.Solid, QueryTriggerInteraction.Ignore)) at = hit.point;
        else at.y = Mathf.Max(Core.TerrainY(at), me.position.y - 1);
        var rot = Quaternion.LookRotation(Vector3.Cross(fwd, Vector3.up), Vector3.up) * Quaternion.Euler(0, 0, 90);
        // (Its own lowest point on the ground.)
        at.y += Lowest(rot);
        _askedDrop = Time.time;
        Ask(Op.Drop, m.Id, m.From, at, rot, 0);
    }

    static float _lowest = -1;

    // How far the motor's pivot sits above its lowest point when it lies on its side.
    static float Lowest(Quaternion rot)
    {
        if (_lowest >= 0) return _lowest;
        var model = Helm.EngineModel(null, out _);
        if (!model) return 0.15f;
        model.SetPositionAndRotation(Vector3.zero, rot);
        var b = new Bounds(Vector3.zero, Vector3.zero);
        var first = true;
        foreach (var r in model.GetComponentsInChildren<Renderer>())
        {
            if (first) { b = r.bounds; first = false; }
            else b.Encapsulate(r.bounds);
        }
        Object.DestroyImmediate(model.gameObject);
        var y = -b.min.y + 0.01f;
        return _lowest = y > 0 && y < 1 ? y : 0.15f;
    }

    // The player's prompt for a motor: fitting the one in hand, taking one off a boat, or picking one up.
    public static void Prompts(Vector3 eye, Action<Vector3, string, Action> offer)
    {
        var carrying = Mine;
        foreach (var v in Garage.All)
        {
            if (v.S.Kind != Kind.OldBoat || (v.Pos - eye).sqrMagnitude > 64 || !v.Loaded || !v.Ready) continue;
            var transom = v.Pos + v.Rot * new Vector3(0, v.Height * 0.95f, -v.HalfL) + Vector3.up * 0.15f;
            if (carrying != 0 && v.Motor == 0)
                offer(transom, Lang.T(Lang.FitMotor), () =>
                {
                    if (!v.Adopt()) return;
                    Net.Adopt(v);
                    Ask(Op.Fit, carrying, Vector3.zero, Vector3.zero, Quaternion.identity, v.Id);
                });
            else if (carrying == 0 && v.Motor != 0 && v.Seats[0] == 0)
                offer(transom, Lang.T(Lang.TakeMotor), () => Ask(Op.Unfit, 0, Vector3.zero, Vector3.zero, Quaternion.identity, v.Id));
            else if (carrying == 0 && v.Motor == 0)
                offer(transom, Lang.T(Lang.NeedMotor), null);
        }
        if (carrying != 0) return;
        Near(eye, (at, id, from) => offer(at, Lang.T(Lang.TakeMotor), () =>
        {
            LocalPlayer.Inventory.StashHeldItems(false, true);
            Ask(Op.Take, id, from, Vector3.zero, Quaternion.identity, 0);
        }));
    }

    // ---------------------------------------------------------------- save

    public static void Save(Data d)
    {
        foreach (var m in Moved.Values)
        {
            var pos = m.Pos;
            var rot = m.Rot;
            // Carried when the game was saved: it is found at their feet (else where it was last seen, else where it came from).
            if (m.Holder != 0 && Core.PlayerById(m.Holder) is { } t) pos = AtFeet(t, out rot);
            else if (m.Holder != 0 && pos == Vector3.zero) pos = m.From;
            d.MotorIds.Add(m.Id);
            d.MotorBoats.Add(m.Boat);
            d.Motors.Add(new[] { pos.x, pos.y, pos.z, rot.x, rot.y, rot.z, rot.w, m.From.x, m.From.y, m.From.z });
        }
    }

    public static void Load(Data d)
    {
        if (d.MotorIds == null || d.MotorBoats == null || d.Motors == null) return;
        for (var i = 0; i < d.MotorIds.Count && i < d.MotorBoats.Count && i < d.Motors.Count; i++)
        {
            var f = d.Motors[i];
            if (f == null || f.Length < 10) continue;
            Set(new State
            {
                Id = d.MotorIds[i], Boat = d.MotorBoats[i], Pos = new Vector3(f[0], f[1], f[2]), Rot = new Quaternion(f[3], f[4], f[5], f[6]),
                From = new Vector3(f[7], f[8], f[9]),
            }, true);
        }
    }

    // Players come and go: a motor in the arms of someone who just turned up is put there.
    // Host: each carried motor follows its carrier's last spot, and one whose carrier left the game is put down where they last stood.
    public static void Slow()
    {
        foreach (var m in Moved.Values)
        {
            if (m.Holder == 0) continue;
            var t = Core.PlayerById(m.Holder);
            if (Core.Host && m.Holder != Net.Me)
            {
                if (t) { m.Pos = AtFeet(t, out m.Rot); m.Missed = 0; }
                // (Gone twice in a row: not just a moment's gap in the list of players.)
                else if (++m.Missed >= 2) { _left.Add(m); continue; }
            }
            if (m.Holder != Net.Me && t && (!m.Model || !m.Model.parent || !m.Model.gameObject.activeSelf)) Show(m, true);
        }
        foreach (var m in _left)
        {
            m.Holder = 0;
            m.Missed = 0;
            if (m.Pos == Vector3.zero) m.Pos = m.From;
            Set(m, true);
            Net.Motor(m);
        }
        _left.Clear();
    }

    static readonly List<State> _left = new();

    // On the ground at a player's feet, on its side as the game's own motors lie.
    static Vector3 AtFeet(Transform t, out Quaternion rot)
    {
        var at = t.position;
        var fwd = Core.Flat(t.forward).normalized;
        if (fwd.sqrMagnitude < 0.1f) fwd = Vector3.forward;
        rot = Quaternion.LookRotation(Vector3.Cross(fwd, Vector3.up), Vector3.up) * Quaternion.Euler(0, 0, 90);
        if (Physics.Raycast(at + Vector3.up * 1.5f, Vector3.down, out var hit, 4, Core.Solid, QueryTriggerInteraction.Ignore)) at = hit.point;
        else at.y = Mathf.Max(Core.TerrainY(at), at.y - 1);
        at.y += Lowest(rot);
        return at;
    }

    // A boat from before motors had to be fitted: it keeps the motor it already had.
    public static void Spare(Vehicle v)
    {
        if (v.Motor != 0) return;
        Set(new State { Id = SpareTag | (v.Id & 0x0FFFFFFF), Boat = v.Id, From = new Vector3(0, -9999, 0) }, true);
    }

    // The motor on a boat (for a boat found after the motor was put on it).
    public static int On(int boat)
    {
        foreach (var m in Moved.Values) if (m.Boat == boat) return m.Id;
        return 0;
    }

    public static string Status() => $"motors: {Spots.Count} lying about ({Spots.Count(s => s.Gone)} taken), {Moved.Count} moved: " +
        string.Join(", ", Moved.Values.Select(m => $"{m.Id:X}:{(m.Holder != 0 ? "held" : m.Boat != 0 ? "boat" : "ground")}"));
}

[HarmonyLib.HarmonyPatch(typeof(BoatEngine), nameof(BoatEngine.OnEnable))]
static class MotorEnabled
{
    static void Postfix(BoatEngine __instance)
    {
        try { Motors.Seen(__instance); }
        catch (Exception x) { Core.Err(x); }
    }
}

