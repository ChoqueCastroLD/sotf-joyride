using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Sons.Ai.Vail;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Joyride;

// One vehicle of the island. Until somebody uses it, it is just the game's prop where the game put it. The first use
// "adopts" it: the prop goes under a rig of ours (origin at the bottom centre of the body, +Z along its nose) that we move.
// Whoever drives or pushes it moves it on their own machine and tells the others; everyone else follows what they hear.
public sealed class Vehicle
{
    // Seat values that are not players.
    public const ulong Kelvin = 2, Virginia = 3;

    public readonly int Id;
    public readonly Spec S;
    public readonly Transform Prop;
    public readonly Vector3 Home;
    public Transform Rig;
    public float HalfL, HalfW, Height;
    public float Fuel, Speed;
    public readonly ulong[] Seats;
    public readonly float[] Aux = new float[3];
    public Vector3 Push;
    // This machine moves it until then even with nobody at the wheel (a push, or rolling to a stop after the driver left).
    public float LocalUntil = -1;
    public bool Afloat;
    public Digger Arm;
    public Helm Helm;
    // The motor fitted to a boat (0: none, and a boat without one does not run).
    public int Motor;
    public bool Runs => S.Kind != Kind.OldBoat || Motor != 0;
    public Running Gear;
    // How hard the helm is over, -1..1 (for the hands, the tiller and the outboard).
    public float Steer;
    // Where it is, without asking the engine.
    public Vector3 Pos;
    public float NextSplash;
    public int MovedFrame;
    // The trailer this one pulls, who pulls this one, and which end of it is hitched (1 nose, -1 tail).
    public Vehicle Tow, Tower;
    public int TowEnd = 1;
    // What stopped it last (for the status command).
    public string LastBlock;

    bool _measured;
    Vector3 _vPos, _offPos;
    Quaternion _vRot, _offRot;
    Vector3 _up = Vector3.up;
    Vector3 _netPos, _fromPos, _wedgedAt;
    Quaternion _netRot, _fromRot;
    public static float Planing = 0.22f;
    Crest.SampleHeightHelper _bowWave;
    float _netAt = -10, _sentAt = -10, _bob, _yaw, _yawBefore, _depth, _line, _roll, _pitch;
    Vector3 _sentPos;
    Quaternion _sentRot;
    Collider[] _cols;
    readonly Dictionary<IntPtr, float> _rammed = new();
    readonly HashSet<IntPtr> _wedged = new();
    Crest.SampleHeightHelper _wave;

    public Vehicle(int id, Spec s, Transform prop, Vector3 at)
    {
        Id = id;
        S = s;
        Prop = prop;
        Home = Pos = at;
        Seats = new ulong[s.Seats.Length];
        // What was left in the tank when it was abandoned: a little, never the same.
        Fuel = s.Engine ? 0.08f + (Mathf.Abs(id) % 97) / 97f * 0.3f : 0;
    }

    public bool Adopted => Rig;
    // Moved on this machine right now (driven, pushed, or pulled by something that is).
    public bool Local => Rider.Driving(this) || Time.time < LocalUntil || Tower != null && Tower.Local;
    public Quaternion Rot => Rig ? Rig.rotation : _vRot;
    public Vector3 Forward => Rot * Vector3.forward;
    public bool Toy;
    public bool Ready => _measured || !Toy && Measure();
    public bool Loaded => Prop && Prop.gameObject.activeInHierarchy;

    public bool HasRiders
    {
        get
        {
            foreach (var s in Seats) if (s != 0) return true;
            return false;
        }
    }

    public bool HasPlayers
    {
        get
        {
            foreach (var s in Seats) if (s != 0 && s != Kelvin && s != Virginia) return true;
            return false;
        }
    }

    public int SeatOf(ulong who)
    {
        for (var i = 0; i < Seats.Length; i++) if (Seats[i] == who) return i;
        return -1;
    }

    public int FreeSeat(bool fromBack)
    {
        if (fromBack) { for (var i = Seats.Length - 1; i >= 1; i--) if (Seats[i] == 0) return i; }
        else for (var i = 0; i < Seats.Length; i++) if (Seats[i] == 0) return i;
        return -1;
    }

    // ---------------------------------------------------------------- the body

    // Size and nose of the body, from its meshes (they are there once the prop has streamed in).
    bool Measure()
    {
        if (!Prop) return false;
        var any = false;
        var min = Vector3.positiveInfinity;
        var max = Vector3.negativeInfinity;
        foreach (var mf in Prop.GetComponentsInChildren<MeshFilter>(true))
        {
            var m = mf.sharedMesh;
            if (!m || S.Body != null && !mf.name.Contains(S.Body)) continue;
            var b = m.bounds;
            for (var i = 0; i < 8; i++)
            {
                var c = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                var p = Prop.InverseTransformPoint(mf.transform.TransformPoint(c));
                min = Vector3.Min(min, p);
                max = Vector3.Max(max, p);
            }
            any = true;
        }
        if (!any) return false;
        var size = max - min;
        var center = (min + max) * 0.5f;
        var ls = Prop.lossyScale;
        var alongX = size.x * Mathf.Abs(ls.x) > size.z * Mathf.Abs(ls.z);
        var nose = alongX ? Vector3.right : Vector3.forward;
        if (S.Flip) nose = -nose;
        HalfL = (alongX ? size.x * Mathf.Abs(ls.x) : size.z * Mathf.Abs(ls.z)) * 0.5f;
        // A model boat on a shelf is not something to sit in.
        if (HalfL < 0.9f) { Toy = true; return false; }
        HalfW = (alongX ? size.z * Mathf.Abs(ls.z) : size.x * Mathf.Abs(ls.x)) * 0.5f;
        Height = size.y * Mathf.Abs(ls.y);
        _vPos = Prop.TransformPoint(new Vector3(center.x, min.y, center.z));
        _vRot = Prop.rotation * Quaternion.LookRotation(nose, Vector3.up);
        Pos = _vPos;
        _measured = true;
        return true;
    }

    // First use on this machine: from its own meshes.
    public bool Adopt()
    {
        if (Rig) return true;
        if (!Ready) return false;
        MakeRig(_vPos, _vRot);
        Prop.SetParent(Rig, true);
        _offPos = Prop.localPosition;
        _offRot = Prop.localRotation;
        Finish();
        return true;
    }

    // Adopted elsewhere (another player, or a save): same rig, even if the prop has not streamed in here yet.
    public void AdoptAs(Vector3 pos, Quaternion rot, Vector3 offPos, Quaternion offRot, float halfL, float halfW, float height)
    {
        HalfL = halfL;
        HalfW = halfW;
        Height = height;
        _measured = true;
        if (Rig) { SetPose(pos, rot); return; }
        MakeRig(pos, rot);
        var ls = Prop.lossyScale;
        Prop.SetParent(Rig, false);
        Prop.localPosition = _offPos = offPos;
        Prop.localRotation = _offRot = offRot;
        Prop.localScale = ls;
        Finish();
    }

    void MakeRig(Vector3 pos, Quaternion rot)
    {
        Garage.Release(Prop.gameObject);
        var go = new GameObject("JoyrideVehicle");
        Rig = go.transform;
        Rig.SetPositionAndRotation(pos, rot);
        _up = rot * Vector3.up;
        _yaw = Yaw(rot);
        Pos = pos;
    }

    // How the hull sat in the water where the game left it (a yacht keeps its own waterline).
    void Waterline()
    {
        _line = -S.Sink * Height;
        if (!S.Water) return;
        var depth = Core.WaterDepth(Pos, out var surface);
        if (depth >= S.Draft && Mathf.Abs(Pos.y - surface) < Height) _line = Pos.y - surface;
    }

    void Finish()
    {
        Waterline();
        if (!Prop.gameObject.activeSelf) Prop.gameObject.SetActive(true);
        // One kinematic body for every collider of the prop: moving it is cheap, and it shoves what it touches.
        var rb = Rig.gameObject.AddComponent<Rigidbody>();
        rb.isKinematic = true;
        rb.useGravity = false;
        _cols = null;
        if (S.Kind == Kind.Excavator) Arm = new Digger(this);
        if (S.Speed > 0) Helm = new Helm(this);
        if (S.Kind is Kind.Excavator or Kind.Trailer) Gear = new Running(this);
        Embedded();
        Resting();
        Garage.Adopted.Add(this);
        Core.Log($"adopted {S.Label} {Id} at {Pos} size {HalfL * 2:0.0}x{HalfW * 2:0.0}x{Height:0.0}");
    }

    public void Offsets(out Vector3 pos, out Quaternion rot)
    {
        pos = _offPos;
        rot = _offRot;
    }

    public Collider[] Colliders => _cols ??= Rig ? Rig.GetComponentsInChildren<Collider>(true) : Array.Empty<Collider>();

    // The prop streams its model in and out: colliders found again after that.
    public void Refresh() => _cols = null;

    public void SetPose(Vector3 pos, Quaternion rot)
    {
        if (!Rig) return;
        Rig.SetPositionAndRotation(pos, rot);
        _up = rot * Vector3.up;
        _yaw = Yaw(rot);
        Pos = pos;
    }

    // Heading of a (possibly tilted) rig: where its nose points on the map.
    static float Yaw(Quaternion rot)
    {
        var f = Core.Flat(rot * Vector3.forward);
        return f.sqrMagnitude < 1e-6f ? rot.eulerAngles.y : Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg;
    }

    // ---------------------------------------------------------------- seats

    public Vector3 SeatPos(int i)
    {
        if (Arm != null && Arm.Cab) return Arm.SeatPos;
        var s = S.Seats[i];
        return Pos + Rot * (S.Metres ? s : new Vector3(s.x * HalfW, s.y * Height, s.z * HalfL));
    }

    public Quaternion SeatRot(int i) => Arm != null && Arm.Cab ? Arm.SeatRot : Rot * Quaternion.Euler(0, S.Facing[i], 0);

    // Where someone getting off stands: beside their seat, else behind, else in front.
    public Vector3 ExitSpot(int seat)
    {
        // Off a yacht's seat you are still on its deck.
        if (S.Kind == Kind.Yacht) return SeatPos(seat) + Vector3.up * 0.25f - Rot * Vector3.right * (Mathf.Sign(S.Seats[seat].x) * 0.5f);
        var s = S.Seats[seat];
        var side = s.x < 0 ? -1 : 1;
        var rot = Quaternion.Euler(0, Rot.eulerAngles.y, 0);
        var z = s.z * HalfL;
        foreach (var off in new[] { new Vector3(side * (HalfW + 0.8f), 0, z), new Vector3(-side * (HalfW + 0.8f), 0, z), new Vector3(0, 0, -HalfL - 1), new Vector3(0, 0, HalfL + 1) })
        {
            var p = Pos + rot * off;
            var depth = Core.WaterDepth(p, out var surface);
            // In deep water they swim; on land or in the shallows they stand on the ground.
            p.y = depth > 1.2f ? surface - 1.2f : Ground(p, Pos.y + 2, out var y) ? y : Core.TerrainY(p);
            if (!Physics.CheckCapsule(p + Vector3.up * 0.5f, p + Vector3.up * 1.6f, 0.3f, Core.Solid, QueryTriggerInteraction.Ignore)) return p + Vector3.up * 0.1f;
        }
        return Pos + Vector3.up * (Height + 0.3f);
    }

    // ---------------------------------------------------------------- moving it

    static readonly Il2CppStructArray<RaycastHit> Hits = new(16);
    static readonly Il2CppReferenceArray<Collider> Near = new(32);

    // The ground under a point (not the vehicle itself), looked for from a little above its floor so it can go under roofs.
    bool Ground(Vector3 p, float from, out float y)
    {
        y = 0;
        var n = Physics.RaycastNonAlloc(new Vector3(p.x, from, p.z), Vector3.down, Hits, 30, Core.Solid, QueryTriggerInteraction.Ignore);
        var best = float.MaxValue;
        for (var i = 0; i < n; i++)
        {
            var h = Hits[i];
            if (h.distance >= best || Rig && h.collider.transform.IsChildOf(Rig) || Fixed(h.collider)) continue;
            best = h.distance;
            y = h.point.y;
        }
        return best < float.MaxValue;
    }

    // Driven or pushed here: one step. throttle and steer are -1..1.
    public void Simulate(float throttle, float steer, bool brake, float dt)
    {
        if (!Rig) return;
        // A hull sitting on the bottom in the shallows can still crawl off it; high and dry it cannot move itself.
        var aground = S.Water && !Afloat;
        // (A yacht has the power to drag its keel off a beach; a small boat has to be pushed.)
        var canDrive = S.Speed > 0 && Runs && (!S.Engine || Fuel > 0) && (!aground || _depth > 0.12f || S.Kind == Kind.Yacht);
        var target = !canDrive || brake ? 0 : aground ? throttle * S.Crawl : throttle >= 0 ? throttle * S.Speed : throttle * S.Reverse;
        var slowing = Mathf.Abs(target) < Mathf.Abs(Speed) || target * Speed < 0;
        // A hull afloat carries its way; wheels and tracks pull up quickly; a keel in the sand stops dead.
        var rate = aground && slowing ? 14 : brake ? S.Accel * 4 : slowing ? S.Water && target == 0 ? S.Accel * 0.5f : S.Accel * 1.8f : S.Accel;
        var before = Speed;
        Speed = Mathf.MoveTowards(Speed, target, rate * dt);
        if (S.Engine && canDrive && !brake && Mathf.Abs(throttle) > 0.05f) Fuel = Mathf.Max(0, Fuel - Mathf.Abs(throttle) * dt / S.Tank);
        Steer = Mathf.MoveTowards(Steer, steer, 4 * dt);
        var yaw = _yawBefore = _yaw;
        // Wheels and rudders only bite with way on (backwards they steer the other way); tracks turn on the spot.
        var grip = S.Tracks ? canDrive ? 1 : 0 : Mathf.Clamp(Speed / 2.5f, -1, 1);
        // (The helm takes a moment to come over: no twitching.)
        yaw += Steer * S.Turn * grip * dt;
        _yaw = yaw;
        // How the body carries itself: a boat banks into its turn, a yacht heels away from it, tracks rock when they bite or brake.
        var way = S.Speed > 0 ? Mathf.Clamp(Speed / S.Speed, -1, 1) : 0;
        var roll = !S.Water || !Afloat ? 0 : S.Kind == Kind.Yacht ? Steer * way * 4 : -Steer * way * 9;
        var pitch = S.Tracks && dt > 0 ? Mathf.Clamp((Speed - before) / dt / S.Accel, -2, 2) * -1.6f : 0;
        _roll = Mathf.Lerp(_roll, roll, Mathf.Min(1, 3 * dt));
        _pitch = Mathf.Lerp(_pitch, pitch, Mathf.Min(1, 5 * dt));
        var fwd = Quaternion.Euler(0, yaw, 0) * Vector3.forward;
        var move = fwd * (Speed * dt) + Push * dt;
        Push = Vector3.MoveTowards(Push, Vector3.zero, 2.2f * dt);
        var pos = Rig.position;
        var next = pos + move;
        if (Arm != null && (move.sqrMagnitude > 1e-9f || Mathf.Abs(Mathf.DeltaAngle(_yawBefore, yaw)) > 1e-3f) && Arm.Blocks(move, Mathf.DeltaAngle(_yawBefore, yaw)))
        {
            // The arm is out against something: the tracks stop (and do not turn into it).
            yaw = _yaw = _yawBefore;
            Speed = 0;
            Push = Vector3.zero;
            move = Vector3.zero;
            next = pos;
            LastBlock = "arm: " + Arm.BlockedBy;
        }
        if (move.sqrMagnitude > 1e-9f && (Blocked(next, yaw, move.normalized) || Drowns(pos, next)))
        {
            if (Mathf.Abs(Speed) > 2) Fx.Bump(this);
            Speed *= -0.15f;
            Push = Vector3.zero;
            next = pos;
        }
        Place(pos, next, yaw, dt);
        Arm?.Apply();
        Tell();
        Tow?.Trail(this, dt);
    }

    void Place(Vector3 pos, Vector3 next, float yaw, float dt)
    {
        var fwd = Quaternion.Euler(0, yaw, 0) * Vector3.forward;
        var right = Quaternion.Euler(0, yaw, 0) * Vector3.right;
        if (S.Water)
        {
            var depth = Core.WaterDepth(next, out var surface);
            // The heightmap is not the whole bottom (reed beds, holes, seabed meshes): where it reads shallow but the real
            // ground under the hull is well below it, the water is measured from that ground, or the hull would be set
            // down on it, under the water. (Only asked in the shallows: nothing more on open water.)
            if (depth < S.Draft && Ground(next, pos.y + Mathf.Min(2.2f, Height * 0.6f + 0.6f), out var gy) && gy < Core.TerrainY(next) - 0.25f)
            {
                var g = new Vector3(next.x, gy + 0.05f, next.z);
                var real = Sons.Physics.WaterUtilities.WorldPositionDepthInWater(g, false);
                if (real > depth) { depth = real; surface = g.y + real; }
            }
            _depth = depth;
            Afloat = depth >= S.Draft;
            if (Afloat)
            {
                // Riding the water: on the swell the sea really has there (height and slope), with a slow roll of its own
                // and a nose that lifts with speed. A small hull rides every wave; a big one only the long ones.
                _bob += dt;
                var k = Mathf.Clamp01(1.2f / Mathf.Max(HalfL, 0.6f));
                var swell = Vector3.up;
                try
                {
                    _wave ??= new Crest.SampleHeightHelper();
                    _wave.Init(next, Mathf.Max(1.5f, HalfW * 2.5f), false, null);
                    // (Lakes have no swell: the sea's answer is far from their surface and is ignored.)
                    if (_wave.Sample(out float h, out Vector3 n) && Mathf.Abs(h - surface) < 2.5f)
                    {
                        surface = h;
                        swell = Vector3.Slerp(Vector3.up, n, S.Kind == Kind.Yacht ? 0.35f : 0.8f);
                        // An open hull meeting a wave: it climbs it rather than letting the sea in over the bow.
                        if (S.Kind != Kind.Yacht)
                        {
                            _bowWave ??= new Crest.SampleHeightHelper();
                            _bowWave.Init(next + fwd * HalfL * 0.8f, Mathf.Max(1f, HalfW * 1.5f), false, null);
                            if (_bowWave.Sample(out float hb, out Vector3 _) && hb > surface && hb - surface < 1.5f) surface += (hb - surface) * 0.6f;
                        }
                    }
                }
                catch (Exception e) { Core.Err(e); }
                var up = Quaternion.FromToRotation(Vector3.up, swell) * (Quaternion.Euler(0, yaw, 0) * (Quaternion.Euler(Mathf.Sin(_bob * 1.3f) * 1.2f * k - Mathf.Clamp(Speed, 0, 12) * 0.35f * k, 0, Mathf.Sin(_bob * 0.9f + 1) * 1.8f * k) * Vector3.up));
                _up = Vector3.Slerp(_up, up, Mathf.Min(1, 5 * dt)).normalized;
                // Under way, a small boat rides up out of the water.
                var plane = S.Kind == Kind.Yacht ? 0 : Mathf.Clamp01(Speed / Mathf.Max(1, S.Speed)) * Planing * k;
                next.y = Mathf.Lerp(pos.y, surface + _line + plane, Mathf.Min(1, 8 * dt));
                Move(next, Quaternion.LookRotation(Vector3.ProjectOnPlane(fwd, _up).normalized, _up) * Quaternion.Euler(_pitch, 0, _roll));
                return;
            }
        }
        // On the ground: it sits on what is under its four corners.
        var from = pos.y + Mathf.Min(2.2f, Height * 0.6f + 0.6f);
        var a = next + fwd * (HalfL * 0.8f);
        var b = next - fwd * (HalfL * 0.8f);
        var w = right * (HalfW * 0.8f);
        var fl = Corner(a - w, from);
        var fr = Corner(a + w, from);
        var rl = Corner(b - w, from);
        var rr = Corner(b + w, from);
        var front = (fl + fr) * 0.5f;
        var rear = (rl + rr) * 0.5f;
        var normal = Vector3.Cross(front - rear, (fr + rr) * 0.5f - (fl + rl) * 0.5f).normalized;
        if (normal.y < 0) normal = -normal;
        // Too steep to climb: it stays where it was (it can still settle where it stands).
        if (normal.y < 0.72f && (next - pos).sqrMagnitude > 1e-9f) { Speed = 0; Push = Vector3.zero; next = pos; normal = _up; LastBlock = "steep"; }
        else next.y = Mathf.Lerp(pos.y, (fl.y + fr.y + rl.y + rr.y) * 0.25f - S.Keel, Mathf.Min(1, 12 * dt));
        // Wheels and tracks keep it from lying right over on broken ground: it leans, at most a quarter of the way.
        var lean = Vector3.Angle(normal, Vector3.up);
        if (lean > 22) normal = Vector3.Slerp(Vector3.up, normal, 22 / lean);
        _up = Vector3.Slerp(_up, normal, Mathf.Min(1, 7 * dt)).normalized;
        Move(next, Quaternion.LookRotation(Vector3.ProjectOnPlane(fwd, _up).normalized, _up) * Quaternion.Euler(_pitch, 0, _roll));
    }

    // Every step it takes goes through here, so whoever stands on it can be taken along.
    void Move(Vector3 p, Quaternion r)
    {
        _fromPos = Rig.position;
        _fromRot = Rig.rotation;
        MovedFrame = Time.frameCount;
        Rig.SetPositionAndRotation(p, r);
        Pos = p;
        Cargo(p, r);
        // Tracks and wheels turn by how far it really went, whoever moved it.
        Gear?.Moved(Vector3.Dot(p - _fromPos, Core.Flat(r * Vector3.forward).normalized), Mathf.DeltaAngle(Yaw(_fromRot), Yaw(r)) * Mathf.Deg2Rad);
    }

    // A log or another loose thing that belongs to another player's game (or the server's): here it is a body nothing
    // can push, so a vehicle stopped dead against it or climbed it, while in single player it just shoved it aside.
    // Those are no obstacle and no ground. (Asked once per body: remembered by pointer.)
    static readonly Dictionary<IntPtr, bool> _loose = new();

    static bool Fixed(Collider c)
    {
        var rb = c.attachedRigidbody;
        if (!rb || !rb.isKinematic) return false;
        if (_loose.TryGetValue(rb.Pointer, out var loose)) return loose;
        if (_loose.Count > 512) _loose.Clear();
        return _loose[rb.Pointer] = rb.GetComponentInChildren<Sons.Gameplay.PickUp>(true) || rb.GetComponentInParent<Sons.Gameplay.PickUp>();
    }

    // Loose things lying on its deck or its bed (logs, stones, anything dropped there) go where it goes. The hull is
    // not pushed by physics, it is put where it belongs each frame, so nothing dragged them along: they stayed behind
    // in the air and fell into the sea. Which things are aboard is looked at twice a second, and only while it moves.
    // (In multiplayer each game carries the things it owns: the others see them through the game's own sync.)
    readonly List<Rigidbody> _cargo = new();
    // Loose things in the way of a vehicle someone else drives: this game's copy of it passes through them. It arrives
    // in steps (a server ticks slowly), and a body it landed in was thrown across the map or pushed under the ground.
    readonly List<Rigidbody> _passing = new();
    readonly HashSet<IntPtr> _passingNow = new();
    Collider[] _own;
    // (One body has several colliders, and each lookup hands out a new wrapper: told apart by pointer.)
    readonly HashSet<IntPtr> _cargoSeen = new();
    float _cargoAt;
    static readonly Il2CppReferenceArray<Collider> CargoNear = new(64);
    static readonly int PlayerLayer = LayerMask.NameToLayer("Player"), PickUpLayer = LayerMask.NameToLayer("PickUp");

    void Cargo(Vector3 p, Quaternion r)
    {
        if ((p - _fromPos).sqrMagnitude < 1e-10f && Quaternion.Angle(r, _fromRot) < 1e-3f) return;
        if (Time.time >= _cargoAt)
        {
            _cargoAt = Time.time + 0.5f;
            _cargo.Clear();
            _cargoSeen.Clear();
            var driven = Local;
            var ahead = driven ? 0.2f : 1.5f + Mathf.Abs(Speed) * 0.6f;
            var half = new Vector3(HalfW + ahead, Height * 0.5f + 0.9f, HalfL + ahead);
            var n = Physics.OverlapBoxNonAlloc(_fromPos + _fromRot * Vector3.up * half.y, half, CargoNear, _fromRot, ~Core.Creatures, QueryTriggerInteraction.Ignore);
            _passingNow.Clear();
            for (var i = 0; i < n; i++)
            {
                var c = CargoNear[i];
                var rb = c ? c.attachedRigidbody : null;
                if (!rb || rb.transform.IsChildOf(Rig) || !_cargoSeen.Add(rb.Pointer)) continue;
                // (Settled pickups are kinematic: they hung in the air where the deck had been.)
                if (rb.isKinematic && rb.gameObject.layer != PickUpLayer && !rb.GetComponentInChildren<Sons.Gameplay.PickUp>()) continue;
                if (rb.gameObject.layer == PlayerLayer || rb.GetComponentInParent<VailActor>()) continue;
                if (rb.GetComponentInParent<BoltEntity>() is { } e && e.isAttached && !e.isOwner) continue;
                // Resting on the vehicle (or on something that is), not just floating past its side.
                var hits = Physics.RaycastNonAlloc(rb.worldCenterOfMass + Vector3.up * 0.1f, Vector3.down, Hits, 1.6f, Core.Solid, QueryTriggerInteraction.Ignore);
                var mine = false;
                for (var j = 0; j < hits && !mine; j++) mine = Hits[j].collider.transform.IsChildOf(Rig);
                if (mine) _cargo.Add(rb);
                else if (!driven && !rb.isKinematic && (rb.gameObject.layer == PickUpLayer || rb.GetComponentInChildren<Sons.Gameplay.PickUp>(true)))
                {
                    _passingNow.Add(rb.Pointer);
                    Pass(rb, true);
                }
            }
            // Left behind (or it is driven from here now): solid to it again.
            for (var i = _passing.Count - 1; i >= 0; i--)
            {
                var rb = _passing[i];
                if (rb && _passingNow.Contains(rb.Pointer)) continue;
                if (rb) Pass(rb, false, true);
                _passing.RemoveAt(i);
            }
        }
        if (_cargo.Count == 0) return;
        var turn = Quaternion.Euler(0, Mathf.DeltaAngle(Yaw(_fromRot), Yaw(r)), 0);
        foreach (var rb in _cargo)
        {
            if (!rb) continue;
            // (Both the body and its transform: a body the physics is still moving would be put back otherwise.)
            var at = p + turn * (rb.position - _fromPos);
            var rot = turn * rb.rotation;
            rb.position = at;
            rb.rotation = rot;
            rb.transform.SetPositionAndRotation(at, rot);
        }
    }

    void Pass(Rigidbody rb, bool through, bool listed = false)
    {
        if (through)
        {
            foreach (var o in _passing) if (o && o.Pointer == rb.Pointer) return;
            _passing.Add(rb);
        }
        if (_own == null || _own.Length == 0 || !_own[0]) _own = Rig.GetComponentsInChildren<Collider>(true);
        foreach (var theirs in rb.GetComponentsInChildren<Collider>(true))
        {
            if (!theirs || theirs.isTrigger) continue;
            foreach (var mine in _own) if (mine && !mine.isTrigger) Physics.IgnoreCollision(mine, theirs, through);
        }
    }

    // Standing on its deck or its bed (not in a seat): where this frame's step takes a point with it.
    public bool Carries(Vector3 feet, out Vector3 carried)
    {
        carried = feet;
        if (!Rig || MovedFrame != Time.frameCount) return false;
        var n = Physics.RaycastNonAlloc(feet + Vector3.up * 0.4f, Vector3.down, Hits, 1.5f, Core.Solid, QueryTriggerInteraction.Ignore);
        var best = float.MaxValue;
        var mine = false;
        for (var i = 0; i < n; i++)
        {
            var h = Hits[i];
            if (h.distance >= best) continue;
            best = h.distance;
            mine = h.collider.transform.IsChildOf(Rig);
        }
        if (!mine) return false;
        // Taken along with how the hull moved and turned on the map. Its rocking on the swell is left to their own feet:
        // following every tilt made them creep across the deck.
        var turned = Quaternion.Euler(0, Mathf.DeltaAngle(Yaw(_fromRot), Yaw(Rig.rotation)), 0);
        var from = new Vector3(_fromPos.x, 0, _fromPos.z);
        var to = new Vector3(Rig.position.x, 0, Rig.position.z);
        var flat = to + turned * (new Vector3(feet.x, 0, feet.z) - from);
        carried = new Vector3(flat.x, feet.y + (Rig.position.y - _fromPos.y), flat.z);
        return true;
    }

    // ---------------------------------------------------------------- towing

    // A trailer follows the hitch of whatever pulls it, swinging behind like a real one.
    public void Trail(Vehicle tower, float dt)
    {
        if (!Rig || !tower.Rig) return;
        var hitch = tower.Pos - tower.Forward * (tower.HalfL + 0.5f);
        var d = Core.Flat(hitch - Pos);
        if (d.sqrMagnitude < 1e-4f) return;
        var dir = d.normalized;
        var next = hitch - dir * (HalfL + 0.3f);
        next.y = Pos.y;
        _yaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg + (TowEnd < 0 ? 180 : 0);
        Place(Rig.position, next, _yaw, dt);
        Tell();
    }

    void Tell()
    {
        if (!Net.Online || Time.time - _sentAt < 0.08f || !(Time.time - _sentAt > 1 || (_sentPos - Rig.position).sqrMagnitude > 0.0004f || Quaternion.Angle(_sentRot, Rig.rotation) > 0.2f)) return;
        _sentAt = Time.time;
        _sentPos = Rig.position;
        _sentRot = Rig.rotation;
        Net.Pose(this);
    }

    Vector3 Corner(Vector3 p, float from)
    {
        p.y = Ground(p, from, out var y) ? y : Core.TerrainY(p);
        return p;
    }

    // Wheels and tracks stop at deep water (unless already in it: then every way out is open).
    bool Drowns(Vector3 pos, Vector3 next)
    {
        if (S.Water) return false;
        var depth = Core.WaterDepth(next, out _);
        if (depth <= S.Wade || depth <= Core.WaterDepth(pos, out _)) return false;
        LastBlock = "water";
        return true;
    }

    // The game left many of these wedged into rocks, bushes and each other. Whatever a hull was already touching where
    // it was found does not stop it until it is clear of the spot: otherwise it could not leave.
    void Embedded()
    {
        _wedged.Clear();
        _wedgedAt = Pos;
        var half = new Vector3(HalfW + 0.3f, Mathf.Clamp((Height - 0.55f) * 0.45f, 0.25f, 1.4f), HalfL + 0.3f);
        foreach (var c in Physics.OverlapBox(Pos + Vector3.up * (Lift + half.y), half, Rot, Core.Solid, QueryTriggerInteraction.Ignore))
            if (c && !c.transform.IsChildOf(Rig) && c.gameObject.layer != Core.TerrainLayer) _wedged.Add(c.Pointer);
    }

    // Scenery the game laid ON the vehicle (a mossy rock on an excavator's arm) would hang in the air once it drives
    // off: anything small whose only support is the vehicle is put away, and comes back when the world is left.
    public readonly List<GameObject> PutAway = new();

    void Resting()
    {
        if (S.Water) return;
        var half = new Vector3(HalfW + 1.5f, 4, HalfL + 5);
        foreach (var c in Physics.OverlapBox(Pos + Vector3.up * 4.6f, half, Rot, Core.Solid, QueryTriggerInteraction.Ignore))
        {
            if (!c || c.transform.IsChildOf(Rig) || c.gameObject.layer == Core.TerrainLayer || c.attachedRigidbody) continue;
            var b = c.bounds;
            if (b.size.magnitude > 4 || b.min.y < Pos.y + 0.9f) continue;
            // What is right under it: the vehicle, or the world?
            var n = Physics.RaycastNonAlloc(b.center, Vector3.down, Hits, b.extents.y + 1.2f, Core.Solid, QueryTriggerInteraction.Ignore);
            var best = float.MaxValue;
            var mine = false;
            for (var i = 0; i < n; i++)
            {
                var h = Hits[i];
                if (h.collider == c || h.distance >= best) continue;
                best = h.distance;
                mine = h.collider.transform.IsChildOf(Rig);
            }
            if (!mine) continue;
            var lod = c.GetComponentInParent<LODGroup>();
            var go = lod && lod.transform.GetComponentsInChildren<Collider>(true).Length <= 3 ? lod.gameObject : c.gameObject;
            if (!go.activeSelf) continue;
            go.SetActive(false);
            PutAway.Add(go);
            Core.Log($"{S.Label}: put away {go.name}, which was lying on it");
        }
    }

    // How far above its own bottom the hull meets things: just over the ground or the waterline (a keel is below both).
    float Lift => !S.Water ? 0.55f : Afloat ? 0.3f - _line : 0.55f + S.Keel;

    // Something solid right ahead of where it is going. Creatures in the way are run down, not a wall.
    bool Blocked(Vector3 next, float yaw, Vector3 dir)
    {
        if (_wedged.Count > 0 && (next - _wedgedAt).sqrMagnitude > (HalfL * 2 + 3) * (HalfL * 2 + 3)) _wedged.Clear();
        var rot = Quaternion.Euler(0, yaw, 0);
        var fwd = rot * Vector3.forward;
        var along = Mathf.Abs(Vector3.Dot(dir, fwd));
        var reach = along * HalfL + (1 - along) * HalfW;
        var lift = Lift;
        var half = new Vector3((along * HalfW + (1 - along) * HalfL) * 0.8f, Mathf.Clamp((Height - lift) * 0.45f, 0.25f, 1.4f), 0.2f);
        var center = next + Vector3.up * (lift + half.y) + dir * (reach + 0.2f);
        var n = Physics.OverlapBoxNonAlloc(center, half, Near, Quaternion.LookRotation(dir), Core.Solid | Core.Creatures, QueryTriggerInteraction.Ignore);
        var blocked = false;
        for (var i = 0; i < n; i++)
        {
            var c = Near[i];
            if (!c || c.transform.IsChildOf(Rig) || c.gameObject.layer == Core.TerrainLayer || _wedged.Contains(c.Pointer) || Fixed(c)) continue;
            if (((1 << c.gameObject.layer) & Core.Creatures) != 0)
            {
                var actor = c.GetComponentInParent<VailActor>();
                if (actor && !Core.Held.Contains(actor.Pointer)) Ram(actor, dir);
                continue;
            }
            if (S.Tracks && Fx.TreeOf(c) is { } tree) { Garage.Fell(tree.position, dir); continue; }
            // What it tows (or what tows it) is part of the same train.
            if (Tow != null && Tow.Rig && c.transform.IsChildOf(Tow.Rig) || Tower != null && Tower.Rig && c.transform.IsChildOf(Tower.Rig)) continue;
            // Loose things (cut brush, logs, crates) are pushed along, not a wall.
            if (c.attachedRigidbody && !c.attachedRigidbody.isKinematic) continue;
            // Players (and the loose parts of their bodies) are shoved aside by the hull itself, never a wall.
            if (Core.IsPlayer(c.transform) || c.name.EndsWith("ArmCollision") || c.name.EndsWith("LegCollision") || c.transform.root.name.Contains("Player")) continue;
            blocked = true;
            LastBlock = c.name;
        }
        return blocked;
    }

    void Ram(VailActor actor, Vector3 dir)
    {
        var v = Mathf.Abs(Speed) + Push.magnitude;
        if (v < 2 || _rammed.TryGetValue(actor.Pointer, out var at) && Time.time - at < 0.8f) return;
        _rammed[actor.Pointer] = Time.time;
        if (_rammed.Count > 32) _rammed.Clear();
        Garage.Hurt(actor, v * (S.Tracks ? 14 : 7), dir);
        Speed *= 0.85f;
    }

    // Heard from whoever moves it.
    public void Heard(Vector3 pos, Quaternion rot, float speed, float fuel, float a0, float a1, float a2)
    {
        _netPos = pos;
        _netRot = rot;
        _netAt = Time.time;
        Speed = speed;
        Fuel = fuel;
        Aux[0] = a0;
        Aux[1] = a1;
        Aux[2] = a2;
    }

    public void Follow(float dt)
    {
        if (!Rig || Time.time - _netAt > 1.5f) return;
        var k = Mathf.Min(1, 14 * dt);
        var p = Vector3.Lerp(Rig.position, _netPos, k);
        // A big jump (it was parked far away, or just adopted): no slide across the map.
        if ((Rig.position - _netPos).sqrMagnitude > 100) p = _netPos;
        Move(p, Quaternion.Slerp(Rig.rotation, _netRot, k));
        _up = Rig.up;
        var yaw = Yaw(Rig.rotation);
        // Seen from another machine: the helm is over as far as the hull is turning.
        if (S.Turn > 0 && dt > 0) Steer = Mathf.MoveTowards(Steer, Mathf.Clamp(Mathf.DeltaAngle(_yaw, yaw) / dt / S.Turn * (Speed < 0 ? -1 : 1), -1, 1), 4 * dt);
        _yaw = yaw;
        Pos = p;
        Arm?.Apply();
    }

    public string Describe() => $"{S.Label} {Id} pos={Pos} fuel={Fuel:0.00} speed={Speed:0.0} afloat={Afloat} seats=[{string.Join(",", Seats)}] adopted={Adopted} block={LastBlock}";
}
