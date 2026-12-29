# Package Beaver

A Timberborn mod with two sides. Players get a family book for their beavers. Modders get one shared way to change beavers, so that several mods can work on the same beaver.

[Steam Workshop page](https://steamcommunity.com/sharedfiles/filedetails/?id=3865357342) · [All my Timberborn mods](https://github.com/IsaacMujica/timberborn-mods)

**This is a tool pack, not the mod that changes your game.** It was made from [Better Beavers](https://github.com/IsaacMujica/timberborn-better-beavers), which needs it, and other mods can build on it too. For new hats, fur and tails, get Better Beavers. On its own, Package Beaver only adds the family book.

![A Folktails beaver with freckles and a leaf hat, both from the sample mod](pictures/1-folktails-freckles-and-leaf-hat.jpg)

## What it does for players

The panel of a selected beaver shows where it came from and its family. Folktails have parents, brothers and sisters, and children. Iron Teeth have the beavers who fed their breeding pod, the others from it, and the kits they helped to raise. A renamed beaver shows its earlier names, and a bot the building that made it. Names of the living can be clicked. The book starts on the day the mod is added.

![A beaver's panel with its birthday and parents. The lines about expertise and profession come from another mod](pictures/3-folktails-family.jpg)

![An Iron Teeth beaver's panel: who fed its pod, and who else came out of it](pictures/4-iron-teeth-family.jpg)

Everything else comes from the mods that use Package Beaver. With Mod Settings installed, each part can be switched off for all of them at once.

## Requirements

- Timberborn 1.1.2.9 or newer
- [Harmony](https://steamcommunity.com/sharedfiles/filedetails/?id=3284904751) 2.4.1 or newer
- Optional: [Mod Settings](https://steamcommunity.com/sharedfiles/filedetails/?id=3283831040) 1.1.1 or newer

**Safe to remove:** your town still loads, with everybody and every building in it. The looks and the family book are gone then. Remove the mods that need it too.

## For modders

Start with [docs/MODDERS.md](docs/MODDERS.md). The names of all animations are in [docs/ANIMATIONS.md](docs/ANIMATIONS.md).

- **Blueprint files, no code:** a look (fur, mark, dye, hat, thing on the back, another body, portrait; for bots too) or a rule (bonus, habit, a need switched off, a shorter shift, fewer injuries, a title) is one small file. Sample: `example/files`.
- **Code:** reference `BeaverKit.dll` and require `LocalAI.BeaverKit`. There is no source file to copy. Sample: `example/code`.

| Part | For |
|---|---|
| Looks | fur, marks, dye, hats, things on the back, portraits, or a model of your own in place of the beaver |
| Habits | what a beaver does by itself, before work, after work or in free time |
| Bonuses | the game's bonuses for single beavers, added up over all mods |
| Memory | text kept with a beaver in the save, also when a kit grows up |
| Family | parents, children, who fed the pod, life stories, also for the dead |
| Life | born, grew up, changed job or home, died; away and back |
| Work, Needs | working hours, refusing work, injuries; needs and wellbeing |
| Actions | scratching, bathing, wallowing, sweating or eating at your building |
| Moves, Panel | animations and a place for the body; a line in the panel |

![An Iron Teeth beaver with soot stripes and a pot hat, both from the sample mod](pictures/2-iron-teeth-soot-and-pot-hat.jpg)

## How it works

- **Sharing.** Fur, marks and dye are drawn once into one picture, which all beavers with the same combination share. Every mark is drawn; fur, hat, body and portrait have one winner, and the player's own pick comes first.
- **Families.** The game doesn't store parents. Package Beaver notes them at the moment of birth, and for pods it notes who brought the food. Up to 5,000 dead beavers are kept.
- **Patches.** The Harmony patches of a part are applied only when that part is used.
- **Faults.** A look, habit or line that throws an error is switched off until the next load and named in `Player.log`. The others go on.
- **Saves.** The keys are `BeaverKit.Looks`, `BeaverKit.Beaver`, `BeaverKit.PodFeeders` and `BeaverKit.Family`.

**Speed.** In one large town, its own work and the drawing of looks took 0.8% of a frame at game speeds 3 and 7. The cost in FPS wasn't measured.

## Settings

With Mod Settings installed. Everything is on by default.

| Setting | Default |
|---|---|
| Furs, marks, dyed fur, hats and things on the back, other bodies and sizes, portraits | on, one switch each |
| Each beaver keeps its fur after loading | on |
| Don't draw hats that are very far away | on, from 90 tiles |
| Graphics memory for beaver pictures | 256 MB |
| Write down families, show them in the panel | on |
| Habits, bonuses and rules, animations from other mods | on, one switch each |

The same page lists which mods want the same thing on a beaver, which one shows and which one gives way.

## Build

`./build.sh <the game's Managed folder> <output folder>`. It builds the kit and both samples. No game files are in this repository. `tests/` runs the built mod beside the game's own DLLs, outside the game.

Licence: MIT. Made with the help of AI: AI tools were used to write, test and document this mod.
