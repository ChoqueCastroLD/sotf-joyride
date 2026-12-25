using HarmonyLib;
using Sons.Ai.Vail;
using UnityEngine;

namespace Joyride;

// Kelvin and Virginia ride along (host only: the host runs them, the game shows them to everyone). When a player gets
// into a vehicle with a seat to spare, a companion standing close climbs in; when the last player gets off, so do they.
// Also whatever an excavator carries in its bucket.
public static class Crew
{
    sealed class Rider
    {
        public VailActor A;
        public Vehicle V;
        public int Seat;
    }

    sealed class Load
    {
        public VailActor A;
        public Vehicle V;
    }

    // A seat is where a seated player's feet are; a companion's sitting pose is measured from the seat itself.
    public static float SeatLift = 0.57f, BenchLift = 0.35f;
    static readonly List<Rider> _riders = new();
    static readonly List<Load> _loads = new();
    static float _nextLook;

    public static void Clear()
    {
        _riders.Clear();
        _loads.Clear();
    }

    static ulong Mark(VailActor a) => a.TypeId == VailActorTypeId.Robby ? Vehicle.Kelvin : Vehicle.Virginia;

    static bool Aboard(VailActor a)
    {
        foreach (var r in _riders) if (r.A && r.A.Pointer == a.Pointer) return true;
        return false;
    }

    public static void OnSeats(Vehicle v)
    {
        if (v.HasPlayers) { _nextLook = 0; return; }
        // Nobody left: the companions get off too.
        for (var i = _riders.Count - 1; i >= 0; i--) if (_riders[i].V == v) GetOff(i);
    }

    // A player took a companion's seat: the companion moves to another one, or gets off.
    public static void Bump(Vehicle v, int seat)
    {
        for (var i = _riders.Count - 1; i >= 0; i--)
        {
            var r = _riders[i];
            if (r.V != v || r.Seat != seat) continue;
            v.Seats[seat] = 0;
            var other = -1;
            for (var k = v.Seats.Length - 1; k >= 1; k--) if (k != seat && v.Seats[k] == 0) { other = k; break; }
            if (other < 0) { GetOff(i, false); return; }
            r.Seat = other;
            v.Seats[other] = Mark(r.A);
            return;
        }
        v.Seats[seat] = 0;
    }

    public static void Tick()
    {
        if (Time.time < _nextLook) return;
        _nextLook = Time.time + 1;
        // Lost or dead on the way.
        for (var i = _riders.Count - 1; i >= 0; i--)
        {
            var r = _riders[i];
            if (r.A && !r.A.IsDead() && r.V.Rig) continue;
            if (r.A) Core.Held.Remove(r.A.Pointer);
            if (r.V.Seats[r.Seat] is Vehicle.Kelvin or Vehicle.Virginia) { r.V.Seats[r.Seat] = 0; Net.Seats(r.V); }
            _riders.RemoveAt(i);
        }
        for (var i = _loads.Count - 1; i >= 0; i--)
        {
            var l = _loads[i];
            if (l.A && !l.A.IsDead() && l.V.Rig && l.V.Arm != null) continue;
            if (l.A) Core.Held.Remove(l.A.Pointer);
            _loads.RemoveAt(i);
        }
        // Who could climb in.
        foreach (var v in Garage.Adopted)
        {
            if (!v.Rig || !v.HasPlayers || v.FreeSeat(true) < 0) continue;
            foreach (var a in VailActorManager.GetActiveActors())
            {
                if (!a || a.IsDead() || a.TypeId != VailActorTypeId.Robby && a.TypeId != VailActorTypeId.Virginia) continue;
                if (Aboard(a) || (a.transform.position - v.Pos).sqrMagnitude > 12 * 12) continue;
                var seat = v.FreeSeat(true);
                if (seat < 0) break;
                Board(a, v, seat);
            }
        }
    }

    static void Board(VailActor a, Vehicle v, int seat)
    {
        try
        {
            a.InterruptCurrentAction(InterruptReason.Priority);
            a.ClearActiveAction();
        }
        catch (Exception e) { Core.Err(e); }
        Core.Held.Add(a.Pointer);
        if (a.GetWorldSimActor() is { } ws) ws._alwaysRelevant = true;
        _riders.Add(new Rider { A = a, V = v, Seat = seat });
        v.Seats[seat] = Mark(a);
        Net.Seats(v);
        Sit(a, v.S.Pose(seat) != null, v.S.Kind == Kind.Yacht);
        Core.Log($"{a.TypeId} rides the {v.S.Label} in seat {seat}");
    }

    // They sit as on a chair, feet on the floor of the hull or the trailer.
    static void Sit(VailActor a, bool on, bool bench = false)
    {
        var an = a.GetComponentInChildren<Animator>();
        if (!an) return;
        an.SetFloat("Speed", 0);
        an.SetBool("SitChair", on);
    }

    static void GetOff(int i, bool tell = true)
    {
        var r = _riders[i];
        _riders.RemoveAt(i);
        if (r.V.Seats[r.Seat] is Vehicle.Kelvin or Vehicle.Virginia) r.V.Seats[r.Seat] = 0;
        if (tell) Net.Seats(r.V);
        if (!r.A) return;
        Core.Held.Remove(r.A.Pointer);
        Sit(r.A, false);
        if (r.V.Rig) r.A.SetPositionAndRotation(r.V.ExitSpot(r.Seat), Quaternion.Euler(0, r.V.Rot.eulerAngles.y, 0), true);
    }

    // The excavator's bucket closes on a creature: it is carried at the tip of the arm until the bucket opens.
    public static void Scoop(Vehicle v, VailActor a)
    {
        if (!a || a.IsDead() || v.Arm == null || Core.Held.Contains(a.Pointer)) return;
        foreach (var l in _loads) if (l.V == v) return;
        try
        {
            a.InterruptCurrentAction(InterruptReason.Priority);
            a.ClearActiveAction();
        }
        catch (Exception e) { Core.Err(e); }
        Core.Held.Add(a.Pointer);
        _loads.Add(new Load { A = a, V = v });
        Core.Log($"the bucket picks up {a.TypeId}");
    }

    public static void Drop(Vehicle v)
    {
        for (var i = _loads.Count - 1; i >= 0; i--)
        {
            var l = _loads[i];
            if (l.V != v) continue;
            _loads.RemoveAt(i);
            if (!l.A) continue;
            Core.Held.Remove(l.A.Pointer);
            // Let go in mid-air: the fall hurts as much as it is high.
            var p = l.A.transform.position;
            var drop = p.y - Core.TerrainY(p);
            p.y -= Mathf.Max(0, drop);
            l.A.SetPositionAndRotation(p, l.A.transform.rotation, true);
            if (drop > 1.5f && l.A.TypeId != VailActorTypeId.Robby && l.A.TypeId != VailActorTypeId.Virginia) l.A.DamageActor(drop * 22, false);
        }
    }

    public static bool Carrying(Vehicle v)
    {
        foreach (var l in _loads) if (l.V == v) return true;
        return false;
    }

    public static void Late()
    {
        foreach (var r in _riders)
            if (r.A && r.V.Rig) r.A.SetPositionAndRotation(r.V.SeatPos(r.Seat) + Vector3.up * (r.V.S.Kind == Kind.Yacht ? BenchLift : SeatLift), r.V.SeatRot(r.Seat), true);
        foreach (var l in _loads)
            if (l.A && l.V.Rig && l.V.Arm != null && l.V.Arm.Ready) l.A.SetPositionAndRotation(l.V.Arm.Tip + Vector3.down * 0.9f, Quaternion.Euler(0, l.V.Rot.eulerAngles.y + l.V.Aux[0] + 180, 0), true);
    }
}

// Whoever rides or hangs from a vehicle does not think for themselves.
[HarmonyPatch(typeof(VailActor), nameof(VailActor.ChooseNextAction))]
static class NoThink
{
    static bool Prefix(VailActor __instance, ref bool __result)
    {
        if (!Core.Held.Contains(__instance.Pointer)) return true;
        __result = false;
        return false;
    }
}

// The dedicated server's build of the game has the method above melted into the actor's tick, where no patch sees it. There
// the tick calls this one (in the players' build nobody does).
[HarmonyPatch(typeof(VailControllerBase), nameof(VailControllerBase.Run))]
static class NoThinkServer
{
    static bool Prefix(VailActor vailActor, ref bool __result)
    {
        if (!vailActor || !Core.Held.Contains(vailActor.Pointer)) return true;
        __result = false;
        return false;
    }
}
