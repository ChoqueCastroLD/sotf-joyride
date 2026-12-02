using Sons.Animation;
using Sons.Gameplay;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Joyride;

// What the driver's hands hold: the excavator's two levers, the yacht's wheel, the tiller of a boat's outboard.
// The game's own arm IK (the one its golf cart uses) takes each hand to a grip that rides the vehicle, on every
// machine, for whoever sits in the driver's seat. The boats get the game's outboard motor on the transom, and it
// swings with the helm.
public sealed class Helm
{
    readonly Vehicle _v;
    Transform _root, _left, _right, _elbowL, _elbowR, _motor;
    IkTargetsController _ik;
    ulong _driver;
    float _swing;
    static Mesh _engineMesh, _propMesh;
    static Material _engineMat;
    static Vector3 _propAt;
    static Quaternion _propRot = Quaternion.identity;
    Transform _prop;
    float _spin;
    static bool _engineSearched;

    public Helm(Vehicle v)
    {
        _v = v;
        _root = new GameObject("JoyrideHelm").transform;
        _root.SetParent(v.Rig, false);
        _left = Grip("Left");
        _right = Grip("Right");
        _elbowL = Grip("ElbowLeft");
        _elbowR = Grip("ElbowRight");
        if (v.S.Kind == Kind.OldBoat) Outboard(v.Motor != 0);
        if (v.S.Kind == Kind.Yacht) Wheels();
        Place();
    }

    Transform Grip(string name)
    {
        var t = new GameObject("Joyride" + name).transform;
        t.SetParent(_root, false);
        return t;
    }

    // The outboard a certain cannibal swings around is a real model in the game. A boat shows one only once a motor is
    // fitted to it.
    public void Outboard(bool on)
    {
        if (!on)
        {
            if (_motor) Object.Destroy(_motor.gameObject);
            _motor = null;
            _prop = null;
            RebuildPanel();
            return;
        }
        if (_motor) return;
        var body = EngineModel(null, out _prop);
        if (!body) return;
        _motor = new GameObject("JoyrideOutboard").transform;
        _motor.SetParent(_v.Rig, false);
        _motor.localPosition = MotorAt;
        body.SetParent(_motor, false);
        body.localPosition = MotorOffset;
        body.localRotation = Quaternion.Euler(MotorTilt);
        RebuildPanel();
    }

    // The game's motor, body and propeller, as a model of its own (null when the game has none loaded).
    public static Transform EngineModel(Transform parent, out Transform prop)
    {
        prop = null;
        if (!_engineSearched)
        {
            _engineSearched = true;
            try
            {
                foreach (var e in Resources.FindObjectsOfTypeAll<BoatEngine>())
                {
                    if (!e) continue;
                    Transform engine = null, leg = null;
                    foreach (var mf in e.GetComponentsInChildren<MeshFilter>(true))
                    {
                        if (!mf.sharedMesh) continue;
                        if (mf.name == "BoatEngine") { _engineMesh = mf.sharedMesh; _engineMat = mf.GetComponent<MeshRenderer>()?.sharedMaterial; engine = mf.transform; }
                        else if (mf.name == "boatEnginePropellor") { _propMesh = mf.sharedMesh; leg = mf.transform; }
                    }
                    // Where the propeller sits on the leg, as the game's own model has it.
                    if (engine && leg) { _propAt = engine.InverseTransformPoint(leg.position); _propRot = Quaternion.Inverse(engine.rotation) * leg.rotation; }
                    if (_engineMesh) break;
                }
            }
            catch (Exception e) { Core.Err(e); }
        }
        if (!_engineMesh || !_engineMat) return null;
        var root = new GameObject("JoyrideMotorModel").transform;
        if (parent) root.SetParent(parent, false);
        var body = new GameObject("Engine");
        body.transform.SetParent(root, false);
        body.AddComponent<MeshFilter>().sharedMesh = _engineMesh;
        body.AddComponent<MeshRenderer>().sharedMaterial = _engineMat;
        if (!_propMesh) return root;
        prop = new GameObject("Propeller").transform;
        prop.SetParent(body.transform, false);
        prop.localPosition = _propAt;
        prop.localRotation = _propRot;
        prop.gameObject.AddComponent<MeshFilter>().sharedMesh = _propMesh;
        prop.gameObject.AddComponent<MeshRenderer>().sharedMaterial = _engineMat;
        return root;
    }

    // ---------------------------------------------------------------- the yacht's wheels

    // The yacht's two wheels are one fused piece of its model, which cannot turn. It is hidden, and two wheels of our own
    // stand in its place: rim, spokes and hub, turning together with the helm.
    Transform _wheelL, _wheelR;
    Renderer _fused;
    float _nextFused, _wheelTurn;
    static Mesh _wheelMesh;
    static Material _wheelMat;
    public static Vector3 WheelsAt = new(1.78f, 5.88f, -7.6f);
    public static float WheelRadius = 0.44f, WheelSweep = 75, HandSweep = 18;

    void Wheels()
    {
        _wheelMesh ??= WheelMesh();
        _wheelL = Wheel(-1);
        _wheelR = Wheel(1);
        HideFused();
    }

    Transform Wheel(int side)
    {
        var go = new GameObject("JoyrideWheel");
        go.transform.SetParent(_v.Rig, false);
        go.transform.localPosition = new Vector3(WheelsAt.x * side, WheelsAt.y, WheelsAt.z);
        go.AddComponent<MeshFilter>().sharedMesh = _wheelMesh;
        var r = go.AddComponent<MeshRenderer>();
        r.enabled = false;
        return go.transform;
    }

    // The fused wheels come and go with the streamed model: found again when it returns, and our own shown only then.
    void HideFused()
    {
        _nextFused = Time.time + 1;
        if (_fused) return;
        var show = false;
        foreach (var r in _v.Prop.GetComponentsInChildren<MeshRenderer>(true))
        {
            if (r.name != "SteeringWheel") continue;
            _fused = r;
            if (!_wheelMat)
            {
                // Its own metal, without the texture laid out for the old shape.
                _wheelMat = new Material(r.sharedMaterial) { name = "JoyrideWheel" };
                if (_wheelMat.HasProperty("_BaseColorMap")) _wheelMat.SetTexture("_BaseColorMap", null);
                if (_wheelMat.HasProperty("_BaseColor")) _wheelMat.SetColor("_BaseColor", new Color(0.09f, 0.09f, 0.1f));
                if (_wheelMat.HasProperty("_Metallic")) _wheelMat.SetFloat("_Metallic", 0.85f);
                if (_wheelMat.HasProperty("_Smoothness")) _wheelMat.SetFloat("_Smoothness", 0.55f);
            }
            r.enabled = false;
            show = true;
            break;
        }
        foreach (var w in new[] { _wheelL, _wheelR })
        {
            if (!w) continue;
            var mr = w.GetComponent<MeshRenderer>();
            if (_wheelMat) mr.sharedMaterial = _wheelMat;
            mr.enabled = show || _fused;
        }
    }

    // A ship's wheel lying in the XY plane: a round rim, eight spokes and a hub.
    static Mesh WheelMesh()
    {
        var v = new List<Vector3>();
        var t = new List<int>();
        const int ring = 40, tube = 8;
        const float minor = 0.018f;
        for (var i = 0; i <= ring; i++)
        {
            var a = i * Mathf.PI * 2 / ring;
            var center = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0);
            for (var j = 0; j <= tube; j++)
            {
                var b = j * Mathf.PI * 2 / tube;
                v.Add(center * (1 + Mathf.Cos(b) * minor / 1f * 1f) * 1f + Vector3.forward * (Mathf.Sin(b) * minor));
            }
        }
        // (The rim is built at radius 1 and the whole wheel is scaled by its real radius below; the tube keeps its thickness.)
        for (var i = 0; i < v.Count; i++)
        {
            var p = v[i];
            var flat = new Vector2(p.x, p.y);
            var r = flat.magnitude;
            var dir = flat / Mathf.Max(r, 1e-5f);
            var off = r - 1;
            v[i] = new Vector3(dir.x * (WheelRadius + off), dir.y * (WheelRadius + off), p.z);
        }
        for (var i = 0; i < ring; i++)
            for (var j = 0; j < tube; j++)
            {
                int a = i * (tube + 1) + j, b = a + tube + 1;
                t.Add(a); t.Add(b); t.Add(a + 1);
                t.Add(a + 1); t.Add(b); t.Add(b + 1);
            }
        void Box(Vector3 from, Vector3 to, float half)
        {
            var axis = (to - from).normalized;
            var side = Vector3.Cross(axis, Vector3.forward).normalized * half;
            var deep = Vector3.forward * half;
            var s = v.Count;
            foreach (var end in new[] { from, to })
            {
                v.Add(end - side - deep); v.Add(end + side - deep); v.Add(end + side + deep); v.Add(end - side + deep);
            }
            int[] quads = { 0, 1, 5, 4, 1, 2, 6, 5, 2, 3, 7, 6, 3, 0, 4, 7, 0, 3, 2, 1, 4, 5, 6, 7 };
            for (var q = 0; q < quads.Length; q += 4)
            {
                t.Add(s + quads[q]); t.Add(s + quads[q + 1]); t.Add(s + quads[q + 2]);
                t.Add(s + quads[q]); t.Add(s + quads[q + 2]); t.Add(s + quads[q + 3]);
                // Both faces, so no spoke shows a hole from behind.
                t.Add(s + quads[q + 2]); t.Add(s + quads[q + 1]); t.Add(s + quads[q]);
                t.Add(s + quads[q + 3]); t.Add(s + quads[q + 2]); t.Add(s + quads[q]);
            }
        }
        for (var k = 0; k < 8; k++)
        {
            var a = k * Mathf.PI / 4;
            var dir = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0);
            Box(dir * 0.04f, dir * WheelRadius, 0.011f);
        }
        Box(new Vector3(0, 0, -0.035f), new Vector3(0, 0, 0.035f), 0.05f);
        var m = new Mesh { name = "JoyrideWheel" };
        m.SetVertices(v.ToArray());
        m.SetTriangles(t.ToArray(), 0);
        m.RecalculateNormals();
        m.RecalculateBounds();
        return m;
    }

    // Tuned against the models (public so a test can nudge them).
    public static Vector3 MotorOffset = new(0, -0.62f, 0), MotorTilt = new(0, 180, 0);
    Vector3 MotorAt => new(0, _v.Height * 0.95f, -_v.HalfL - 0.02f);

    // Where the grips are, in the driver's own frame (feet at the origin, facing +Z).
    void Place()
    {
        var steer = _v.Steer;
        switch (_v.S.Kind)
        {
            case Kind.Excavator:
                // A lever at each knee; they tip with what the driver does.
                var push = Mathf.Clamp(_v.Speed / Mathf.Max(0.1f, _v.S.Speed), -1, 1) * 0.05f;
                _left.localPosition = ExLeft + new Vector3(0, 0, push + steer * 0.04f);
                _right.localPosition = ExRight + new Vector3(0, 0, push - steer * 0.04f);
                _elbowL.localPosition = new Vector3(-0.55f, 0.75f, -0.1f);
                _elbowR.localPosition = new Vector3(0.55f, 0.75f, -0.1f);
                break;
            case Kind.Yacht:
                // Both hands on the rim of the wheel in front: the wheels turn, and the hands go round with them.
                _wheelTurn = Mathf.Lerp(_wheelTurn, -steer * WheelSweep, Mathf.Min(1, 6 * Time.deltaTime));
                var turn = Quaternion.AngleAxis(_wheelTurn, Vector3.forward);
                if (_wheelL) _wheelL.localRotation = turn;
                if (_wheelR) _wheelR.localRotation = turn;
                // (Only as far as an arm reaches: past that the rim slides through the hands, as it does at a real wheel.)
                var reach = Quaternion.AngleAxis(Mathf.Clamp(_wheelTurn, -HandSweep, HandSweep), Vector3.forward);
                _left.localPosition = WheelAt + reach * new Vector3(-WheelGrip, 0.1f, 0);
                _right.localPosition = WheelAt + reach * new Vector3(WheelGrip, 0.1f, 0);
                _elbowL.localPosition = new Vector3(-0.5f, 1.05f, -0.1f);
                _elbowR.localPosition = new Vector3(0.5f, 1.05f, -0.1f);
                break;
            case Kind.OldBoat:
                // The right hand on the tiller behind, the left on the gunwale.
                _swing = Mathf.Lerp(_swing, -steer * 28, Mathf.Min(1, 8 * Time.deltaTime));
                if (_motor) _motor.localRotation = Quaternion.Euler(0, _swing, 0);
                if (_prop && Mathf.Abs(_v.Speed) > 0.05f)
                {
                    // The propeller turns with the throttle.
                    _spin = Mathf.Repeat(_spin + _v.Speed * 260 * Time.deltaTime, 360);
                    _prop.localRotation = _propRot * Quaternion.Euler(0, 0, _spin);
                }
                var seat = _v.S.Seats[0];
                var seatLocal = new Vector3(seat.x * _v.HalfW, seat.y * _v.Height, seat.z * _v.HalfL);
                var tiller = MotorAt + Quaternion.Euler(0, _swing, 0) * TillerAt - seatLocal;
                _right.localPosition = tiller;
                _left.localPosition = new Vector3(-_v.HalfW * 0.85f, _v.Height * 0.95f - seatLocal.y, 0.25f);
                _elbowR.localPosition = new Vector3(0.6f, 0.5f, -0.5f);
                _elbowL.localPosition = new Vector3(-0.6f, 0.5f, -0.2f);
                break;
        }
    }

    public static Vector3 ExLeft = new(-0.56f, 0.74f, 0.9f), ExRight = new(0.52f, 0.74f, 0.72f);
    public static Vector3 WheelAt = new(0, 0.86f, 0.45f), TillerAt = new(0.12f, 0.12f, 0.55f);
    public static float WheelGrip = 0.3f;

    // Every frame while someone drives (cheap: a handful of local positions).
    // ---------------------------------------------------------------- the screens

    Panel _panel;
    Vector3 _aux;
    float _auxAt = -10;
    // Where the screens sit (tuned against the models): the cab monitor in the driver's frame, the tiller gauge on the motor.
    public static Vector3 CabPanelAt = new(0.3f, 1.06f, 0.62f), CabEye = new(0, 1.2f, 0.1f);
    public static Vector2 CabPanelSize = new(0.22f, 0.11f), BoatPanelSize = new(0.12f, 0.05f);
    public static Vector3 BoatPanelAt = new(0.12f, 0.2f, 0.32f), BoatPanelTilt = new(65, 0, 0);

    public void RebuildPanel()
    {
        _panel?.Destroy();
        _panel = null;
    }

    void Screens()
    {
        if (_panel != null && !_panel.Transform) _panel = null;
        if (_panel == null)
        {
            if (_v.S.Kind == Kind.Excavator)
            {
                var cab = _v.Arm?.Cab;
                if (!cab) return;
                var seat = _v.Arm.SeatPos;
                var rot = _v.Arm.SeatRot;
                var at = seat + rot * CabPanelAt;
                var eye = seat + rot * CabEye;
                var face = Quaternion.LookRotation(at - eye, rot * Vector3.up);
                var ls = cab.lossyScale;
                _panel = new Panel(_v, cab, cab.InverseTransformPoint(at), Quaternion.Inverse(cab.rotation) * face,
                    new Vector2(CabPanelSize.x / Mathf.Abs(ls.x), CabPanelSize.y / Mathf.Abs(ls.y)), 128, 64);
            }
            else if (_motor)
                _panel = new Panel(_v, _motor, BoatPanelAt, Quaternion.Euler(BoatPanelTilt), BoatPanelSize, 96, 40);
            else return;
        }
        // The arm is being worked (seen here, whoever works it): the screen shows it.
        var a = new Vector3(_v.Aux[0], _v.Aux[1], _v.Aux[2]);
        if ((a - _aux).sqrMagnitude > 0.01f) { _aux = a; _auxAt = Time.time; }
        var local = Rider.Driving(_v);
        var arm = local ? Rider.ArmMode : Time.time - _auxAt < 2;
        _panel.Tick(_v.Seats[0] != 0 && _v.Fuel >= 0, arm);
    }

    public void Tick()
    {
        if (!_root) return;
        Screens();
        if (_wheelL && Time.time >= _nextFused) HideFused();
        // (A boat under way with nobody at the tiller still turns its propeller.)
        if (_driver == 0) { if (_prop && Mathf.Abs(_v.Speed) > 0.05f || _wheelL && Mathf.Abs(_wheelTurn) > 0.5f) Place(); return; }
        _root.SetPositionAndRotation(_v.SeatPos(0), _v.SeatRot(0));
        Place();
        // The game drops arm IK when it likes (putting an item away, a hit, a pose change): taken back twice a second.
        if (Time.time < _nextCheck || !_ik) return;
        _nextCheck = Time.time + 0.5f;
        try
        {
            var left = _ik._leftHandIKOperation;
            var right = _ik._rightHandIKOperation;
            if (_wantLeft && !Holds(left, _left)) Hold(false);
            if (!Holds(right, _right)) Hold(true);
        }
        catch (Exception e) { Core.Err(e); }
    }

    // (Pointers, not ==: two wrappers of the same game object are not equal.)
    static bool Holds(IkTargetsController.IkOperation op, Transform grip)
    {
        if (op == null || !op._running) return false;
        var to = op._relativeTo;
        return to && to.Pointer == grip.Pointer;
    }

    // One hand to its grip, and kept there as the grip moves.
    void Hold(bool right)
    {
        var grip = right ? _right : _left;
        _ik.BeginHandIK(0, 0.3f, Vector3.zero, Quaternion.identity, right, true, 1, grip);
        if (right) _ik.SetRightElbowTarget(_elbowR);
        else _ik.SetLeftElbowTarget(_elbowL);
    }

    float _nextCheck;
    bool _wantLeft;

    // The driver's seat changed hands: let go of the old driver's arms, take the new one's.
    public void Driver(ulong who)
    {
        if (who == Vehicle.Kelvin || who == Vehicle.Virginia) who = 0;
        if (who == _driver) return;
        Release();
        _driver = who;
        if (who == 0 || !_root) return;
        var t = Core.PlayerById(who);
        if (!t) { _driver = 0; return; }
        try
        {
            IkTargetsController ik = null;
            if (!IkTargetsController.TryFindFor(t.gameObject, ref ik) || !ik) ik = t.GetComponentInChildren<IkTargetsController>(true);
            if (!ik) { Core.Log("no arm IK on this player"); return; }
            _ik = ik;
            _root.SetPositionAndRotation(_v.SeatPos(0), _v.SeatRot(0));
            Place();
            _wantLeft = _v.S.Kind != Kind.OldBoat || LeftOnBoat;
            if (_wantLeft) Hold(false);
            Hold(true);
            _nextCheck = Time.time + 1;
        }
        catch (Exception e) { Core.Err(e); }
    }

    public static bool LeftOnBoat;

    public void Destroy()
    {
        Release();
        _panel?.Destroy();
        _panel = null;
    }

    public void Release()
    {
        _driver = 0;
        if (!_ik) { _ik = null; return; }
        try { _ik.StopHandIK(true, true); }
        catch (Exception e) { Core.Err(e); }
        _ik = null;
    }
}
