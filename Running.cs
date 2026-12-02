using UnityEngine;
using Object = UnityEngine.Object;

namespace Joyride;

// Running gear that moves. In the game's models the excavator's tracks and the trailer's wheels are one piece with the
// rest, so they cannot turn. Ours go over them: a belt of track shoes that runs round each side of the excavator (each
// side at its own speed, so it shows when it turns on the spot), and wheels on the trailer that roll with the road.
public sealed class Running
{
    readonly Vehicle _v;
    MeshFilter _left, _right;
    readonly List<Transform> _wheels = new();
    float _phaseL, _phaseR, _rolled;
    int _shownL = -1, _shownR = -1;

    // The excavator's track, measured on its model: a loop of two straights and two half circles (rig space).
    public static float TrackX = 1.59f, TrackHalf = 1.865f, TrackY = 0.625f, TrackR = 0.585f, TrackWide = 0.6f, Pitch = 0.16f;
    const int Phases = 6;
    static Mesh[] _belts;
    static Material _steel, _rubber, _rust;

    // The trailer's four wheels (two axles), measured on its model.
    public static float WheelX = 1.02f, WheelY = 0.38f, WheelR = 0.405f, WheelWide = 0.25f;
    public static float[] WheelZ = { 0.55f, 1.325f };
    static Mesh _wheelMesh;

    bool _built;
    float _nextTry;

    public Running(Vehicle v)
    {
        _v = v;
        Build();
    }

    // Needs the vehicle's own model (for its material), which may still be streaming in.
    void Build()
    {
        if (_built || Time.time < _nextTry) return;
        _nextTry = Time.time + 1;
        try
        {
            MeshRenderer src = null;
            foreach (var r in _v.Prop.GetComponentsInChildren<MeshRenderer>(true))
                if (r && r.sharedMaterial && r.sharedMaterial.HasProperty("_BaseColor")) { src = r; break; }
            if (!src) return;
            _built = true;
            if (_v.S.Kind == Kind.Excavator) Tracks(src.sharedMaterial);
            else if (_v.S.Kind == Kind.Trailer) Wheels(src.sharedMaterial);
        }
        catch (Exception e) { Core.Err(e); }
    }

    // The vehicle's own kind of material, stripped of its textures and painted one colour.
    static Material Paint(ref Material m, Material src, Color c, float metal, float smooth)
    {
        if (m) return m;
        m = new Material(src) { name = "JoyrideGear" };
        foreach (var tex in new[] { "_BaseColorMap", "_NormalMap", "_MaskMap", "_DetailMap" }) if (m.HasProperty(tex)) m.SetTexture(tex, null);
        m.SetColor("_BaseColor", c);
        if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metal);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
        Object.DontDestroyOnLoad(m);
        return m;
    }

    // ---------------------------------------------------------------- mesh building

    sealed class Shape
    {
        public readonly List<Vector3> V = new();
        public readonly List<int> T = new();

        // A box from its centre and three half-axes.
        public void Box(Vector3 c, Vector3 x, Vector3 y, Vector3 z)
        {
            var s = V.Count;
            for (var i = 0; i < 8; i++) V.Add(c + ((i & 1) == 0 ? -x : x) + ((i & 2) == 0 ? -y : y) + ((i & 4) == 0 ? -z : z));
            int[] q = { 0, 2, 3, 1, 4, 5, 7, 6, 0, 1, 5, 4, 2, 6, 7, 3, 0, 4, 6, 2, 1, 3, 7, 5 };
            for (var i = 0; i < q.Length; i += 4)
            {
                // Both ways round: seen from any side, whatever way the box was laid out.
                T.Add(s + q[i]); T.Add(s + q[i + 1]); T.Add(s + q[i + 2]);
                T.Add(s + q[i]); T.Add(s + q[i + 2]); T.Add(s + q[i + 3]);
                T.Add(s + q[i + 2]); T.Add(s + q[i + 1]); T.Add(s + q[i]);
                T.Add(s + q[i + 3]); T.Add(s + q[i + 2]); T.Add(s + q[i]);
            }
        }

        public Mesh Bake(string name)
        {
            // Hard edges: every triangle gets its own corners.
            var v = new Vector3[T.Count];
            var t = new int[T.Count];
            for (var i = 0; i < T.Count; i++) { v[i] = V[T[i]]; t[i] = i; }
            var m = new Mesh { name = name };
            if (v.Length > 65000) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            m.SetVertices(v);
            m.SetTriangles(t, 0);
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }
    }

    // A point of the track loop and the way out of it, by distance along it (side view: z forward, y up).
    static void Loop(float s, float grow, out Vector3 p, out Vector3 normal, out Vector3 along)
    {
        var straight = TrackHalf * 2;
        var arc = Mathf.PI * TrackR;
        var total = straight * 2 + arc * 2;
        s = Mathf.Repeat(s, total);
        var r = TrackR + grow;
        if (s < straight)
        {
            // Along the ground, front to back.
            p = new Vector3(0, TrackY - r, TrackHalf - s);
            normal = Vector3.down;
            along = Vector3.back;
        }
        else if (s < straight + arc)
        {
            var a = (s - straight) / TrackR;
            p = new Vector3(0, TrackY - Mathf.Cos(a) * r, -TrackHalf - Mathf.Sin(a) * r);
            normal = new Vector3(0, -Mathf.Cos(a), -Mathf.Sin(a));
            along = new Vector3(0, Mathf.Sin(a), -Mathf.Cos(a));
        }
        else if (s < straight * 2 + arc)
        {
            var d = s - straight - arc;
            p = new Vector3(0, TrackY + r, -TrackHalf + d);
            normal = Vector3.up;
            along = Vector3.forward;
        }
        else
        {
            var a = (s - straight * 2 - arc) / TrackR;
            p = new Vector3(0, TrackY + Mathf.Cos(a) * r, TrackHalf + Mathf.Sin(a) * r);
            normal = new Vector3(0, Mathf.Cos(a), Mathf.Sin(a));
            along = new Vector3(0, -Mathf.Sin(a), Mathf.Cos(a));
        }
    }

    // One side's belt at one step of its travel: a plate and a raised bar for every shoe.
    static Mesh Belt(int phase)
    {
        var shape = new Shape();
        var total = TrackHalf * 4 + Mathf.PI * TrackR * 2;
        var count = Mathf.RoundToInt(total / Pitch);
        var pitch = total / count;
        var half = Vector3.right * (TrackWide * 0.5f);
        for (var i = 0; i < count; i++)
        {
            var s = (i + phase / (float)Phases) * pitch;
            Loop(s, 0.062f, out var p, out var n, out var along);
            shape.Box(p, half, n * 0.012f, along * (pitch * 0.47f));
            Loop(s, 0.085f, out p, out n, out along);
            shape.Box(p, half * 0.97f, n * 0.016f, along * (pitch * 0.13f));
        }
        return shape.Bake("JoyrideBelt" + phase);
    }

    void Tracks(Material src)
    {
        if (_belts == null)
        {
            _belts = new Mesh[Phases];
            for (var i = 0; i < Phases; i++) _belts[i] = Belt(i);
        }
        var steel = Paint(ref _steel, src, new Color(0.085f, 0.08f, 0.075f), 0.7f, 0.3f);
        MeshFilter Side(float x)
        {
            var go = new GameObject("JoyrideTrack");
            go.transform.SetParent(_v.Rig, false);
            go.transform.localPosition = new Vector3(x, 0, 0);
            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = _belts[0];
            go.AddComponent<MeshRenderer>().sharedMaterial = steel;
            return mf;
        }
        _left = Side(-TrackX);
        _right = Side(TrackX);
    }

    // A wheel lying along X: a fat tyre and a rim with five lugs, so its turning shows.
    static Mesh WheelMesh()
    {
        var shape = new Shape();
        const int sides = 20;
        var half = Vector3.right * (WheelWide * 0.5f);
        for (var i = 0; i < sides; i++)
        {
            var a = (i + 0.5f) * Mathf.PI * 2 / sides;
            var n = new Vector3(0, Mathf.Cos(a), Mathf.Sin(a));
            var along = new Vector3(0, -Mathf.Sin(a), Mathf.Cos(a));
            var chord = Mathf.Tan(Mathf.PI / sides) * WheelR;
            // Tyre: a ring of thick slabs. Every other one stands a little proud, as tread.
            shape.Box(n * (WheelR * 0.8f + (i % 2) * 0.006f), half, n * (WheelR * 0.2f), along * chord);
        }
        return shape.Bake("JoyrideTyre");
    }

    static Mesh _rimMesh;

    static Mesh RimMesh()
    {
        var shape = new Shape();
        var half = Vector3.right * (WheelWide * 0.5f + 0.012f);
        const int sides = 12;
        for (var i = 0; i < sides; i++)
        {
            var a = (i + 0.5f) * Mathf.PI * 2 / sides;
            var n = new Vector3(0, Mathf.Cos(a), Mathf.Sin(a));
            var along = new Vector3(0, -Mathf.Sin(a), Mathf.Cos(a));
            shape.Box(n * (WheelR * 0.31f), half, n * (WheelR * 0.31f), along * (Mathf.Tan(Mathf.PI / sides) * WheelR * 0.62f));
        }
        for (var i = 0; i < 5; i++)
        {
            var a = i * Mathf.PI * 2 / 5;
            var n = new Vector3(0, Mathf.Cos(a), Mathf.Sin(a));
            shape.Box(n * (WheelR * 0.33f), half + Vector3.right * 0.012f, Vector3.up * 0.022f, Vector3.forward * 0.022f);
        }
        shape.Box(Vector3.zero, half + Vector3.right * 0.02f, Vector3.up * 0.05f, Vector3.forward * 0.05f);
        return shape.Bake("JoyrideRim");
    }

    void Wheels(Material src)
    {
        _wheelMesh ??= WheelMesh();
        _rimMesh ??= RimMesh();
        var rubber = Paint(ref _rubber, src, new Color(0.03f, 0.03f, 0.03f), 0, 0.15f);
        var rust = Paint(ref _rust, src, new Color(0.2f, 0.1f, 0.06f), 0.5f, 0.2f);
        // (The trailer's nose is turned round to the front of its rig, so its axles are behind the middle.)
        var sign = _v.S.Flip ? -1 : 1;
        foreach (var z in WheelZ)
            foreach (var side in new[] { -1, 1 })
            {
                var go = new GameObject("JoyrideWheel");
                go.transform.SetParent(_v.Rig, false);
                go.transform.localPosition = new Vector3(WheelX * side, WheelY, z * sign);
                go.AddComponent<MeshFilter>().sharedMesh = _wheelMesh;
                go.AddComponent<MeshRenderer>().sharedMaterial = rubber;
                var rim = new GameObject("Rim");
                rim.transform.SetParent(go.transform, false);
                rim.AddComponent<MeshFilter>().sharedMesh = _rimMesh;
                rim.AddComponent<MeshRenderer>().sharedMaterial = rust;
                _wheels.Add(go.transform);
            }
    }

    // After every step of the vehicle: how far it went along its nose and how much it turned.
    public void Moved(float forward, float turnedRad)
    {
        if (!_built) { Build(); if (!_built) return; }
        if (_left)
        {
            // Turning right, the left track runs ahead and the right one back.
            // (Never more than a third of a shoe per frame: faster than that the eye reads the belt as running backwards.)
            var most = Phases * 0.34f;
            _phaseL += Mathf.Clamp((forward + turnedRad * TrackX) / Pitch * Phases, -most, most);
            _phaseR += Mathf.Clamp((forward - turnedRad * TrackX) / Pitch * Phases, -most, most);
            // The ground side of a track runs backwards under the machine: counted down the loop.
            var l = (int)Mathf.Repeat(Mathf.Floor(_phaseL), Phases);
            var r = (int)Mathf.Repeat(Mathf.Floor(_phaseR), Phases);
            if (l != _shownL) { _shownL = l; _left.sharedMesh = _belts[l]; }
            if (r != _shownR) { _shownR = r; _right.sharedMesh = _belts[r]; }
        }
        if (_wheels.Count > 0 && Mathf.Abs(forward) > 1e-5f)
        {
            _rolled = Mathf.Repeat(_rolled + forward / WheelR * Mathf.Rad2Deg, 360);
            var rot = Quaternion.Euler(_rolled, 0, 0);
            foreach (var w in _wheels) if (w) w.localRotation = rot;
        }
    }
}
