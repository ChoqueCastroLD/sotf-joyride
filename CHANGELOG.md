# Changelog

## 1.0.11
- Works on dedicated servers. Before, the server refused to load the mod at all, so nothing could be driven there. Install it on the server and on every player. The server keeps the vehicles, seats, fuel and outboard motors, saves them with the world, and runs Kelvin and Virginia when they ride along; whoever drives still steers on their own machine.
- Console: `joyride_goto` and `joyride_fuel` say they need a player instead of failing when typed on a server.

## 1.0.10
- Performance: removed a stutter of about 150 ms every 20 seconds. The mod searched the whole world for loose outboard motors on a timer; it now notices them as they appear. Measured standing still on the beach: 1% low from about 21 to 33 fps, worst frame from about 150 ms to 52 ms.

## 1.0.9
- An outboard motor carried by a player who leaves the game is now put down where they last stood, so anyone can pick it up again.
- A motor carried when the game is saved now lies on the ground at the carrier's feet after loading, instead of turning up somewhere else on the island.
- The controls box on screen is lighter on performance while seated or carrying a motor.
