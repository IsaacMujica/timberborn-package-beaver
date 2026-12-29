# New models for beavers and bots

![Six models of our own: otter, raccoon, mole, hare, dragon and hen](pictures/samples.jpg)

Draw a body, save it as one `.glb` file, put it into your mod. That is all. Package Beaver finds its joints and copies all animations of the game's beaver onto it: about 60 for adults and 40 for kits, from walking to digging, swimming and sleeping. Hats and tools go along.

```
YourMod/
  manifest.json                 with LocalAI.BeaverKit in RequiredMods
  BeaverModels/
    Otter.glb                   the body for adults, and for kits, made smaller
    Otter.kit.glb               optional: a body of its own for kits
    Otter.body.json             optional: puts right what was guessed wrong
```

One in ten beavers then is an otter, and the kits that will be one already look like it. No code, no blueprint file and no Unity is needed.

**The easy way is the workshop**, a window in the game that makes the mod's folder, shows your model with every animation, and writes the text file for you: `WORKSHOP.md`. A body to begin with is in the folder `starter`, and the sample mod "Package Beaver sample: new models" has an otter, a dragon with wings and a hen.

To choose who gets it, write a look file (`MODDERS.md`) and give it the path: `"Body": "BeaverModels/Otter.glb"`, `"KitBody": "BeaverModels/Otter.kit.glb"`. Then only your look file counts, with its names, jobs and chance. `BodyPicture` puts another picture on the same model, so one model can have several colours.

Two mods may have a model with the same file name: each keeps its own, also in a look file. Only a path in your code (`Looks.AddBody`) has no mod, so give a model that you add by code a name with your mod's name in it.

Don't put the game's own beaver into your file, not even a changed one: it belongs to the makers of Timberborn, and a mod may not pass it on.

## The model

- **One picture.** A PNG or a JPEG inside the file, and a UV map. If your model has several, bake them into one.
- **Standing up**, with its arms hanging or a little away from the body, and the same left and right. Its middle is at x = 0.
- **Which way.** It looks towards +z in the file. Blender does that by itself when the body looks at you in the front view (towards -y). Models from Blockbench often look the other way: with a skeleton that is noticed, without one write `"Turned": true`.
- **Size.** Adults of the game are 0.53 tiles high. A body between 0.25 and 1.2 keeps its height, any other one is made as high as a beaver. `Height` sets it.
- **Corners.** The game's adult has 877. Up to 3,000 is fine; 16,384 is the most. Each animation needs room on the graphics card for every corner.
- **A closed trunk.** The joints are found by measuring the belly, so it may not have a hole there.

**In Blender**: File, Export, glTF 2.0. Format "glTF Binary (.glb)", Compression off. If the body was scaled, apply that first (Ctrl+A, Scale).

**In Blockbench**: File, Export, glTF, as a binary file. Give each group the name of a limb. Boxes keep their shape and turn around the pivot of their group.

## With or without a skeleton

![The practice body with its joints, and without](pictures/joints.jpg)

Without one, the joints are guessed from the shape. That works for bodies that are built much like a beaver. A thick body like a mole's or a very thin one like a hare's stretches visibly more then, so give those a skeleton.

A skeleton needs no animation and no exact weights. Its bones are known by their names, in any spelling: `Forearm.L`, `fore_arm_left` and `mixamorig:LeftForeArm` are the same.

| Limb | Words that are known |
|---|---|
| Hips | hip, pelvis, root, body, base, waist, belly |
| Chest | chest, spine, torso, rib, breast, upper body, shoulder, collar |
| Head | neck, head, skull, nose, snout, jaw, mouth, teeth, ear, eye |
| Arm, forearm, hand | arm, front leg; forearm, lower arm, elbow; hand, wrist, finger, thumb, front paw |
| Thigh, shin, foot | thigh, upper leg, leg; shin, calf, lower leg, knee; foot, ankle, toe, heel, paw |
| Tail | tail |

A bone with an unknown name goes with the bone it hangs on.

**Wings, second tails, more legs.** A bone with one of these words is a part that beavers don't have, and it moves by itself, with all the bones that hang on it:

| Words | How it moves |
|---|---|
| wing | Beats when the beaver jumps, flies or swims, and is folded along the back otherwise |
| antenna, feeler, whisker, hair, mane, fin, crest, plume, feather | Sways a little |
| scarf, ribbon, cape, cloak, tentacle, rope, chain, tassel, braid, trunk | Hangs down and swings |

A second tail swings on its own, and a second pair of legs or arms steps along with the first.

## Hats and tools

A hat sits on the top of the head, a backpack behind the back and tools between the hands, larger or smaller with the body. If one sits wrong, put an empty object where it belongs, before you export, and call it `hat`, `backpack` or `tools`. Or move it in the text file.

As with the game's beavers, kits wear no hats.

## Animations of your own

Animations in your file take the place of the copied ones. An animation called `Walk`, `walking` or `Otter_walk` plays wherever the game's beaver walks. You only draw those that you want to be different, all others are still copied. They are read at 24 frames a second, so two seconds are 48 frames, and need a skeleton or moving parts. A kit that is made from the adults' file doesn't use them, because its shape is another one.

The game's names for adults:

`idle`, `idle_cleaning_face`, `idle_tapping_tail`, `idle_watching`, `idle_infected`, `idle_underwater`, `walk`, `walk_box`, `walk_bucket`, `walk_log`, `walk_infected`, `run`, `run_down`, `run_up`, `swimming`, `swimming_box`, `swimming_log`, `swimming_infected`, `floating`, `floating_sleeping`, `sleeping`, `sitting`, `working`, `working_underwater`, `building`, `building_underwater`, `cut`, `cut_flipped`, `cut_underwater`, `cut_underwater_flipped`, `digging`, `dig_underwater`, `pushing`, `dancing`, `exercising`, `jumping`, `jumping_punching`, `jumping_stepping`, `massaging`, `scratching`, `showering`, `swinging`, `teeth_sharpening`, `detailing`, `piloting`, `flying`, `dying`, `death`, and those that begin with `Zipline`.

`run` is how a beaver walks when nothing slows it down, so change `run` together with `walk`.

## Animals that don't stand like a beaver

A hen, a snake or a horse can't do what a beaver does with its arms. Write `"Copy": false` into its text file, and only the animations in your file play. Eight are enough for everything that beavers do, and only `Stand` has to be there. When one is missing, the one in the last column plays.

| Animation | Also called | Plays when the beaver | Instead of a missing one |
|---|---|---|---|
| `Stand` | Idle, Rest | stands, looks around, dances | |
| `Walk` | Run, Move | walks and runs | `Stand` |
| `Swim` | Float | swims, floats, flies | `Walk` |
| `Sleep` | Lie, Death | sleeps, faints, dies | `Sit` |
| `Sit` | | sits, rides a zipline, gets a massage | `Stand` |
| `Eat` | Drink | sharpens its teeth, eats | `Work` |
| `Work` | Build, Dig | works, builds, digs, cuts trees | `Stand` |
| `Carry` | | walks with a load, pushes | `Walk` |

An animation with one of the game's names, such as `dancing`, still comes first. Kits are the same animal, only smaller.

New animations for the game's own beaver are something else: the mod Extra Animations and its tools are made for that, and `POSES.md` shows how Package Beaver bends the beaver without a model.

## The text file

`Otter.body.json` beside `Otter.glb`, and `Otter.kit.body.json` beside `Otter.kit.glb`. Write only what you need:

```json
{
  "Chance": 0.25,
  "Turned": false,
  "Height": 0.6,
  "Joints": { "Neck": [0, 0.33, 0.02], "Elbow": [0.12, 0.24, 0.03] },
  "Parts": { "Rucksack": "Still", "LongEar": "Sway", "Stump": "Hand" },
  "Hat": { "Position": [0, 0.02, -0.01], "Size": 0.9 },
  "Repairs": { "walk": { "Arms": 0.7 }, "sitting": { "Height": 0.03, "Hands": 0.04 } }
}
```

| Word | What it is |
|---|---|
| `Chance` | How many beavers have this body, from 0 to 1. Only without a look file. Usual: 0.1 |
| `Turned` | true turns the model round, false leaves it as it is. Usual: found from the skeleton |
| `Height` | In tiles, 0.1 to 2 |
| `Joints` | Where a joint is: to the side, up, to the front, in tiles, after the body has its height and stands on the ground. One side is enough, the other is the same. Names: `Hip`, `Waist`, `Neck`, `Nose`, `TailRoot`, `TailMiddle`, `TailEnd`, `Shoulder`, `Elbow`, `Wrist`, `Fingers`, `Thigh`, `Knee`, `Ankle`, `Toes` |
| `Parts` | What a bone is, by its name in your file. A limb: `Hips`, `Chest`, `Head`, `Arm`, `Forearm`, `Hand`, `Thigh`, `Shin`, `Foot`, `Tail`, `TailEnd`. Or a part of its own: `Still`, `Hang`, `Sway`, `Flap` (a wing that beats), `Fold` (a wing that stays folded) |
| `Hat`, `Backpack`, `Hands` | `Position` moves it by so many tiles, `Size` makes it larger or smaller, 0.1 to 5. `Hands` is for tools and what a beaver carries |
| `Copy` | false: only the animations in your file play, see above. Usual: true |
| `Repairs` | By the game's name of an animation, what is changed in its copy. `Arms`: how far they swing, 0 not at all, 1 as usual, 2 twice as far. `Height`: the body higher or lower, in tiles, -0.5 to 0.5. `Hands`: further apart or together, -0.2 to 0.2 |

## When something is wrong

`Player.log` has lines that begin with `[BeaverKit]` and the name of your file. They say how each bone was understood, what was guessed, and if the model was turned or made smaller. A file that can't be used is left out with the reason and what to do about it, and the beaver keeps its own body.

- **It looks backwards.** Write `"Turned": true`.
- **The skin stretches at a joint.** Give the body a skeleton, or put that joint right in `Joints`.
- **It floats, or a hand goes through the belly, in one animation only.** Repair that one in the workshop, or in `Repairs`.
- **An ear or a bag bends with the arm.** Give it a bone of its own, hanging on the right limb, or name it in `Parts`.

## Good to know

- The body doesn't show fur, marks, dye and shade of other looks, or what the game draws on its own fur: green contamination, wet fur, straps and bandages. The poses of a sick beaver are there.
- Poses (`POSES.md`) and pulling a cart are copied too. A thing in the hand of a pose stays where the game's hand is.
- The beaver stays the same for the game: where it walks, how fast it is, and where you click.
- The first beaver with a new body changes some seconds after the town has opened, because the animations are copied then, away from the game's own work. Each one is copied when it is first needed.
- **Bots.** A model in `BeaverModels` never goes to a bot by itself. Name it in a look for bots (`"Age": "Bot"`) or in the file of a new kind of bot (`BOTS.md`). A bot has fewer animations than a beaver, about 30, and its joints are found in the same way. In a bot's own animations use the bot's names from `ANIMATIONS.md`, such as `walk`, `walk_with_box` and `building`.
