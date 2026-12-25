# Torpedia Echo

Cave mapping mod for Torpedia. Fire a sonar torpedo into a cave and see its layout without sending a diver.

## Echo Tube

- Mounts on top of the hull only: it needs a hull block with open sea above it and a room below it.
- Needs power and a sailor to operate it, and its muzzle has to be under water to fire.
- Costs 8 alloys, 4 steel screws and 2 electronics.
- Holds up to 10 echo torpedoes. Load it by hand or with **Reload**.

## Echo Torpedo

- Crafted from 1 alloy and 1 electronics. Unarmed: it does no damage.
- With a sailor at the tube, right-click the tube, choose **Fire**, then left-click where the torpedo should go.
  Right-click or Escape calls it off.
- It steers around your own hull to that point, then runs straight on until it meets rock, the edge of the area or
  the end of its run, about 240 metres.
- It runs silent and passes through anything that swims. Where it hits rock, or reaches the end of its range, it sets
  off a sonar burst.
- Ripples run from the burst through every chamber and tunnel of a cave that opens within 12 metres of it, bouncing off
  the walls. The cave is mapped as they pass, and other caves stay hidden.
- The walls they strike light up and stay faintly lit for 40 seconds. What was mapped stays explored in your save.

## Requirements

This is a code mod, so it needs the [TorpediaML](https://github.com/TorpediaML/TorpediaML) mod loader. Start the game
with `TorpediaML.exe`. Started through `Torpedia.exe` alone, the game cannot load this mod.

## Install

1. Extract the `Echo` folder from the release zip into `Documents\My Games\Torpedia\Mods`, not the game folder. The
   result must be `Documents\My Games\Torpedia\Mods\Echo\mod.toml`.
2. Start the game with `TorpediaML.exe` and enable Torpedia Echo in the mod list.

## Licence

[MIT](LICENSE)
