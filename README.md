# Joyride

![The vehicles of Joyride](screenshots/1-all-vehicles.png)

Drive the vehicles you find around the island in Sons of the Forest. The excavators, the old boats, the stranded yachts and the horse trailers are no longer scenery: walk up to one, press **E**, and take it for a ride. Bring your friends, Kelvin and Virginia along.

Nothing is added to the map. Every vehicle is one the game already placed, right where you have always seen it. Wrecks that are only scenery (the abandoned golf carts, the broken kayaks and wooden boats) stay scenery.

## What you can drive

| Vehicle | Where | Seats | Fuel | Notes |
|---|---|---|---|---|
| Excavator (13) | Dig sites and maintenance areas | 1 | Yes | On tracks, turns on the spot. Knocks trees down. Working arm. Can pull a horse trailer |
| Old boat (15) | Beaches and lake shores | 3 | Yes | Gets an outboard motor on the transom. Push it into the water first |
| Yacht (2) | Stranded on the north-west beaches | 4 (the wheel and the cockpit bench) | Yes | Backs itself off the sand. Walk the deck while it sails |
| Horse trailer (8) | Near the roads | 4 | No engine | Hitch it to an excavator and tow your crew |

## How it works

- **Get in**: look at a seat and press **E** (the hand icon). The first seat is the driver's. Press **E** again to get off.
- **Drive**: move keys to accelerate, reverse and steer. **Jump** is the brake.
- **Push**: stand at either end of a vehicle with nobody in it and press **E** to shove it. This is how a beached boat gets to the water.
- **Fuel**: engines burn fuel. Vehicles are found with a little left in the tank. Refill with **vodka bottles**: with some in your inventory, look at the side of the vehicle (the bottle icon) and press **E**. One bottle is a quarter of a tank. A slim gauge slides onto the bottom of the screen while you are in a vehicle with a tank, or about to fill one: it turns amber when low and pulses red when nearly dry.
- **Boats** only run in water deep enough to float them. They carry their way when you let go of the throttle, bank into their turns and lift their nose with speed. Run one onto a beach and it sticks: crawl it back off in reverse, or get out and push.
- **Deep water** stops tracks.

Your hands go where they belong: on the two joysticks of the excavator, on the wheel of the yacht, on the tiller of the boat's outboard, which swings as you steer while its propeller turns.

### The excavator's arm

Sit in the cab and press **Reload (R)** to switch between driving and working the arm. With the arm:

- **Left / right**: swing the cab.
- **Forward / back**: lower and raise the boom.
- **Primary action**: close the bucket. **Secondary action**: open it.

The hydraulic rams follow the boom and the arm, and the tracks run under it, each side at its own speed. The bucket knocks down the trees it touches, hurts whatever it lands on, breaks furniture and small structures, and a creature it closes on is carried in the bucket until you open it. Let go from high up and the fall does the rest.

### Towing

Park an excavator with its back to the drawbar of a horse trailer (its rounded nose), look at that end of the trailer and press **E** to hitch it. Its wheels roll as you pull it. Up to four people ride inside. Press **E** on the hitch again to let it go.

### Kelvin and Virginia

When you get into a vehicle with a seat to spare, a companion standing close climbs in and rides with you. They get off when the last player does. If you want a seat one of them took, just take it: they move over.

## Multiplayer

Works in co-op: **everyone needs the mod**. Any player can drive, ride, push, refuel, hitch a trailer or work an excavator. Whoever drives decides where the vehicle goes and everyone else sees it move, arm, outboard and hands included; the host keeps track of seats, fuel and what happens to creatures and trees. Vehicles stay where you leave them and are saved with the world (by the host).

## Good to know

- Vehicles can run creatures over. Companions are only bumped.
- A vehicle that was wedged into rocks or bushes where the game left it can drive out of them.
- The yacht's two wheels turn together with the helm, and your hands go round with them.
- Console commands: `joyride_status`, `joyride_goto <excavator|trailer|oldboat|yacht>` (teleports you next to the nearest one), `joyride_fuel` (fills the nearest tank).

## Install

1. Install [RedLoader](https://github.com/ToniMacaroni/RedLoader).
2. Unzip the release into the game folder, so that `Mods/Joyride.dll` and `Mods/Joyride/manifest.json` are in place.

## Build

```
dotnet build -c Release
```

The project expects the game in the default Steam folder; pass `-p:GameDir="..."` otherwise. The release zip is written to `ReleaseBuild/Joyride.zip`.

## License

MIT. See [LICENSE](LICENSE).
