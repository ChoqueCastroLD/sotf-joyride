using Sons.Ai.Vail;
using Sons.Gameplay.TreeCutting;
using TheForest.Utils;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Joyride;

public class Data
{
    // 2: a trailer's rig points along its drawbar (it used to point out of its back).
    // 3: boats need a motor fitted (boats used before keep theirs); motors that left their spot.
    public int Version = 3;
    public List<int> Ids = new();
    // Per vehicle: rig position 3, rotation 4, prop offset 3 + 4, half length, half width, height, fuel, arm 3.
    public List<float[]> Vehicles = new();
    // Per motor that left its spot: its id, the boat it is on (0: none), and position 3, rotation 4, where it came from 3.
    public List<int> MotorIds = new();
    public List<int> MotorBoats = new();
    public List<float[]> Motors = new();
}

// Every vehicle of the island: found once when the world loads, adopted when first used, saved by the host.
// Also what the player standing next to one can do with it (the one prompt), and who sits where (the host decides).
public static class Garage
{
    public const int FuelItem = 414;
    public const float FuelPerBottle = 0.25f;

    public static readonly List<Vehicle> All = new();
    public static readonly List<Vehicle> Adopted = new();
    static readonly Dictionary<int, Vehicle> ById = new();
    public static Data Saved;
    static int _scans;
    static float _nextScan, _nextFocus, _nextSlow;
    static Dictionary<IntPtr, Sons.DistanceActivatedGroup> _groups;

    public static Vehicle Find(int id) => ById.TryGetValue(id, out var v) ? v : null;

    // ---------------------------------------------------------------- finding them

    public static void Open()
    {
        _scans = 0;
        _nextScan = 0;
        _groups = null;
    }

    public static void Close()
    {
        foreach (var v in Adopted)
        {
            v.Helm?.Destroy();
            foreach (var go in v.PutAway) if (go) go.SetActive(true);
            if (v.Rig) UnityEngine.Object.Destroy(v.Rig.gameObject);
        }
        All.Clear();
        Adopted.Clear();
        ById.Clear();
        _groups = null;
        _focus = default;
    }

    // The props live in one scene of the game, as root objects or under a few named containers.
    static void Scan()
    {
        _scans++;
        _nextScan = Time.time + 3;
        var scene = SceneManager.GetSceneByName("SonsStorySpots");
        if (!scene.IsValid() || !scene.isLoaded) return;
        foreach (var root in scene.GetRootGameObjects())
        {
            if (!root) continue;
            var n = root.name;
            if (n == "Excavators" || n == "Yachts") { for (var i = 0; i < root.transform.childCount; i++) Consider(root.transform.GetChild(i)); }
            else Consider(root.transform);
        }
        if (All.Count == 0) return;
        _scans = 99;
        Core.Log($"found {All.Count} vehicles: {string.Join(", ", All.GroupBy(v => v.S.Label).Select(g => $"{g.Count()} {g.Key}"))}");
        if (Saved != null && Core.Host)
        {
            Apply(Saved);
            // (Players may already be in, on a server that took its time: they get the vehicles as they were saved.)
            Net.Everything();
        }
        Saved = null;
        Net.Found();
    }

    static void Consider(Transform t)
    {
        var n = t.name;
        var cut = n.IndexOf(" (", StringComparison.Ordinal);
        if (cut > 0) n = n.Substring(0, cut);
        if (n == "BoatEngine") { Motors.Found(t); return; }
        foreach (var s in Spec.All)
        {
            if (s.Off || Array.IndexOf(s.Names, n) < 0) continue;
            if (s.Streamed && !t.GetComponent<Endnight.Rendering.AssetReferenceRenderable>()) return;
            var anchor = s.Anchor != null ? t.Find(s.Anchor) : t;
            // Under the sea (the sunken yacht) or a toy-sized copy: not something to drive.
            if (!anchor || anchor.position.y < 2 || t.lossyScale.x < 0.6f) return;
            var p = anchor.position;
            var id = ((int)s.Kind * 73856093) ^ (Mathf.RoundToInt(p.x) * 19349663) ^ (Mathf.RoundToInt(p.z) * 83492791);
            if (ById.ContainsKey(id)) return;
            var v = new Vehicle(id, s, t, p);
            v.Motor = Motors.On(id);
            All.Add(v);
            ById[id] = v;
            return;
        }
    }

    // The game switches far props off in groups. One of ours is taken out of its group for good: we look after it.
    public static void Release(GameObject go)
    {
        if (_groups == null)
        {
            _groups = new Dictionary<IntPtr, Sons.DistanceActivatedGroup>();
            foreach (var g in Resources.FindObjectsOfTypeAll<Sons.DistanceActivatedGroup>())
            {
                if (!g || g._targetGameObjects == null) continue;
                foreach (var t in g._targetGameObjects) if (t) _groups[t.Pointer] = g;
            }
        }
        if (_groups.TryGetValue(go.Pointer, out var group) && group) group._targetGameObjects.Remove(go);
    }

    // ---------------------------------------------------------------- every frame

    public static void Tick()
    {
        if (_scans < 12 && Time.time >= _nextScan) Scan();
        var dt = Time.deltaTime;
        foreach (var v in Adopted)
        {
            // (A dedicated server draws nothing: no hands, screens or propellers there.)
            if (!Core.Ds) v.Helm?.Tick();
            if (Rider.Driving(v)) continue;
            if (Time.time < v.LocalUntil) v.Simulate(0, 0, v.Push.sqrMagnitude < 0.01f, dt);
            else if (!v.Local) v.Follow(dt);
        }
        if (Time.time >= _nextSlow) Slow();
        // A dedicated server only follows what it hears: no sound, no prompt, nobody to look or press a key.
        if (Core.Ds) return;
        Fx.Engines();
        if (Time.time >= _nextFocus) Focus();
        if (_focus.Act != Act.None && !Rider.Seated && LocalPlayer.IsInWorld && Sons.Input.InputSystem.InputMapping.@default.Take.WasPressedThisFrame()) Use(_focus);
    }

    // (Tests press the key this way.)
    public static string FocusText => _focus.Act != Act.None ? _focus.Text : null;

    public static void UseFocus()
    {
        if (_focus.Act != Act.None && !Rider.Seated) Use(_focus);
    }

    public static void Late() { }

    // Every two seconds: adopted vehicles far from everyone are switched off, and seats of players who left are freed.
    static void Slow()
    {
        _nextSlow = Time.time + 2;
        Motors.Slow();
        foreach (var v in Adopted)
        {
            if (!v.Rig) continue;
            var near = false;
            foreach (var p in Core.Players) if (p.t && (p.t.position - v.Pos).sqrMagnitude < 160 * 160) { near = true; break; }
            if (v.Rig.gameObject.activeSelf != near) { v.Rig.gameObject.SetActive(near); v.Refresh(); }
            if (!Core.Host || !v.HasPlayers) continue;
            for (var i = 0; i < v.Seats.Length; i++)
            {
                var s = v.Seats[i];
                if (s == 0 || s == Vehicle.Kelvin || s == Vehicle.Virginia || s == Net.Me || Core.PlayerById(s)) continue;
                v.Seats[i] = 0;
                Changed(v);
            }
        }
    }

    // ---------------------------------------------------------------- the prompt

    enum Act : byte { None, Seat, Fuel, Push, Hitch, Unhitch, Motor }

    struct Option
    {
        public Vehicle V;
        public Act Act;
        public int Seat;
        public Vector3 At;
        public string Text;
        public int Icon;
        public Action Do;
    }

    static Option _focus;
    static Vehicle _fuelFocus;
    static Transform _ui;

    // What the player is looking at, ten times a second: the nearest thing to do on a vehicle within arm's reach.
    static void Focus()
    {
        _nextFocus = Time.time + 0.1f;
        var best = default(Option);
        if (!Rider.Seated && LocalPlayer.IsInWorld && LocalPlayer.MainCamTr)
        {
            var eye = LocalPlayer.MainCamTr.position;
            var look = LocalPlayer.MainCamTr.forward;
            var score = 0.82f;
            void Offer(Vector3 at, string text, Action act)
            {
                var to = at - eye;
                var d = to.magnitude;
                if (d > 3.2f || d < 0.05f) return;
                var s = Vector3.Dot(to / d, look);
                if (s <= score) return;
                score = s;
                best = new Option { Act = Act.Motor, At = at, Text = text, Icon = Fx.MotorIcon, Do = act };
            }
            Motors.Prompts(eye, Offer);
            // With a motor in both arms there is nothing else to do with a vehicle.
            if (!Motors.Carrying) foreach (var v in All)
            {
                if ((v.Pos - eye).sqrMagnitude > 14 * 14 + v.HalfL * v.HalfL * 4 || !v.Loaded || !v.Ready) continue;
                void Try(Act act, int seat, Vector3 at, string text, int icon)
                {
                    var to = at - eye;
                    var d = to.magnitude;
                    if (d > 3.2f || d < 0.05f) return;
                    var s = Vector3.Dot(to / d, look);
                    if (s <= score) return;
                    score = s;
                    best = new Option { V = v, Act = act, Seat = seat, At = at, Text = text, Icon = icon };
                }
                for (var i = 0; i < v.Seats.Length; i++)
                {
                    if (v.Seats[i] != 0) continue;
                    // A boat with no motor has nothing to steer with: its stern says so (see Motors.Prompts).
                    if (i == 0 && !v.Runs) continue;
                    var text = i > 0 || v.S.Kind == Kind.Trailer ? Lang.T(Lang.Ride) : !v.S.Engine ? Lang.T(Lang.Paddle) : v.Fuel > 0 ? Lang.T(Lang.Drive) : $"{Lang.T(Lang.Drive)} ({Lang.T(Lang.NoFuel)})";
                    Try(Act.Seat, i, v.SeatPos(i) + Vector3.up * 0.75f, text, Fx.Grab);
                }
                var up = Vector3.up * Mathf.Min(1.1f, v.Height * 0.6f + 0.2f);
                if (v.S.Engine && v.Fuel < 0.99f && LocalPlayer.Inventory.AmountOf(FuelItem, true, false) > 0)
                    Try(Act.Fuel, 0, v.Pos + v.Rot * new Vector3(v.HalfW * 0.9f, 0, -v.HalfL * 0.55f) + up, $"{Lang.T(Lang.AddFuel)} ({Mathf.RoundToInt(v.Fuel * 100)}%)", FuelItem);
                if (v.S.Kind == Kind.Trailer)
                {
                    // Hitched to whatever stands at one of its ends.
                    if (v.Tower != null) Try(Act.Unhitch, 0, v.Pos + v.Forward * (v.TowEnd * v.HalfL) + up, "Unhitch", Fx.Grab);
                    else if (Puller(v, out var end) != null) Try(Act.Hitch, 0, v.Pos + v.Forward * (end * v.HalfL) + up, "Hitch", Fx.Grab);
                }
                if (!v.HasRiders && v.S.Kind != Kind.Yacht && v.Tower == null)
                {
                    // Pushed from whichever end you stand at.
                    var end = Vector3.Dot(eye - v.Pos, v.Forward) > 0 ? 1 : -1;
                    Try(Act.Push, 0, v.Pos + v.Forward * (end * v.HalfL * 0.95f) + up * 0.8f, Lang.T(Lang.Push), 0);
                }
            }
        }
        _focus = best;
        Fx.Prompt(ref _ui, best.At, best.Icon, best.Act != Act.None ? best.Text : null);
        _fuelFocus = best.Act == Act.Fuel ? best.V : null;
    }

    static void Use(Option o)
    {
        if (o.Act == Act.Motor)
        {
            o.Do?.Invoke();
            _nextFocus = 0;
            return;
        }
        var v = o.V;
        if (!v.Adopt()) return;
        Net.Adopt(v);
        switch (o.Act)
        {
            case Act.Seat:
                Ask(v, o.Seat);
                break;
            case Act.Fuel:
                if (LocalPlayer.Inventory.AmountOf(FuelItem, true, false) <= 0) break;
                LocalPlayer.Inventory.RemoveItem(FuelItem, 1, false, false, false, null, false);
                Fx.Pour(v);
                Net.Fuel(v, FuelPerBottle, 1);
                break;
            case Act.Hitch:
                if (Puller(v, out var end) is { } puller && puller.Adopt())
                {
                    Net.Adopt(puller);
                    Net.Tow(v, puller, end);
                }
                break;
            case Act.Unhitch:
                Net.Tow(v, null, 1);
                break;
            case Act.Push:
                var dir = Core.Flat(LocalPlayer.MainCamTr.forward).normalized;
                // Along the hull: a boat slides bow or stern first, a cart rolls on its wheels.
                var along = Vector3.Dot(dir, v.Forward) >= 0 ? v.Forward : -v.Forward;
                v.Push = Core.Flat(Vector3.Slerp(dir, along, 0.7f)).normalized * (v.S.Kind == Kind.Excavator ? 0.6f : 2.6f);
                v.LocalUntil = Time.time + 2.5f;
                Fx.Shove(v);
                break;
        }
        _nextFocus = 0;
    }

    // A land vehicle with an engine whose tail is at one end of the trailer.
    static Vehicle Puller(Vehicle trailer, out int end)
    {
        end = 1;
        foreach (var o in All)
        {
            if (o == trailer || o.S.Water || !o.S.Engine || o.Tow != null || !o.Ready || (o.Pos - trailer.Pos).sqrMagnitude > 12 * 12) continue;
            // (Only its drawbar end: the nose of the trailer.)
            var tail = o.Pos - o.Forward * o.HalfL;
            if ((trailer.Pos + trailer.Forward * trailer.HalfL - tail).sqrMagnitude <= 3 * 3) return o;
        }
        return null;
    }

    public static void SetTow(Vehicle trailer, Vehicle puller, int end)
    {
        if (trailer.Tower != null) trailer.Tower.Tow = null;
        trailer.Tower = puller;
        trailer.TowEnd = end;
        if (puller != null)
        {
            if (puller.Tow != null) puller.Tow.Tower = null;
            puller.Tow = trailer;
            Fx.Click(trailer);
        }
    }

    // ---------------------------------------------------------------- seats

    // The local player wants a seat (or to get off: seat -1).
    public static void Ask(Vehicle v, int seat)
    {
        if (Core.Host) Grant(v, seat, Net.Me);
        else Net.SeatRequest(v, seat);
    }

    // Host: one player, one seat.
    public static void Grant(Vehicle v, int seat, ulong who)
    {
        if (who == 0 || !v.Adopted) return;
        if (seat == 0 && !v.Runs) return;
        if (seat >= 0 && seat < v.Seats.Length && v.Seats[seat] != 0 && v.Seats[seat] != who)
        {
            // A companion gives the seat up to a player.
            if (v.Seats[seat] is Vehicle.Kelvin or Vehicle.Virginia) Crew.Bump(v, seat);
            else return;
        }
        foreach (var o in Adopted)
        {
            var i = o.SeatOf(who);
            if (i < 0 || o == v && i == seat) continue;
            o.Seats[i] = 0;
            if (o != v) Changed(o);
        }
        if (seat >= 0 && seat < v.Seats.Length) v.Seats[seat] = who;
        Changed(v);
    }

    public static void Changed(Vehicle v)
    {
        Net.Seats(v);
        OnSeats(v);
    }

    // Everyone, after the seats of a vehicle changed.
    public static void OnSeats(Vehicle v)
    {
        // A dedicated server sits nobody: no arms to hold, no seat of its own (its id, 0, is every empty seat's).
        if (Core.Ds) { Crew.OnSeats(v); return; }
        v.Helm?.Driver(v.Seats[0]);
        var mine = v.SeatOf(Net.Me);
        if (mine >= 0 && (Rider.V != v || Rider.Seat != mine)) Rider.Sit(v, mine);
        else if (mine < 0 && Rider.V == v) Rider.Off();
        if (Core.Host) Crew.OnSeats(v);
    }

    // ---------------------------------------------------------------- things the host does for everyone

    public static void AddFuel(Vehicle v, float amount) => v.Fuel = Mathf.Clamp01(v.Fuel + amount);

    public static void Hurt(VailActor actor, float damage, Vector3 dir)
    {
        if (!actor || actor.IsDead()) return;
        if (!Core.Host) { Net.Hurt(actor, damage); return; }
        // Companions are bumped, never run over.
        if (actor.TypeId is VailActorTypeId.Robby or VailActorTypeId.Virginia) return;
        actor.DamageActor(damage, false);
    }

    // The game fells its own trees and tells every client: only the host cuts.
    public static void Fell(Vector3 at, Vector3 dir)
    {
        if (!Core.Host) { Net.Fell(at, dir); return; }
        foreach (var c in Physics.OverlapSphere(at + Vector3.up, 1.5f, ~0, QueryTriggerInteraction.Ignore))
        {
            var tree = Fx.TreeOf(c);
            if (!tree) continue;
            try { if (tree.GetComponent<TreeSwapper>() is { } sw) sw.InstantCutForceFall(Core.Flat(dir).normalized); }
            catch (Exception e) { Core.Err(e); }
            return;
        }
    }

    // ---------------------------------------------------------------- save

    public static Data Save()
    {
        var d = new Data();
        foreach (var v in Adopted)
        {
            if (!v.Rig) continue;
            v.Offsets(out var op, out var oq);
            var p = v.Rig.position;
            var q = v.Rig.rotation;
            d.Ids.Add(v.Id);
            d.Vehicles.Add(new[] { p.x, p.y, p.z, q.x, q.y, q.z, q.w, op.x, op.y, op.z, oq.x, oq.y, oq.z, oq.w, v.HalfL, v.HalfW, v.Height, v.Fuel, v.Aux[0], v.Aux[1], v.Aux[2] });
        }
        Motors.Save(d);
        return d;
    }

    public static void Load(Data d)
    {
        if (Net.Client || d == null) return;
        // The world may not be there yet: applied once the vehicles are found.
        if (All.Count > 0) Apply(d);
        else Saved = d;
    }

    static void Apply(Data d)
    {
        var n = 0;
        for (var i = 0; i < d.Ids.Count && i < d.Vehicles.Count; i++)
        {
            var f = d.Vehicles[i];
            if (f == null || f.Length < 21 || Find(d.Ids[i]) is not { } v) continue;
            try
            {
                var rot = new Quaternion(f[3], f[4], f[5], f[6]);
                var offPos = new Vector3(f[7], f[8], f[9]);
                var offRot = new Quaternion(f[10], f[11], f[12], f[13]);
                if (d.Version < 2 && v.S.Kind == Kind.Trailer)
                {
                    // Saved back to front: the rig is turned round under the trailer, which stays where it stood.
                    var about = Quaternion.Euler(0, 180, 0);
                    rot *= about;
                    offPos = about * offPos;
                    offRot = about * offRot;
                }
                v.AdoptAs(new Vector3(f[0], f[1], f[2]), rot, offPos, offRot, f[14], f[15], f[16]);
                v.Fuel = f[17];
                v.Aux[0] = f[18];
                v.Aux[1] = f[19];
                v.Aux[2] = f[20];
                // Boats from before motors had to be fitted keep the one they had.
                if (d.Version < 3 && v.S.Kind == Kind.OldBoat) Motors.Spare(v);
                n++;
            }
            catch (Exception e) { Core.Err(e); }
        }
        try { Motors.Load(d); }
        catch (Exception e) { Core.Err(e); }
        Core.Log($"save: {n} vehicles put back where they were left; " + Motors.Status());
    }

    // ---------------------------------------------------------------- debug

    public static string Status() => $"{All.Count} vehicles, {Adopted.Count} adopted; {Motors.Status()}\n" + string.Join("\n", Adopted.Select(v => v.Describe()));

    public static void DebugGoto(string kind)
    {
        if (!LocalPlayer.Transform) { Core.Log("joyride_goto needs a player (not on a dedicated server)"); return; }
        kind = (kind ?? "").Trim().ToLowerInvariant();
        var me = LocalPlayer.Transform.position;
        Vehicle best = null;
        foreach (var v in All)
            if ((kind == "" || v.S.Kind.ToString().ToLowerInvariant() == kind) && (v.Pos - me).sqrMagnitude > 25 * 25 && (best == null || (v.Pos - me).sqrMagnitude < (best.Pos - me).sqrMagnitude)) best = v;
        if (best == null) { Core.Log("no such vehicle: excavator, trailer, oldboat, yacht"); return; }
        LocalPlayer.Transform.position = best.Pos + new Vector3(3, 2, 3);
        Core.Log("at " + best.Describe());
    }

    public static void DebugFuel()
    {
        if (!LocalPlayer.Transform) { Core.Log("joyride_fuel needs a player (not on a dedicated server)"); return; }
        var me = LocalPlayer.Transform.position;
        Vehicle best = null;
        foreach (var v in All) if (v.S.Engine && (best == null || (v.Pos - me).sqrMagnitude < (best.Pos - me).sqrMagnitude)) best = v;
        if (best == null || !best.Adopt()) return;
        Net.Adopt(best);
        Net.Fuel(best, 1);
        Core.Log("filled " + best.Describe());
    }
}
