using System.Collections;
using Bolt;
using HarmonyLib;
using RedLoader;
using Sons.Ai.Vail;
using SonsSdk.Networking;
using TheForest.Utils;
using UdpKit;
using UnityEngine;

namespace Joyride;

// The host owns who sits where, the fuel, and everything done to creatures and trees. Whoever drives or pushes a vehicle
// owns where it is while they do: they send its pose, the host passes it on. Alone, none of this is sent.
//
// A packet is one raw UDP datagram: never sent again when lost, and a big burst in one frame loses some. So the hello,
// the first word about a vehicle and a fuel ask are sent again (every 2 s, at most 5 times) until the answer comes, and
// the host's full answer goes out a few packets per frame, ending with how many it sent.
public class Net : Packets.NetEvent
{
    const byte HelloMsg = 1, AdoptMsg = 2, PoseMsg = 3, SeatAsk = 4, SeatsMsg = 5, FuelAsk = 6, FuelMsg = 7, HurtMsg = 8, FellMsg = 9, ScoopMsg = 10, DropMsg = 11, SmashMsg = 12, TowMsg = 13, MotorAskMsg = 14, MotorMsg = 15, DoneMsg = 16, FuelOkMsg = 17;
    const int Retries = 5, PerFrame = 20;
    const float RetryAfter = 2f;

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
    // Vehicles told about but not heard back about yet: id -> times sent again.
    static readonly Dictionary<int, int> _unsure = new();
    // Fuel poured here that the host hasn't confirmed: ask id -> what to give back if it never does.
    static readonly Dictionary<int, (int V, float Amount, int Bottles, int Tries)> _fuelOut = new();
    // Host: fuel asks already poured, so one sent again isn't poured twice: (connection, ask id) -> when, and if it went in.
    static readonly Dictionary<(uint, int), (float At, bool Ok)> _fuelDone = new();
    static int _fuelId, _helloAsks, _heard, _expect = -1;
    static bool _helloWait, _adoptWait, _fuelWait;

    static GlobalTargets Out => Client ? GlobalTargets.OnlyServer : GlobalTargets.Others;

    public static void Clear()
    {
        _told.Clear();
        _unsure.Clear();
        _fuelOut.Clear();
        _fuelDone.Clear();
        _expect = -1;
    }

    static bool _helloLater;

    // On joining: ask for everything, and ask again until all of it came. Not before this game has found the island's
    // vehicles: the host's answer names them, and an answer about a vehicle not found yet was lost (a player who joined
    // saw every moved vehicle back where the game first put it).
    public static void Hello()
    {
        Clear();
        if (!Client) return;
        _helloLater = Garage.All.Count == 0;
        if (!_helloLater) Ask();
    }

    // The vehicles have been found: a hello that waited for them goes out.
    public static void Found()
    {
        if (!Client || !_helloLater) return;
        _helloLater = false;
        Ask();
    }

    static void Ask()
    {
        _helloAsks = 0;
        SayHello();
        if (!_helloWait) HelloRetry().RunCoro();
    }

    static void SayHello()
    {
        _helloAsks++;
        _heard = 0;
        _expect = -1;
        var p = Event.NewPacket(1, GlobalTargets.OnlyServer);
        p.Packet.WriteByte(HelloMsg);
        Event.Send(p);
    }

    static IEnumerator HelloRetry()
    {
        _helloWait = true;
        while (Client && Core.InGame)
        {
            yield return new WaitForSeconds(RetryAfter);
            if (!Client || !Core.InGame || _expect >= 0 && _heard >= _expect) break;
            if (_helloAsks >= Retries)
            {
                Core.Log($"the host's vehicles didn't all arrive after {Retries} hellos ({_heard} of {(_expect >= 0 ? _expect.ToString() : "?")})");
                break;
            }
            Core.Log(_expect < 0 ? "no answer to hello yet: asking again" : $"got {_heard} of {_expect} from the host: asking again");
            SayHello();
        }
        _helloWait = false;
    }

    static void V3(UdpPacket p, Vector3 v) { p.WriteFloat(v.x); p.WriteFloat(v.y); p.WriteFloat(v.z); }
    static void Q(UdpPacket p, Quaternion q) { p.WriteFloat(q.x); p.WriteFloat(q.y); p.WriteFloat(q.z); p.WriteFloat(q.w); }
    static Vector3 V3(UdpPacket p) => new(p.ReadFloat(), p.ReadFloat(), p.ReadFloat());
    static Quaternion Q(UdpPacket p) => new(p.ReadFloat(), p.ReadFloat(), p.ReadFloat(), p.ReadFloat());

    // A vehicle used for the first time here: everyone builds the same rig around the same prop. Told once per session,
    // but sent again until the host answers (a client) or once more (the host, who hears nothing back).
    public static void Adopt(Vehicle v, bool again = false)
    {
        if (!Online || !v.Rig || !again && !_told.Add(v.Id)) return;
        if (!again) Unsure(v.Id);
        SendAdopt(v, null);
    }

    static void Unsure(int id)
    {
        _unsure[id] = 0;
        if (!_adoptWait) AdoptRetry().RunCoro();
    }

    static IEnumerator AdoptRetry()
    {
        _adoptWait = true;
        while (Online && Core.InGame && _unsure.Count > 0)
        {
            yield return new WaitForSeconds(Client ? RetryAfter : 0.5f);
            if (!Online || !Core.InGame) break;
            foreach (var id in _unsure.Keys.ToList())
            {
                var tries = ++_unsure[id];
                var v = Garage.Find(id);
                if (v == null || !v.Rig || tries >= (Client ? Retries : 2))
                {
                    _unsure.Remove(id);
                    if (Client && v != null) Core.Log($"the host never answered about vehicle {id}");
                    continue;
                }
                SendAdopt(v, null);
            }
        }
        _adoptWait = false;
    }

    static bool SendAdopt(Vehicle v, BoltConnection to)
    {
        if (!Online || !v.Rig) return false;
        v.Offsets(out var op, out var oq);
        var p = to != null ? Event.NewPacket(96, to) : Event.NewPacket(96, Out);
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
        return true;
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
    public static bool Seats(Vehicle v, BoltConnection to = null)
    {
        if (!Online || Client) return false;
        var size = 8 + v.Seats.Length * 8;
        var p = to != null ? Event.NewPacket(size, to) : Event.NewPacket(size, GlobalTargets.Others);
        p.Packet.WriteByte(SeatsMsg);
        p.Packet.WriteInt(v.Id);
        p.Packet.WriteByte((byte)v.Seats.Length);
        foreach (var s in v.Seats) p.Packet.WriteULong(s);
        Event.Send(p);
        return true;
    }

    // Fuel poured in. A client feels it at once and asks the host, again until it answers; if it never does, the
    // bottles poured (if any) come back.
    public static void Fuel(Vehicle v, float amount, int bottles = 0)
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
        var id = ++_fuelId;
        _fuelOut[id] = (v.Id, amount, bottles, 0);
        AskFuel(id);
        if (!_fuelWait) FuelRetry().RunCoro();
    }

    static void AskFuel(int id)
    {
        var f = _fuelOut[id];
        var p = Event.NewPacket(16, GlobalTargets.OnlyServer);
        p.Packet.WriteByte(FuelAsk);
        p.Packet.WriteInt(f.V);
        p.Packet.WriteFloat(f.Amount);
        p.Packet.WriteInt(id);
        Event.Send(p);
    }

    static IEnumerator FuelRetry()
    {
        _fuelWait = true;
        while (Client && Core.InGame && _fuelOut.Count > 0)
        {
            yield return new WaitForSeconds(RetryAfter);
            if (!Client || !Core.InGame) break;
            foreach (var id in _fuelOut.Keys.ToList())
            {
                var f = _fuelOut[id];
                if (++f.Tries >= Retries)
                {
                    _fuelOut.Remove(id);
                    Core.Log($"fuel ask {id} never answered: giving it back");
                    Refund(f);
                    continue;
                }
                _fuelOut[id] = f;
                AskFuel(id);
            }
        }
        _fuelWait = false;
    }

    static void Refund((int V, float Amount, int Bottles, int Tries) f)
    {
        if (Garage.Find(f.V) is { } v) Garage.AddFuel(v, -f.Amount);
        if (f.Bottles > 0 && LocalPlayer.Inventory) LocalPlayer.Inventory.AddItem(Garage.FuelItem, f.Bottles, true, false, null);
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
        SendTow(trailer, puller, end, null);
    }

    static bool SendTow(Vehicle trailer, Vehicle puller, int end, BoltConnection to)
    {
        if (!Online) return false;
        var p = to != null ? Event.NewPacket(16, to) : Event.NewPacket(16, Out);
        p.Packet.WriteByte(TowMsg);
        p.Packet.WriteInt(trailer.Id);
        p.Packet.WriteInt(puller?.Id ?? 0);
        p.Packet.WriteInt(end);
        Event.Send(p);
        return true;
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
    public static bool Motor(Motors.State m, BoltConnection to = null)
    {
        if (!Online || Client) return false;
        var p = to != null ? Event.NewPacket(72, to) : Event.NewPacket(72, GlobalTargets.Others);
        p.Packet.WriteByte(MotorMsg);
        p.Packet.WriteInt(m.Id);
        p.Packet.WriteULong(m.Holder);
        p.Packet.WriteInt(m.Boat);
        V3(p.Packet, m.Pos);
        Q(p.Packet, m.Rot);
        V3(p.Packet, m.From);
        Event.Send(p);
        return true;
    }

    public static void Smash(Vector3 at)
    {
        if (!Client) return;
        var p = Event.NewPacket(16, GlobalTargets.OnlyServer);
        p.Packet.WriteByte(SmashMsg);
        V3(p.Packet, at);
        Event.Send(p);
    }

    // Host: every vehicle, seat, hitch and motor as they stand, to the player who said hello (or to everyone after the
    // save was put back). A few per frame, then how many went out, so the player can tell when one was lost.
    public static void Everything(BoltConnection to = null)
    {
        if (!Online || Client) return;
        SendAll(to).RunCoro();
    }

    static IEnumerator SendAll(BoltConnection to)
    {
        var jobs = new List<Func<bool>>();
        foreach (var v in Garage.Adopted)
        {
            var x = v;
            jobs.Add(() => SendAdopt(x, to));
            jobs.Add(() => Seats(x, to));
        }
        foreach (var v in Garage.Adopted)
        {
            var x = v;
            if (x.Tower != null) jobs.Add(() => x.Tower != null && SendTow(x, x.Tower, x.TowEnd, to));
        }
        foreach (var m in Motors.Moved.Values)
        {
            var x = m;
            jobs.Add(() => Motor(x, to));
        }
        var sent = 0;
        for (var i = 0; i < jobs.Count; i++)
        {
            if (jobs[i]()) sent++;
            if (i % PerFrame == PerFrame - 1) yield return null;
        }
        if (!Online || Client) yield break;
        var p = to != null ? Event.NewPacket(8, to) : Event.NewPacket(8, GlobalTargets.Others);
        p.Packet.WriteByte(DoneMsg);
        p.Packet.WriteInt(sent);
        Event.Send(p);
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
                Everything(from);
                break;
            case DoneMsg when Client:
            {
                var n = packet.ReadInt();
                // (A broadcast after the save was put back also ends this way: only the answer to a hello is counted.)
                if (_expect >= 0 || !_helloWait) break;
                _expect = n;
                if (_heard >= n) Core.Log($"host's vehicles arrived ({n} messages)");
                break;
            }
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
                _heard++;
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
                if (Client) _heard++;
                if (v == null) break;
                var known = v.Adopted;
                // Already moving here (driven or pushed by me): my own pose stands.
                if (!known) { v.AdoptAs(pos, rot, op, oq, l, w, h); v.Fuel = fuel; v.Aux[0] = a0; v.Aux[1] = a1; v.Aux[2] = a2; v.Arm?.Apply(); }
                _told.Add(v.Id);
                // Heard from the host: it knows this one.
                if (Client) _unsure.Remove(v.Id);
                else if (!known)
                {
                    Adopt(v, true);
                    Unsure(v.Id);
                }
                // The host already had it: the asker still hears back, so it stops asking.
                else if (from != null) SendAdopt(v, from);
                break;
            }
            case PoseMsg:
            {
                var v = Garage.Find(packet.ReadInt());
                var pos = V3(packet);
                var rot = Q(packet);
                float speed = packet.ReadFloat(), fuel = packet.ReadFloat(), a0 = packet.ReadFloat(), a1 = packet.ReadFloat(), a2 = packet.ReadFloat();
                // A pose passed on by the host: it knows this one.
                if (Client && v != null) _unsure.Remove(v.Id);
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
                _heard++;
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
                var id = packet.ReadInt();
                if (from == null) break;
                var key = (from.ConnectionId, id);
                // An ask sent again (its answer was lost) is answered again, not poured twice.
                if (!_fuelDone.TryGetValue(key, out var done))
                {
                    foreach (var k in _fuelDone.Where(x => Time.time - x.Value.At > 60).Select(x => x.Key).ToList()) _fuelDone.Remove(k);
                    done = (Time.time, v != null);
                    _fuelDone[key] = done;
                    if (v != null) Fuel(v, amount);
                }
                var p = Event.NewPacket(6, from);
                p.Packet.WriteByte(FuelOkMsg);
                p.Packet.WriteInt(id);
                p.Packet.WriteBool(done.Ok);
                Event.Send(p);
                break;
            }
            case FuelOkMsg when Client:
            {
                var id = packet.ReadInt();
                var ok = packet.ReadBool();
                if (_fuelOut.Remove(id, out var f) && !ok)
                {
                    Core.Log($"fuel ask {id} refused by the host: giving it back");
                    Refund(f);
                }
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
                if (Client) _heard++;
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

// Bolt reports some SonsSdk packets as lost (they are raw, so Bolt never gets its own record of them) and then throws a
// NullReferenceException in EventChannel.Lost for each. The lost "packet" Bolt gets for them is null; skip those.
// Bolt's own packets go through unchanged. Several mods patching this is harmless.
[HarmonyPatch(typeof(BoltConnection), "PacketLost")]
static class SdkPacketLostFix
{
    static bool Prefix(Bolt.Packet packet) => packet != null;
}
