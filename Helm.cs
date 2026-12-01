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
        if (v.S.Kind == Kind.OldBoat) Outboard();
        Place();
    }

    Transform Grip(string name)
    {
        var t = new GameObject("Joyride" + name).transform;
        t.SetParent(_root, false);
        return t;
    }

    // The outboard a certain cannibal swings around is a real model in the game: one for each boat.
    void Outboard()
    {
        if (!_engineSearched)
        {
            _engineSearched = true;
            try
            {
                foreach (var e in Resources.FindObjectsOfTypeAll<BoatEngine>())
                {
                    if (!e) continue;
                    Transform engine = null, prop = null;
                    foreach (var mf in e.GetComponentsInChildren<MeshFilter>(true))
                    {
                        if (!mf.sharedMesh) continue;
                        if (mf.name == "BoatEngine") { _engineMesh = mf.sharedMesh; _engineMat = mf.GetComponent<MeshRenderer>()?.sharedMaterial; engine = mf.transform; }
                        else if (mf.name == "boatEnginePropellor") { _propMesh = mf.sharedMesh; prop = mf.transform; }
                    }
                    // Where the propeller sits on the leg, as the game's own model has it.
                    if (engine && prop) { _propAt = engine.InverseTransformPoint(prop.position); _propRot = Quaternion.Inverse(engine.rotation) * prop.rotation; }
                    if (_engineMesh) break;
                }
            }
            catch (Exception e) { Core.Err(e); }
        }
        if (!_engineMesh || !_engineMat) return;
        _motor = new GameObject("JoyrideOutboard").transform;
        _motor.SetParent(_v.Rig, false);
        _motor.localPosition = MotorAt;
        var body = new GameObject("Engine");
        body.transform.SetParent(_motor, false);
        body.transform.localPosition = MotorOffset;
        body.transform.localRotation = Quaternion.Euler(MotorTilt);
        body.AddComponent<MeshFilter>().sharedMesh = _engineMesh;
        body.AddComponent<MeshRenderer>().sharedMaterial = _engineMat;
        if (!_propMesh) return;
        _prop = new GameObject("Propeller").transform;
        _prop.SetParent(body.transform, false);
        _prop.localPosition = _propAt;
        _prop.localRotation = _propRot;
        _prop.gameObject.AddComponent<MeshFilter>().sharedMesh = _propMesh;
        _prop.gameObject.AddComponent<MeshRenderer>().sharedMaterial = _engineMat;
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
                // Both hands on the rim of the wheel in front; they walk around it as it is turned.
                var turn = Quaternion.AngleAxis(-steer * 40, Vector3.forward);
                _left.localPosition = WheelAt + turn * new Vector3(-WheelGrip, 0.1f, 0);
                _right.localPosition = WheelAt + turn * new Vector3(WheelGrip, 0.1f, 0);
                _elbowL.localPosition = new Vector3(-0.5f, 1.05f, -0.1f);
                _elbowR.localPosition = new Vector3(0.5f, 1.05f, -0.1f);
                break;
            case Kind.OldBoat:
                // The right hand on the tiller behind, the left on the gunwale.
                _swing = Mathf.Lerp(_swing, steer * 28, Mathf.Min(1, 8 * Time.deltaTime));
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

    public static Vector3 ExLeft = new(-0.55f, 0.74f, 0.8f), ExRight = new(0.52f, 0.74f, 0.72f);
    public static Vector3 WheelAt = new(0, 0.86f, 0.45f), TillerAt = new(0.12f, 0.12f, 0.55f);
    public static float WheelGrip = 0.3f;

    // Every frame while someone drives (cheap: a handful of local positions).
    public void Tick()
    {
        if (!_root) return;
        // (A boat under way with nobody at the tiller still turns its propeller.)
        if (_driver == 0) { if (_prop && Mathf.Abs(_v.Speed) > 0.05f) Place(); return; }
        _root.SetPositionAndRotation(_v.SeatPos(0), _v.SeatRot(0));
        Place();
        // The game drops arm IK when it likes (putting an item away, a hit, a pose change): taken back twice a second.
        if (Time.time < _nextCheck || !_ik) return;
        _nextCheck = Time.time + 0.5f;
        try
        {
            var left = _ik._leftHandIKOperation;
            var right = _ik._rightHandIKOperation;
            if (_wantLeft && (left == null || !left._running || left._relativeTo != _left)) Hold(false);
            if (right == null || !right._running || right._relativeTo != _right) Hold(true);
        }
        catch (Exception e) { Core.Err(e); }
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

    public void Release()
    {
        _driver = 0;
        if (!_ik) { _ik = null; return; }
        try { _ik.StopHandIK(true, true); }
        catch (Exception e) { Core.Err(e); }
        _ik = null;
    }
}
