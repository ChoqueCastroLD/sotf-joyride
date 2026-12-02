using UnityEngine;

namespace Joyride;

public enum Kind : byte { Cart, Excavator, Trailer, OldBoat, Dinghy, Kayak, WoodBoat, Yacht }

// What each kind of vehicle is: how it moves, how much fuel it holds, where people sit.
// Seats are fractions of the body (x: half width, y: full height, z: half length), so they fit any size of the model.
public sealed class Spec
{
    public Kind Kind;
    public string Label;
    // Scene object names (without the " (3)"), and whether it must be a streamed prop (AssetReferenceRenderable).
    public string[] Names;
    public bool Streamed;
    // Only meshes whose name contains this count for the footprint (an excavator's arm is not its footprint).
    public string Body;
    // The child that says where the vehicle really is (a yacht's root sits far away from its hull).
    public string Anchor;
    public bool Water, Engine = true, Tracks;
    public float Speed = 8, Reverse = 3, Accel = 4, Turn = 70;
    // Seconds of full throttle on a full tank.
    public float Tank = 420;
    // Water: how deep the water must be, and how low the hull sits in it.
    public float Draft = 0.5f, Sink = 0.15f;
    public Vector3[] Seats;
    public float[] Facing;
    // The nose of the model points the other way along its long axis.
    public bool Flip;
    // Seats given in metres from the bottom centre instead of fractions of the body (a yacht's cockpit).
    public bool Metres;
    // How deep a land vehicle may wade.
    public float Wade = 0.9f;
    // Aground: how fast a hull can drag itself, and how deep its keel digs in.
    public float Crawl = 0.5f, Keel;
    // Left as the game's scenery for now (its code stays: the trailer and the yacht may come back as something else).
    public bool Off;

    // The game's own sitting poses: at the wheel of a golf cart, beside the driver, or sat on something low.
    // (At a yacht's wheel you stand.)
    // Seats use the game's own vehicle poses (they hold while the body is off the ground): at the controls, or riding along.
    public string Pose(int seat) => Kind == Kind.Excavator ? "DrivingGolfCart" : Kind == Kind.Yacht && seat == 0 ? null : "PassengerGolfCart";

    public static readonly Spec[] All =
    {
        new()
        {
            Kind = Kind.Excavator, Label = "excavator", Names = new[] { "Excavator", "ExcavatorRaisedArm" }, Streamed = true, Body = "Bottom", Tracks = true,
            Speed = 3.2f, Reverse = 2.4f, Accel = 2.5f, Turn = 38, Tank = 360, Wade = 1.6f,
            Seats = new[] { new Vector3(-0.35f, 0.55f, 0.1f) }, Facing = new[] { 0f },
        },
        new()
        {
            Kind = Kind.Trailer, Off = true, Label = "trailer", Names = new[] { "HorseTrailerA" }, Streamed = true, Engine = false, Flip = true, Speed = 0, Reverse = 0, Turn = 0,
            Seats = new[] { new Vector3(-0.35f, 0.07f, 0.25f), new Vector3(0.35f, 0.07f, 0.25f), new Vector3(-0.35f, 0.07f, -0.35f), new Vector3(0.35f, 0.07f, -0.35f) },
            Facing = new[] { 90f, -90, 90, -90 },
        },
        new()
        {
            Kind = Kind.OldBoat, Label = "boat", Names = new[] { "OldBoat" }, Water = true, Flip = true, Speed = 9, Reverse = 2.5f, Accel = 3, Turn = 55, Tank = 480, Draft = 0.45f, Sink = 0.22f,
            Seats = new[] { new Vector3(0, -0.67f, -0.5f), new Vector3(0, -0.67f, -0.05f), new Vector3(0, -0.67f, 0.4f) },
            Facing = new[] { 0f, 0, 0 },
        },
        new()
        {
            Kind = Kind.Yacht, Off = true, Label = "yacht", Names = new[] { "YachtB", "YachtC" }, Water = true, Body = "YachtDistanceLOD", Anchor = "YachtDistanceLOD", Flip = true, Metres = true, Crawl = 1.6f, Keel = 2.3f,
            Speed = 11, Reverse = 3, Accel = 1.2f, Turn = 16, Tank = 600, Draft = 1.5f, Sink = 0.1f,
            // The wheel at the back of the cockpit, and its two benches.
            Seats = new[] { new Vector3(-1.78f, 5.05f, -8.05f), new Vector3(-1.9f, 5.0f, -5.3f), new Vector3(-1.9f, 5.0f, -6.0f), new Vector3(-1.9f, 5.0f, -6.7f) },
            Facing = new[] { 0f, 90, 90, 90 },
        },
    };
}
