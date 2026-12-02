using Sons.Environment.Digging.TerrainDig;
using UnityEngine;

namespace Joyride;

// The bucket digs the way the game's shovel does: the same holes in the same ground, seen by every player (the game
// sends its own dig event). Each bite is a few shovelfuls side by side, so a hole comes far faster than by hand.
public static class Dirt
{
    static ShovelAnimController _shovel;
    static bool _searched, _logged;
    public static int Dug;

    public static void Clear()
    {
        _shovel = null;
        _searched = false;
    }

    static ShovelAnimController Shovel()
    {
        if (_shovel) return _shovel;
        if (_searched && Time.frameCount % 600 != 0) return null;
        _searched = true;
        foreach (var s in Resources.FindObjectsOfTypeAll<ShovelAnimController>())
            if (s && s._terrainDigObjectDefSet) { _shovel = s; break; }
        if (!_logged) { _logged = true; Core.Log(_shovel ? "digging with the game's shovel holes" : "no shovel found to dig with"); }
        return _shovel;
    }

    // The kind of ground the game says is under a point (sand, dirt and snow dig differently), when it can tell.
    public static int Layer = 0;

    public static float Spread = 0.55f;

    // Off: the game's hole prefab only takes shape through the shovel's own dig routine (a bare copy of it is dropped by
    // the dig manager, and the shovel's helper places it at its prefab's origin). Kept for when that route is found.
    public static bool Enabled = false;

    // One bite of the bucket at a point of the ground, its teeth facing dir.
    public static bool Dig(Vector3 at, Vector3 dir)
    {
        if (!Enabled) return false;
        var shovel = Shovel();
        if (!shovel) return false;
        try
        {
            var defs = shovel._terrainDigObjectDefSet;
            var def = defs.FindOrFirst(Layer);
            var prefab = def?.GetDigNodePrefab();
            if (!prefab) return false;
            if (dir.sqrMagnitude < 0.01f) dir = Vector3.forward;
            var side = Vector3.Cross(Vector3.up, dir).normalized;
            foreach (var off in new[] { Vector3.zero, side * Spread, -side * Spread })
            {
                var p = at + off;
                p.y = Core.TerrainY(p);
                var rot = Quaternion.LookRotation(dir, Vector3.up);
                shovel.CreateTerrainDigHole(prefab, out p, out rot);
                Dug++;
            }
            return true;
        }
        catch (Exception e) { Core.Err(e); return false; }
    }
}
