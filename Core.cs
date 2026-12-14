using RedLoader;
using RedLoader.Utils;
using Sons.Ai.Vail;
using SonsSdk;
using SonsSdk.Networking;
using TheForest.Utils;
using UnityEngine;

namespace Joyride;

// Start and stop, the frame ticks, who is playing, and a few world helpers.
public static class Core
{
    public static bool InGame;
    // A dedicated server: no player, no camera, no screen. It keeps the vehicles, seats, fuel and motors and answers the players.
    public static bool Ds => LoaderEnvironment.IsDedicatedServer;
    // Set when a world has started (the server has no player to wait for).
    public static bool Started;
    public static bool Host => !Net.Client;
    public static readonly List<(ulong id, Transform t)> Players = new();
    // Actors riding or carried by a vehicle: their own brain is off (see Patches).
    public static readonly HashSet<IntPtr> Held = new();
    static HarmonyLib.Harmony _h;
    static LemonAction _upd, _late;
    static LemonAction<ESonsScene> _scene;
    static float _nextPlayers;
    static readonly HashSet<string> Seen = new();

    public static void Boot()
    {
        if (AppDomain.CurrentDomain.GetData("joyride.stop") is Action old) try { old(); } catch (Exception e) { RLog.Error(e); }
        _h = new HarmonyLib.Harmony("joyride");
        _h.PatchAll(typeof(Core).Assembly);
        Packets.Register(Net.Event);
        _upd = () => Safe(Tick);
        _late = () => Safe(Late);
        _scene = s => { if (s != ESonsScene.Game) { Started = false; Leave(); Garage.Saved = null; } };
        GlobalEvents.OnUpdate.Subscribe(_upd);
        GlobalEvents.OnLateUpdate.Subscribe(_late);
        SdkEvents.OnSonsSceneInitialized.Subscribe(_scene);
        AppDomain.CurrentDomain.SetData("joyride.stop", (Action)Stop);
    }

    static void Stop()
    {
        Leave();
        GlobalEvents.OnUpdate.Unsubscribe(_upd);
        GlobalEvents.OnLateUpdate.Unsubscribe(_late);
        SdkEvents.OnSonsSceneInitialized.Unsubscribe(_scene);
        Packets.Unregister(Net.Event);
        _h?.UnpatchSelf();
    }

    public static void Log(object o) => RLog.Msg("[Joyride] " + o);

    public static void Err(Exception e)
    {
        if (Seen.Add(e.Message)) RLog.Error("[Joyride] " + e);
    }

    static void Safe(Action a)
    {
        try { a(); }
        catch (Exception e) { Err(e); }
    }

    // A server has no player to wait for, but the world it starts with has no ground for a while yet: vehicles put back
    // from the save would be placed on nothing. (Asked twice a second, only until it is there.)
    static float _groundAt;
    static bool GroundReady()
    {
        if (Time.time < _groundAt) return false;
        _groundAt = Time.time + 0.5f;
        return Terrain.activeTerrain && Physics.Raycast(new Vector3(0, 1000, 0), Vector3.down, 2000, Solid, QueryTriggerInteraction.Ignore);
    }

    static void Enter()
    {
        InGame = true;
        RefreshPlayers();
        Garage.Open();
        if (Net.Client) Net.Hello();
    }

    static void Leave()
    {
        if (!InGame) return;
        InGame = false;
        Rider.Reset();
        Crew.Clear();
        Garage.Close();
        Motors.Clear();
        Dirt.Clear();
        Fx.Clear();
        Hud.Clear();
        Legend.Clear();
        Held.Clear();
        Net.Clear();
    }

    static void Tick()
    {
        if (!InGame)
        {
            if (Ds ? Started && GroundReady() : LocalPlayer.IsInWorld && LocalPlayer.Transform) Enter();
            return;
        }
        if (Ds)
        {
            // Nobody here drives, sits, carries or looks: the server follows what it hears and runs the companions.
            if (Time.time >= _nextPlayers) RefreshPlayers();
            Garage.Tick();
            Crew.Tick();
            return;
        }
        if (!LocalPlayer.Transform) return;
        if (Time.time >= _nextPlayers) RefreshPlayers();
        Garage.Tick();
        Rider.Tick();
        Motors.Tick();
        if (Host) Crew.Tick();
    }

    static void Late()
    {
        if (!InGame) return;
        if (Ds) { Crew.Late(); return; }
        if (!LocalPlayer.Transform) return;
        Garage.Late();
        Rider.Late();
        Hud.Tick();
        Legend.Tick();
        if (Host) Crew.Late();
    }

    static void RefreshPlayers()
    {
        _nextPlayers = Time.time + 0.25f;
        Players.Clear();
        var me = Ds ? null : LocalPlayer.Transform;
        if (me) Players.Add((Net.Me, me));
        if (!Net.Online || !PlayerTracker.Instance) return;
        foreach (var p in PlayerTracker.Instance.AllPlayers)
            if (p && (!me || p.transform.Pointer != me.Pointer) && Net.IdOf(p.transform) is var pid && pid != 0) Players.Add((pid, p.transform));
    }

    public static Transform PlayerById(ulong id)
    {
        foreach (var p in Players) if (p.id == id && p.t) return p.t;
        return null;
    }

    public static bool IsPlayer(Transform t)
    {
        foreach (var p in Players) if (p.t && t.IsChildOf(p.t)) return true;
        return false;
    }

    public static Vector3 Flat(Vector3 v) => new(v.x, 0, v.z);

    public static float TerrainY(Vector3 p) => Terrain.activeTerrain is { } t ? t.SampleHeight(p) + t.transform.position.y : p.y;

    // How far under water the ground is at this spot (0 on dry land), and where the surface is.
    public static float WaterDepth(Vector3 p, out float surface)
    {
        var g = new Vector3(p.x, TerrainY(p) + 0.05f, p.z);
        var d = Sons.Physics.WaterUtilities.WorldPositionDepthInWater(g, false);
        surface = g.y + d;
        return d;
    }

    static int _solid = -1;

    // Everything a wheel or a hull can rest on or bump into: not players, creatures, pickups, triggers or water.
    public static int Solid
    {
        get
        {
            if (_solid != -1) return _solid;
            var m = ~0;
            foreach (var n in new[] { "Player", "Character", "CharacterTrigger", "PickUp", "ImpactDetect", "Pusher", "Grab", "Water", "UI", "TransparentFX", "Ignore Raycast", "CullingNone", "PlayerCollisionOnly" })
            {
                var l = LayerMask.NameToLayer(n);
                if (l >= 0) m &= ~(1 << l);
            }
            return _solid = m;
        }
    }

    public static readonly int TerrainLayer = LayerMask.NameToLayer("Terrain");

    public static int Creatures => LayerMask.NameToLayer("Character") is var l and >= 0 ? 1 << l : 0;
}
