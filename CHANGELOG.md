# Changelog

## 1.0.16
- Fixed: with something to pick up right at a vehicle, one press could pick it up and put you in the seat as well. The item goes first now.

## 1.0.15
- Runs only on the official RedLoader. On the Modstoke loader it now stays off and says so in the log: "This mod requires official RedLoader, you can install it using the SOTF Mods Launcher at https://sotf-mods.com/launcher".

## 1.0.14
- Dedicated servers: Kelvin and Virginia sit still while they ride along. Before, their minds kept running on a server and they kept trying to walk off while sitting in the seat. The same fix covers a creature hanging from an excavator's bucket. Only the server needs this version.

## 1.0.13
- Things lying on a boat's deck or a trailer's bed (stones, logs, anything you dropped there) now travel with it. Before, they stayed behind in the air and fell into the water.
- Multiplayer: a player who joins now sees every moved vehicle where it really is. Before, a vehicle could show back at the spot the game first put it.
- Servers: an excavator is no longer stopped by logs and other loose things lying on the ground (they belong to the server, so the driver's game could not push them).
- Servers: a vehicle someone else drives no longer throws loose things around or pushes them under the ground.
- Boats: in shallows where the real bottom lies below the terrain (reed beds), the hull stays afloat instead of being set down under the water.

## 1.0.12
- Multiplayer: a player joining asks the host again (a few times) until everything has arrived, instead of missing it when the first answer gets lost.
- Multiplayer: claiming a vehicle as a guest is sent again until the host confirms it.
- Multiplayer: pouring fuel as a guest can no longer be lost or counted twice; the can comes back if the host never answers.
- Multiplayer: fixed the "exception thrown while handling lost packet" errors that could fill the log during heavy network traffic.
- The host and every player need this version (the network messages changed).

## 1.0.11
- Works on dedicated servers. Before, the server refused to load the mod at all, so nothing could be driven there. Install it on the server and on every player. The server keeps the vehicles, seats, fuel and outboard motors, saves them with the world, and runs Kelvin and Virginia when they ride along; whoever drives still steers on their own machine.
- Console: `joyride_goto` and `joyride_fuel` say they need a player instead of failing when typed on a server.

## 1.0.10
- Performance: removed a stutter of about 150 ms every 20 seconds. The mod searched the whole world for loose outboard motors on a timer; it now notices them as they appear. Measured standing still on the beach: 1% low from about 21 to 33 fps, worst frame from about 150 ms to 52 ms.

## 1.0.9
- An outboard motor carried by a player who leaves the game is now put down where they last stood, so anyone can pick it up again.
- A motor carried when the game is saved now lies on the ground at the carrier's feet after loading, instead of turning up somewhere else on the island.
- The controls box on screen is lighter on performance while seated or carrying a motor.
