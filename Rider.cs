using TheForest.Utils;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Joyride;

// The local player in a seat: held there, steering if it is the driver's seat, and getting off again.
// Also puts the other players where they sit, so nobody trails behind their own seat.
public static class Rider
{
    public static Vehicle V;
    public static int Seat = -1;
    public static bool ArmMode;
    // Tests drive without a keyboard.
    public static (float throttle, float steer, float curl)? Auto;
    static float _satAt;
    static Rigidbody _body;
    static readonly List<(Collider mine, Collider its)> _ignored = new();
    static string _pose;
    static bool _standing;
    static Vector3 _cameFrom;
    static int _layer = -1;
    static bool _held;
    static RigidbodyInterpolation _interp;

    public static bool Seated => V != null;
    public static bool Driving(Vehicle v) => V == v && Seat == 0;

    public static void Sit(Vehicle v, int seat)
    {
        if (V != null) Off(false);
        V = v;
        Seat = seat;
        ArmMode = false;
        _satAt = Time.time;
        _cameFrom = LocalPlayer.Transform.position;
        if (!_body && LocalPlayer.FpCharacter) _body = LocalPlayer.FpCharacter.GetComponent<Rigidbody>();
        // The player's own body must not fight the hull it sits in (its colliders are looked up fresh: the model may have streamed in since).
        v.Refresh();
        _standing = v.S.Pose(seat) == null;
        // (Standing at a wheel, the deck under the feet stays solid.)
        if (!_standing) foreach (var mine in LocalPlayer.Transform.GetComponentsInChildren<Collider>(true))
        {
            if (!mine || mine.isTrigger) continue;
            foreach (var its in v.Colliders)
            {
                if (!its || its.isTrigger) continue;
                Physics.IgnoreCollision(mine, its, true);
                _ignored.Add((mine, its));
            }
        }
        // Hands on the wheel, the sticks or the paddle.
        if (seat == 0 && v.S.Speed > 0) LocalPlayer.Inventory.StashHeldItems(false, true);
        Pose(v.S.Pose(seat));
        Face(v.SeatRot(seat) * Vector3.forward);
        if (!_standing) Hold(true);
        Fx.Door(v);
    }

    // Sat down facing the way the seat faces (the head stays free to look around).
    static void Face(Vector3 dir)
    {
        try
        {
            foreach (var r in LocalPlayer.Transform.GetComponentsInChildren<SimpleMouseRotator>(true))
            {
                if (r.transform == LocalPlayer.Transform) r.transform.rotation = Quaternion.Euler(0, Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg, 0);
                else r.transform.localRotation = Quaternion.identity;
                r._originalRotation = Quaternion.identity;
                r.GrabCurrentRotation();
            }
        }
        catch (Exception e) { Core.Err(e); }
    }

    static void Pose(string name)
    {
        var an = LocalPlayer.Animator;
        if (!an) return;
        if (_pose != null) an.SetBool(_pose, false);
        _pose = name;
        if (_layer < 0) _layer = an.GetLayerIndex("fullBodyActions");
        if (name != null) an.SetBool(name, true);
        else if (_layer >= 0) an.SetLayerWeight(_layer, 0);
    }

    // Out of the seat (the host said so, or the seat is gone).
    public static void Off(bool place = true)
    {
        var v = V;
        if (v == null) return;
        var seat = Seat;
        V = null;
        Seat = -1;
        ArmMode = false;
        foreach (var (mine, its) in _ignored) if (mine && its) Physics.IgnoreCollision(mine, its, false);
        _ignored.Clear();
        Hold(false);
        Pose(null);
        if (seat == 0 && v.Rig)
        {
            // It rolls or drifts to a stop on its own.
            v.LocalUntil = Time.time + 3;
        }
        if (place && v.Rig && LocalPlayer.Transform)
        {
            LocalPlayer.Transform.position = v.ExitSpot(seat);
            if (_body) _body.velocity = Vector3.zero;
        }
        Fx.Door(v);
    }

    // Sat down, the body is the seat's, not the physics': without gravity, a kinematic body and no smoothing between
    // physics steps, it cannot drop a little every step and be put back every frame (the camera shook and sank).
    static void Hold(bool on)
    {
        if (on == _held) return;
        _held = on;
        try
        {
            var fp = LocalPlayer.FpCharacter;
            if (fp)
            {
                fp.SetDisabledGravity(on);
                fp.fallShakeBlock = on;
            }
            if (!_body) return;
            if (on)
            {
                _interp = _body.interpolation;
                _body.velocity = Vector3.zero;
                _body.isKinematic = true;
                _body.interpolation = RigidbodyInterpolation.None;
            }
            else
            {
                _body.isKinematic = false;
                _body.interpolation = _interp;
                _body.velocity = Vector3.zero;
            }
        }
        catch (Exception e) { Core.Err(e); }
    }

    // Leaving the world: nothing to put back.
    public static void Reset()
    {
        _held = false;
        V = null;
        Seat = -1;
        _ignored.Clear();
        _pose = null;
        _body = null;
    }

    static float Axis(InputAction a, Key neg, Key pos)
    {
        try { return Mathf.Clamp(a.ReadValue<float>(), -1, 1); }
        catch
        {
            var kb = Keyboard.current;
            if (kb == null) return 0;
            return (kb[pos].isPressed ? 1 : 0) - (kb[neg].isPressed ? 1 : 0);
        }
    }

    public static void Tick()
    {
        var v = V;
        if (v == null) return;
        if (!v.Rig || !LocalPlayer.Transform) { Off(false); return; }
        var map = Sons.Input.InputSystem.InputMapping.@default;
        var dead = LocalPlayer.Vitals && LocalPlayer.Vitals.GetHealth() <= 0;
        if (dead || LocalPlayer.IsInWorld && Time.time - _satAt > 0.4f && map.Take.WasPressedThisFrame())
        {
            _satAt = Time.time;
            Garage.Ask(v, -1);
            if (V == null) return;
        }
        if (Seat != 0) return;
        var free = LocalPlayer.IsInWorld;
        var throttle = Auto?.throttle ?? (free ? Axis(map.Vertical, Key.S, Key.W) : 0);
        var steer = Auto?.steer ?? (free ? Axis(map.Horizontal, Key.A, Key.D) : 0);
        var brake = free && map.Jump.IsPressed();
        var curl = Auto?.curl ?? (free ? (map.PrimaryAction.IsPressed() ? 1 : 0) - (map.SecondaryAction.IsPressed() ? 1 : 0) : 0);
        if (v.Arm != null)
        {
            if (free && map.Reload.WasPressedThisFrame()) { ArmMode = !ArmMode; Fx.Click(v); Legend.Pulse(); }
            if (ArmMode)
            {
                // The sticks work the arm; the tracks stand still.
                v.Arm.Work(steer, throttle, curl, Time.deltaTime);
                throttle = steer = 0;
            }
        }
        v.Simulate(throttle, steer, brake, Time.deltaTime);
    }

    public static void Late()
    {
        // Everyone else in a seat of a vehicle near me.
        foreach (var o in Garage.Adopted)
        {
            if (!o.Rig || !o.HasPlayers) continue;
            for (var i = 0; i < o.Seats.Length; i++)
            {
                var s = o.Seats[i];
                if (s == 0 || s == Vehicle.Kelvin || s == Vehicle.Virginia || s == Net.Me) continue;
                var t = Core.PlayerById(s);
                if (t) t.position = o.SeatPos(i);
            }
        }
        var v = V;
        if (v == null && LocalPlayer.Transform)
        {
            // On foot on a deck or a trailer bed that is moving: taken along with it.
            var feet = LocalPlayer.Transform.position;
            foreach (var o in Garage.Adopted)
            {
                if (o.MovedFrame != Time.frameCount || (o.Pos - feet).sqrMagnitude > (o.HalfL + 4) * (o.HalfL + 4)) continue;
                if (!o.Carries(feet, out var carried)) continue;
                LocalPlayer.Transform.position = carried;
                break;
            }
        }
        if (v == null || !v.Rig || !LocalPlayer.Transform) return;
        var seat = v.SeatPos(Seat);
        // Climbing in takes a moment: a short glide from where they stood, not a jump cut.
        var into = Mathf.SmoothStep(0, 1, (Time.time - _satAt) / 0.35f);
        if (into < 1) seat = Vector3.Lerp(_cameFrom, seat, into) + Vector3.up * (Mathf.Sin(into * Mathf.PI) * 0.25f);
        if (_standing)
        {
            // On their own feet: held to the spot, but the deck carries their weight.
            var y = LocalPlayer.Transform.position.y;
            if (Mathf.Abs(y - seat.y) < 0.6f) seat.y = y;
            LocalPlayer.Transform.position = seat;
            if (_body) _body.velocity = new Vector3(0, Mathf.Min(0, _body.velocity.y), 0);
        }
        else
        {
            // (The game may hand the body back to physics: taken again.)
            if (_body && !_body.isKinematic) { _held = false; Hold(true); }
            LocalPlayer.Transform.position = seat;
            if (_body) _body.position = seat;
        }
        // The controls that apply, on screen (the fuel is on the machine itself).
        Legend.Show();
        // The sitting poses live on the game's full-body layer, which is off unless something holds it on.
        var an = LocalPlayer.Animator;
        if (an && _pose != null && _layer >= 0 && an.GetLayerWeight(_layer) < 0.99f) an.SetLayerWeight(_layer, 1);
    }
}
