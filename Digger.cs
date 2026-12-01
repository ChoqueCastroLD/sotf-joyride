using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Sons.Ai.Vail;
using UnityEngine;

namespace Joyride;

// The excavator's arm. The game's model is already in pieces (tracks, house, boom, arm), so the house swings on the
// tracks, the boom lifts and the arm curls. The bucket at the end knocks trees down, hits creatures, and a creature it
// closes on is carried until it opens. Aux of the vehicle: swing, boom, arm, in degrees (sent to everyone with its pose).
public sealed class Digger
{
    const float BoomMin = -32, BoomMax = 22, ArmMin = -45, ArmMax = 50;

    readonly Vehicle _v;
    Transform _bottom, _main, _boom, _arm, _cab;
    readonly List<(Transform t, Vector3 p, Quaternion q)> _house = new();
    Vector3 _pivot, _tip, _seat;
    Quaternion _boom0, _arm0;
    float _a0 = float.NaN, _a1, _a2, _nextFind, _nextBite, _nextDrop;

    // A hydraulic ram: hinged at its foot, it keeps pointing at the spot on the piece it pushes.
    sealed class Ram
    {
        public Transform T, Onto;
        public Quaternion Rest;
        public Vector3 Along, Spot;
    }

    readonly List<Ram> _rams = new();
    public static bool Rams = true;
    // When the arm last moved (the engine note rises under the load).
    public float WorkedAt = -10;

    void AddRam(Transform foot, Transform onto)
    {
        if (!foot || !onto) return;
        // The far end of the ram (cylinder and rod together), in its own space.
        var any = false;
        var min = Vector3.positiveInfinity;
        var max = Vector3.negativeInfinity;
        foreach (var mf in foot.GetComponentsInChildren<MeshFilter>(true))
        {
            if (!mf.sharedMesh || !mf.name.EndsWith("LOD0")) continue;
            var b = mf.sharedMesh.bounds;
            for (var i = 0; i < 8; i++)
            {
                var p = foot.InverseTransformPoint(mf.transform.TransformPoint(b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1))));
                min = Vector3.Min(min, p);
                max = Vector3.Max(max, p);
            }
            any = true;
        }
        if (!any) return;
        var c = (min + max) * 0.5f;
        var e = (max - min) * 0.5f;
        var far = Vector3.zero;
        var best = 0f;
        for (var axis = 0; axis < 3; axis++)
            foreach (var sign in new[] { -1f, 1f })
            {
                var p = c;
                p[axis] += e[axis] * sign;
                if (p.sqrMagnitude > best) { best = p.sqrMagnitude; far = p; }
            }
        if (best < 0.01f) return;
        _rams.Add(new Ram { T = foot, Onto = onto, Rest = foot.localRotation, Along = far.normalized, Spot = onto.InverseTransformPoint(foot.TransformPoint(far)) });
    }

    static readonly Il2CppReferenceArray<Collider> Near = new(24);

    public Digger(Vehicle v)
    {
        _v = v;
        Find();
    }

    public bool Ready => _arm && _main && _boom;
    public Transform Cab => _cab;
    public Vector3 Tip => _arm ? _arm.TransformPoint(_tip) : _v.Pos;
    // From the middle of the cab floor to the seat at its back (tuned against the model).
    public static Vector3 CabNudge = new(0.05f, -0.3f, -0.36f);
    public Vector3 SeatPos => _cab.TransformPoint(_seat) + SeatRot * CabNudge;
    public Quaternion SeatRot => _v.Rot * Quaternion.Euler(0, _v.Aux[0], 0);

    // The pieces, by name (they come and go with the streamed model).
    void Find()
    {
        _nextFind = Time.time + 1;
        _house.Clear();
        _rams.Clear();
        Transform boomRam = null, armRam = null;
        _bottom = _main = _boom = _arm = _cab = null;
        foreach (var t in _v.Prop.GetComponentsInChildren<Transform>(true))
        {
            var n = t.name;
            if (!n.EndsWith("LOD0")) continue;
            if (n.Contains("BoomPistonBaseMesh")) boomRam = t;
            else if (n.Contains("ArmPistonBaseMesh")) armRam = t;
            else if (n.Contains("PistonMesh")) continue;
            else if (n.Contains("MainExcavatorMesh")) _main = t;
            else if (n.Contains("BoomMesh")) _boom = t;
            else if (n.Contains("ArmMesh")) _arm = t;
            else if (n.Contains("IndoorMesh")) _cab = t;
            else if (n.Contains("BottomAMeshLOD0")) _bottom = t;
        }
        if (!Ready || !_bottom) { _arm = null; return; }
        // Everything on the tracks except the tracks themselves turns with the house.
        for (var i = 0; i < _bottom.childCount; i++)
        {
            var c = _bottom.GetChild(i);
            if (c.name.Contains("Bottom")) continue;
            _house.Add((c, c.localPosition, c.localRotation));
        }
        _pivot = _main.localPosition;
        _boom0 = _boom.localRotation;
        _arm0 = _arm.localRotation;
        // The bucket is the end of the arm mesh farthest from its hinge.
        if (_arm.GetComponent<MeshFilter>() is { } mf && mf.sharedMesh)
        {
            var b = mf.sharedMesh.bounds;
            var best = 0f;
            for (var axis = 0; axis < 3; axis++)
                foreach (var sign in new[] { -1f, 1f })
                {
                    var p = b.center;
                    p[axis] += b.extents[axis] * sign;
                    if (p.sqrMagnitude > best) { best = p.sqrMagnitude; _tip = p; }
                }
        }
        if (_cab && _cab.GetComponent<MeshFilter>() is { } cf && cf.sharedMesh)
        {
            var b = cf.sharedMesh.bounds;
            _seat = b.center - Vector3.up * (b.extents.y * 0.8f);
        }
        if (Rams)
        {
            AddRam(boomRam, _boom);
            AddRam(armRam, _arm);
        }
        _a0 = float.NaN;
        _v.Refresh();
    }

    // Poses the pieces from the three angles.
    public void Apply()
    {
        if (!Ready)
        {
            if (Time.time >= _nextFind && _v.Loaded) Find();
            if (!Ready) return;
        }
        var a = _v.Aux;
        if (a[0] == _a0 && a[1] == _a1 && a[2] == _a2) return;
        _a0 = a[0];
        _a1 = a[1];
        _a2 = a[2];
        var r = Quaternion.AngleAxis(a[0], Vector3.up);
        foreach (var (t, p, q) in _house)
        {
            if (!t) continue;
            t.localPosition = _pivot + r * (p - _pivot);
            t.localRotation = r * q;
        }
        _boom.localRotation = _boom0 * Quaternion.AngleAxis(a[1], Vector3.right);
        _arm.localRotation = _arm0 * Quaternion.AngleAxis(a[2], Vector3.right);
        foreach (var ram in _rams)
        {
            if (!ram.T || !ram.Onto) continue;
            ram.T.localRotation = ram.Rest;
            var want = ram.Onto.TransformPoint(ram.Spot) - ram.T.position;
            if (want.sqrMagnitude < 0.01f) continue;
            ram.T.rotation = Quaternion.FromToRotation(ram.T.TransformDirection(ram.Along), want) * ram.T.rotation;
        }
    }

    // The driver's sticks: swing left/right, boom up/down, bucket in (close) / out (open).
    public void Work(float swing, float boom, float curl, float dt)
    {
        if (!Ready || _v.Fuel <= 0) return;
        var a = _v.Aux;
        var busy = Mathf.Abs(swing) > 0.05f || Mathf.Abs(boom) > 0.05f || Mathf.Abs(curl) > 0.05f;
        if (!busy) return;
        WorkedAt = Time.time;
        a[0] = Mathf.Repeat(a[0] + swing * 38 * dt + 180, 360) - 180;
        a[1] = Mathf.Clamp(a[1] + boom * 22 * dt, BoomMin, BoomMax);
        a[2] = Mathf.Clamp(a[2] + curl * 40 * dt, ArmMin, ArmMax);
        _v.Fuel = Mathf.Max(0, _v.Fuel - dt / _v.S.Tank * 0.5f);
        if (curl < -0.5f && Time.time >= _nextDrop) { _nextDrop = Time.time + 0.5f; Net.Drop(_v); }
        if (Time.time < _nextBite) return;
        _nextBite = Time.time + 0.12f;
        Apply();
        var tip = Tip;
        var dir = Core.Flat(tip - _v.Pos).normalized;
        var n = Physics.OverlapSphereNonAlloc(tip, 1.1f, Near, Core.Solid | Core.Creatures, QueryTriggerInteraction.Ignore);
        for (var i = 0; i < n; i++)
        {
            var c = Near[i];
            if (!c || c.transform.IsChildOf(_v.Rig)) continue;
            if (((1 << c.gameObject.layer) & Core.Creatures) != 0)
            {
                var actor = c.GetComponentInParent<VailActor>();
                if (!actor || actor.IsDead() || Core.Held.Contains(actor.Pointer)) continue;
                if (curl > 0.5f) Net.Scoop(_v, actor);
                else Garage.Hurt(actor, 30, dir);
                continue;
            }
            if (Fx.TreeOf(c) is { } tree) { Garage.Fell(tree.position, dir); continue; }
            Fx.Smash(c, tip, dir);
        }
    }
}
