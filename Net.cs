using Bolt;
using Sons.Ai.Vail;
using SonsSdk.Networking;
using TheForest.Utils;
using UdpKit;
using UnityEngine;

namespace Joyride;

// The host owns who sits where, the fuel, and everything done to creatures and trees. Whoever drives or pushes a vehicle
// owns where it is while they do: they send its pose, the host passes it on. Alone, none of this is sent.
public class Net : Packets.NetEvent
{
    const byte HelloMsg = 1, AdoptMsg = 2, PoseMsg = 3, SeatAsk = 4, SeatsMsg = 5, FuelAsk = 6, FuelMsg = 7, HurtMsg = 8, FellMsg = 9, ScoopMsg = 10, DropMsg = 11, SmashMsg = 12, TowMsg = 13, MotorAskMsg = 14, MotorMsg = 15;

    public static readonly Net Event = new();
    public override string Id => "Joyride_Net";

    public static bool Online => BoltNetwork.isRunning;
    public static bool Client => BoltNetwork.isClient;
    // Alone there are no network ids: the one player is 1. A dedicated server plays no one: 0, nobody's seat or motor.
    public static ulong Me => Core.Ds ? 0 : Online && LocalPlayer.Transform && LocalPlayer.Transform.GetComponent<BoltEntity>() is { } e && e.isAttached ? e.networkId.PackedValue : 1;

    public static ulong IdOf(Component c) => c && c.GetComponent<BoltEntity>() is { } e && e.isAttached ? e.networkId.PackedValue : 0;

    static T Find<T>(ulong id) where T : Component
    {
        if (id == 0 || !Online) return null;
        var e = BoltNetwork.FindEntity(new NetworkId(id));
        return e ? e.GetComponent<T>() : null;
    }

    static readonly HashSet<int> _told = new();

    static GlobalTargets Out => Client ? GlobalTargets.OnlyServer : GlobalTargets.Others;

    public static void Hello()
    {
        _told.Clear();
        if (!Client) return;
        var p = Event.NewPacket(1, GlobalTargets.OnlyServer);
        p.Packet.WriteByte(HelloMsg);
        Event.Send(p);
    }

    static void V3(UdpPacket p, Vector3 v) { p.WriteFloat(v.x); p.WriteFloat(v.y); p.WriteFloat(v.z); }
    static void Q(UdpPacket p, Quaternion q) { p.WriteFloat(q.x); p.WriteFloat(q.y); p.WriteFloat(q.z); p.WriteFloat(q.w); }
    static Vector3 V3(UdpPacket p) => new(p.ReadFloat(), p.ReadFloat(), p.ReadFloat());
    static Quaternion Q(UdpPacket p) => new(p.ReadFloat(), p.ReadFloat(), p.ReadFloat(), p.ReadFloat());

    // A vehicle used for the first time here: everyone builds the same rig around the same prop.
    public static void Adopt(Vehicle v, bool again = false)
    {
        if (!Online || !v.Rig || !again && !_told.Add(v.Id)) return;
        v.Offsets(out var op, out var oq);
        var p = Event.NewPacket(96, Out);
        p.Packet.WriteByte(AdoptMsg);
        p.Packet.WriteInt(v.Id);
        V3(p.Packet, v.Rig.position);
        Q(p.Packet, v.Rig.rotation);
        V3(p.Packet, op);
        Q(p.Packet, oq);
        p.Packet.WriteFloat(v.HalfL);
        p.Packet.WriteFloat(v.HalfW);
        p.Packet.WriteFloat(v.Height);
        p.Packet.WriteFloat(v.Fuel);
        p.Packet.WriteFloat(v.Aux[0]);
        p.Packet.WriteFloat(v.Aux[1]);
        p.Packet.WriteFloat(v.Aux[2]);
        Event.Send(p);
    }

    public static void Pose(Vehicle v)
    {
        if (!Online || !v.Rig) return;
        var p = Event.NewPacket(56, Out);
        p.Packet.WriteByte(PoseMsg);
        p.Packet.WriteInt(v.Id);
        V3(p.Packet, v.Rig.position);
        Q(p.Packet, v.Rig.rotation);
        p.Packet.WriteFloat(v.Speed);
        p.Packet.WriteFloat(v.Fuel);
        p.Packet.WriteFloat(v.Aux[0]);
        p.Packet.WriteFloat(v.Aux[1]);
        p.Packet.WriteFloat(v.Aux[2]);
        Event.Send(p);
    }

    public static void SeatRequest(Vehicle v, int seat)
    {
        var p = Event.NewPacket(16, GlobalTargets.OnlyServer);
        p.Packet.WriteByte(SeatAsk);
        p.Packet.WriteInt(v.Id);
        p.Packet.WriteInt(seat);
        Event.Send(p);
    }

    // Host: who sits where in one vehicle.
    public static void Seats(Vehicle v)
    {
        if (!Online || Client) return;
        var p = Event.NewPacket(8 + v.Seats.Length * 8, GlobalTargets.Others);
        p.Packet.WriteByte(SeatsMsg);
        p.Packet.WriteInt(v.Id);
        p.Packet.WriteByte((byte)v.Seats.Length);
        foreach (var s in v.Seats) p.Packet.WriteULong(s);
        Event.Send(p);
    }

    public static void Fuel(Vehicle v, float amount)
    {
        if (!Client)
        {
            Garage.AddFuel(v, amount);
            if (!Online) return;
            var s = Event.NewPacket(12, GlobalTargets.Others);
            s.Packet.WriteByte(FuelMsg);
            s.Packet.WriteInt(v.Id);
            s.Packet.WriteFloat(v.Fuel);
            Event.Send(s);
            return;
        }
        // Felt at once here; the host's number follows.
        Garage.AddFuel(v, amount);
        var p = Event.NewPacket(12, GlobalTargets.OnlyServer);
        p.Packet.WriteByte(FuelAsk);
        p.Packet.WriteInt(v.Id);
        p.Packet.WriteFloat(amount);
        Event.Send(p);
    }

    public static void Hurt(VailActor a, float damage)
    {
        if (!Client || IdOf(a) is not (var id and > 0)) return;
        var p = Event.NewPacket(16, GlobalTargets.OnlyServer);
        p.Packet.WriteByte(HurtMsg);
        p.Packet.WriteULong(id);
        p.Packet.WriteFloat(damage);
        Event.Send(p);
    }

    public static void Fell(Vector3 at, Vector3 dir)
    {
        if (!Client) return;
        var p = Event.NewPacket(28, GlobalTargets.OnlyServer);
        p.Packet.WriteByte(FellMsg);
        V3(p.Packet, at);
        V3(p.Packet, dir);
        Event.Send(p);
    }

    public static void Scoop(Vehicle v, VailActor a)
    {
        if (!Client) { Crew.Scoop(v, a); return; }
        if (IdOf(a) is not (var id and > 0)) return;
        var p = Event.NewPacket(16, GlobalTargets.OnlyServer);
        p.Packet.WriteByte(ScoopMsg);
        p.Packet.WriteInt(v.Id);
        p.Packet.WriteULong(id);
        Event.Send(p);
    }

    public static void Drop(Vehicle v)
    {
        if (!Client) { Crew.Drop(v); return; }
        var p = Event.NewPacket(8, GlobalTargets.OnlyServer);
        p.Packet.WriteByte(DropMsg);
        p.Packet.WriteInt(v.Id);
        Event.Send(p);
    }

    // A trailer hitched to a vehicle (or unhitched: puller null). Anyone may do it; the host tells the rest.
    public static void Tow(Vehicle trailer, Vehicle puller, int end)
    {
        Garage.SetTow(trailer, puller, end);
        if (!Online) return;
        var p = Event.NewPacket(16, Out);
        p.Packet.WriteByte(TowMsg);
        p.Packet.WriteInt(trailer.Id);
        p.Packet.WriteInt(puller?.Id ?? 0);
        p.Packet.WriteInt(end);
        Event.Send(p);
    }

    // A player does something with a motor: the host decides.
    public static void MotorAsk(Motors.Op op, int id, Vector3 from, Vector3 pos, Quaternion rot, int boat)
    {
        var p = Event.NewPacket(64, GlobalTargets.OnlyServer);
        p.Packet.WriteByte(MotorAskMsg);
        p.Packet.WriteByte((byte)op);
        p.Packet.WriteInt(id);
        V3(p.Packet, from);
        V3(p.Packet, pos);
        Q(p.Packet, rot);
        p.Packet.WriteInt(boat);
        Event.Send(p);
    }

    // Host: where one motor is now.
    public static void Motor(Motors.State m)
    {
        if (!Online || Client) return;
        var p = Event.NewPacket(72, GlobalTargets.Others);
        p.Packet.WriteByte(MotorMsg);
        p.Packet.WriteInt(m.Id);
        p.Packet.WriteULong(m.Holder);
        p.Packet.WriteInt(m.Boat);
        V3(p.Packet, m.Pos);
        Q(p.Packet, m.Rot);
        V3(p.Packet, m.From);
        Event.Send(p);
    }

    public static void Smash(Vector3 at)
    {
        if (!Client) return;
        var p = Event.NewPacket(16, GlobalTargets.OnlyServer);
        p.Packet.WriteByte(SmashMsg);
        V3(p.Packet, at);
        Event.Send(p);
    }

    // Host: every vehicle, seat, hitch and motor as they stand. (Sent to everyone: the others already have the same.)
    public static void Everything()
    {
        if (!Online || Client) return;
        foreach (var v in Garage.Adopted) { Adopt(v, true); Seats(v); }
        foreach (var v in Garage.Adopted) if (v.Tower != null) Tow(v, v.Tower, v.TowEnd);
        foreach (var m in Motors.Moved.Values) Motor(m);
    }

    static ulong PlayerOf(BoltConnection c)
    {
        if (c == null || !PlayerTracker.Instance) return 0;
        foreach (var p in PlayerTracker.Instance.AllPlayers)
            if (p && p.GetComponent<BoltEntity>() is { } e && e.isAttached && (e.source?.ConnectionId == c.ConnectionId || e.controller?.ConnectionId == c.ConnectionId))
                return e.networkId.PackedValue;
        return 0;
    }

    public override void Read(UdpPacket packet, BoltConnection from)
    {
        if (!Core.InGame) return;
        try { Handle(packet, from); }
        catch (Exception e) { Core.Err(e); }
    }

    static void Handle(UdpPacket packet, BoltConnection from)
    {
        switch (packet.ReadByte())
        {
            case HelloMsg when !Client:
                Everything();
                break;
            case MotorAskMsg when !Client:
            {
                var op = (Motors.Op)packet.ReadByte();
                var id = packet.ReadInt();
                var src = V3(packet);
                var pos = V3(packet);
                var rot = Q(packet);
                var boat = packet.ReadInt();
                var who = PlayerOf(from);
                Motors.Do(op, id, src, pos, rot, boat, who);
                break;
            }
            case MotorMsg when Client:
            {
                var m = new Motors.State { Id = packet.ReadInt(), Holder = packet.ReadULong(), Boat = packet.ReadInt() };
                m.Pos = V3(packet);
                m.Rot = Q(packet);
                m.From = V3(packet);
                Motors.Set(m);
                break;
            }
            case AdoptMsg:
            {
                var v = Garage.Find(packet.ReadInt());
                var pos = V3(packet);
                var rot = Q(packet);
                var op = V3(packet);
                var oq = Q(packet);
                float l = packet.ReadFloat(), w = packet.ReadFloat(), h = packet.ReadFloat(), fuel = packet.ReadFloat();
                float a0 = packet.ReadFloat(), a1 = packet.ReadFloat(), a2 = packet.ReadFloat();
                if (v == null) break;
                var known = v.Adopted;
                // Already moving here (driven or pushed by me): my own pose stands.
                if (!known) { v.AdoptAs(pos, rot, op, oq, l, w, h); v.Fuel = fuel; v.Aux[0] = a0; v.Aux[1] = a1; v.Aux[2] = a2; v.Arm?.Apply(); }
                _told.Add(v.Id);
                if (!Client && !known) Adopt(v, true);
                break;
            }
            case PoseMsg:
            {
                var v = Garage.Find(packet.ReadInt());
                var pos = V3(packet);
                var rot = Q(packet);
                float speed = packet.ReadFloat(), fuel = packet.ReadFloat(), a0 = packet.ReadFloat(), a1 = packet.ReadFloat(), a2 = packet.ReadFloat();
                if (v == null || !v.Adopted || v.Local) break;
                v.Heard(pos, rot, speed, fuel, a0, a1, a2);
                if (!Client)
                {
                    // Passed on as it came.
                    var p = Event.NewPacket(56, GlobalTargets.Others);
                    p.Packet.WriteByte(PoseMsg);
                    p.Packet.WriteInt(v.Id);
                    V3(p.Packet, pos);
                    Q(p.Packet, rot);
                    p.Packet.WriteFloat(speed);
                    p.Packet.WriteFloat(fuel);
                    p.Packet.WriteFloat(a0);
                    p.Packet.WriteFloat(a1);
                    p.Packet.WriteFloat(a2);
                    Event.Send(p);
                }
                break;
            }
            case SeatAsk when !Client:
            {
                var v = Garage.Find(packet.ReadInt());
                var seat = packet.ReadInt();
                var who = PlayerOf(from);
                if (v != null && who != 0) Garage.Grant(v, seat, who);
                // The asker always hears back, also when the answer is no.
                if (v != null) Seats(v);
                break;
            }
            case SeatsMsg when Client:
            {
                var v = Garage.Find(packet.ReadInt());
                var n = packet.ReadByte();
                for (var i = 0; i < n; i++)
                {
                    var s = packet.ReadULong();
                    if (v != null && i < v.Seats.Length) v.Seats[i] = s;
                }
                if (v != null && v.Adopted) Garage.OnSeats(v);
                break;
            }
            case FuelAsk when !Client:
            {
                var v = Garage.Find(packet.ReadInt());
                var amount = Mathf.Clamp(packet.ReadFloat(), 0, 1);
                if (v != null) Fuel(v, amount);
                break;
            }
            case FuelMsg when Client:
            {
                var v = Garage.Find(packet.ReadInt());
                var fuel = packet.ReadFloat();
                if (v != null && !Rider.Driving(v)) v.Fuel = fuel;
                break;
            }
            case HurtMsg when !Client:
            {
                var a = Find<VailActor>(packet.ReadULong());
                var damage = Mathf.Clamp(packet.ReadFloat(), 0, 200);
                if (a) Garage.Hurt(a, damage, Vector3.forward);
                break;
            }
            case FellMsg when !Client:
            {
                var at = V3(packet);
                Garage.Fell(at, V3(packet));
                break;
            }
            case ScoopMsg when !Client:
            {
                var v = Garage.Find(packet.ReadInt());
                var a = Find<VailActor>(packet.ReadULong());
                if (v != null && a && v.Arm != null && (a.transform.position - v.Arm.Tip).sqrMagnitude < 36) Crew.Scoop(v, a);
                break;
            }
            case TowMsg:
            {
                var trailer = Garage.Find(packet.ReadInt());
                var pullerId = packet.ReadInt();
                var end = packet.ReadInt();
                var puller = pullerId != 0 ? Garage.Find(pullerId) : null;
                if (trailer == null || !trailer.Adopted || puller != null && !puller.Adopted) break;
                if (trailer.Tower == puller && trailer.TowEnd == end) break;
                if (Client) Garage.SetTow(trailer, puller, end);
                else Tow(trailer, puller, end);
                break;
            }
            case SmashMsg when !Client:
                Fx.Break(V3(packet));
                break;
            case DropMsg when !Client:
            {
                var v = Garage.Find(packet.ReadInt());
                if (v != null) Crew.Drop(v);
                break;
            }
        }
    }
}
