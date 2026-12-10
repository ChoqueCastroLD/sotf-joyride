# Joyride

![The vehicles of Joyride](screenshots/1-all-vehicles.png)

Drive the vehicles you find around the island in Sons of the Forest. The excavators and the old boats are no longer scenery: walk up to one, press **E**, and take it for a ride. Bring your friends, Kelvin and Virginia along.

Nothing is added to the map. Every vehicle is one the game already placed, right where you have always seen it. Wrecks that are only scenery (the abandoned golf carts, the broken kayaks and wooden boats) stay scenery.

## What you can drive

| Vehicle | Where | Seats | Fuel | Notes |
|---|---|---|---|---|
| Excavator (13) | Dig sites and maintenance areas | 1 | Yes | On tracks, turns on the spot. Knocks trees down. Working arm |
| Old boat (15) | Beaches and lake shores | 3 | Yes | Needs an outboard motor fitted to its transom. Push it into the water first |

## How it works

- **Get in**: look at a seat and press **E** (the hand icon). The first seat is the driver's. Press **E** again to get off.
- **Drive**: move keys to accelerate, reverse and steer. **Jump** is the brake.
- **Push**: stand at either end of a vehicle with nobody in it and press **E** to shove it. This is how a beached boat gets to the water.
- **Outboard motors**: an old boat only runs with a motor on its back. Loose outboards lie around the island, and the heavy cannibals who swing one as a weapon drop theirs when they die. Look at one and press **E** to pick it up: you carry it in both hands. Walk to the back of a boat and press **E** to fit it, or press **E** anywhere else to put it down. Taking anything else in hand drops it. A fitted motor can be taken off the same way.
- **Fuel**: engines burn fuel. Vehicles are found with a little left in the tank. Refill with **vodka bottles**: with some in your inventory, look at the side of the vehicle (the bottle icon) and press **E**. One bottle is a quarter of a tank. The machine's own screen shows how much is left: it turns amber when low and red, blinking, when nearly dry.
- **Boats** only run in water deep enough to float them. They carry their way when you let go of the throttle, bank into their turns and lift their nose with speed. Run one onto a beach and it sticks: crawl it back off in reverse, or get out and push.
- **Deep water** stops tracks.

While you drive, a small box above the minimap lists the controls that apply right now, with the keys you have bound, in your game's language. The machine shows the rest on itself: the excavator's cab monitor and a gauge on the outboard light up when you take the controls, with the mode, the fuel left and, on the excavator, where the arm stands.

Your hands go where they belong: on the two joysticks of the excavator, on the tiller of the boat's outboard, which swings as you steer while its propeller turns.

### The excavator's arm

Sit in the cab and press **Reload (R)** to switch between driving and working the arm. With the arm:

- **Left / right**: swing the cab.
- **Forward / back**: lower and raise the boom.
- **Primary action**: close the bucket. **Secondary action**: open it.

The hydraulic rams follow the boom and the arm, and the tracks run under it, each side at its own speed. The arm stops when the bucket meets the ground or something solid. The bucket knocks down the trees it touches, hurts whatever it lands on, breaks furniture and small structures, and a creature it closes on is carried in the bucket until you open it. Let go from high up and the fall does the rest.

### Kelvin and Virginia

When you get into a vehicle with a seat to spare, a companion standing close climbs in and rides with you. They get off when the last player does. If you want a seat one of them took, just take it: they move over.

## Multiplayer

Works in co-op: **everyone needs the mod**. Works on dedicated servers: install it on the server and on every player. Any player can drive, ride, push, refuel, carry and fit a motor or work an excavator. Whoever drives decides where the vehicle goes and everyone else sees it move, arm, outboard and hands included; the host keeps track of seats, fuel, motors and what happens to creatures and trees. Vehicles stay where you leave them and are saved with the world (by the host).

## Good to know

- Vehicles can run creatures over. Companions are only bumped.
- A vehicle that was wedged into rocks or bushes where the game left it can drive out of them.
- Console commands: `joyride_status`, `joyride_goto <excavator|oldboat>` (teleports you next to the nearest one), `joyride_fuel` (fills the nearest tank).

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
