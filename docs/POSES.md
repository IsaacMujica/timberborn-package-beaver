# Animations of your own

You write positions, and Package Beaver bends the game's own beaver through them. There is no model or clip to make. Two small files are enough: a **pose** says how the body moves, a **moment** says when beavers do it. If your mod has a building, `BeaverActionSpec` (in `MODDERS.md`) can play a pose at its places.

A pose goes on top of what the beaver is doing. It isn't saved, so your mod can be removed at any time. One plays at a time: a place in a building and a cart come first, and a pose that is running isn't interrupted.

## A pose

`BeaverPoses/YourMod.Wave.blueprint.json`:

```json
{
  "BeaverPoseSpec": {
    "Id": "YourMod.Wave",
    "From": "Walking",
    "Seconds": 2,
    "Shakes": 5,
    "Keys": [
      { "At": 0 },
      { "At": 0.25, "RightHand": { "On": "Chest", "X": 0.235, "Y": 0.21, "Z": -0.065, "ShakeX": 0.045 }, "Head": { "Turn": 14 } },
      { "At": 0.75, "RightHand": { "On": "Chest", "X": 0.235, "Y": 0.21, "Z": -0.065, "ShakeX": 0.045 }, "Head": { "Turn": 14 } },
      { "At": 1 }
    ]
  }
}
```

| Line | What it is |
|---|---|
| `Age` | `Adult`, `Kit` or `Bot`. Left out: adults and kits. Bots need a file of their own |
| `From` | The game's animation underneath: `Standing`, `Sitting`, `Floating` or `Walking`. A pose from `Walking` keeps the steps, also when the beaver runs |
| `Seconds` | One round, from 0.5 to 10 |
| `Repeats` | true: the end runs into the beginning. Left out: it is over after one round |
| `Shakes` | How many times everything with a `Shake` goes to and fro in one round, at most 8 for each second |
| `Keys` | The positions, in order. `At` is from 0, the beginning, to 1, the end |
| `Things` | What it holds, see below |

**Two rules for keys.** A key without any part, like the first and last one above, lets go of everything. A key that leaves out one part passes that part by: it goes straight on to the next key that names it. Before the first key that names a part, the part is there already, and after the last one it stays: so give a hand that begins later `"On": "Free"` in the key where it still hangs. To let go of one hand while the head stays, write the hand with `"On": "Free"`.

Parts of a key. All numbers may be left out and are 0 then. Lengths are tiles for an adult, from -1 to 1, and a kit does the same in its own size. Turns are degrees.

| Part | Numbers |
|---|---|
| `RightHand`, `LeftHand` | `On`: what the hand goes with, `Chest`, `Mouth`, `Brow`, `Ground` or `Free`. From there `X` away from the middle (for both hands), `Y` up, `Z` forwards. `ShakeX`, `ShakeY`, `ShakeZ` |
| `Head` | `Nod` forwards, `Turn` to its right, `Tilt` to its right. `ShakeNod`, `ShakeTurn`, `ShakeTilt` |
| `Body` | `Lean` forwards, `Turn`, `Tilt`, `Roll` around the line from tail to head, and their `Shake`s. `X`, `Y`, `Z` move it and leave the feet where they are |
| `Tail` | `Up`, `Turn`, `Tilt`, and their `Shake`s |
| `RightFoot`, `LeftFoot` | `X`, `Y`, `Z`, `Toes` down, and `Swing`: how much of the game's own step is left, 1 for all, 0 for none. For a limp |
| `Move` | `X`, `Y`, `Z` of the whole beaver, and their `Shake`s |

### Something in its hand

```json
"Things": [ { "Model": "YourMod/YourMod.Cup.blueprint", "On": "RightHand", "Z": 0.02 } ]
```

`Model` is a blueprint of yours with a model in it, as for a hat. `On` is `RightHand`, `LeftHand` or `Mouth`. `X`, `Y`, `Z`, `Nod`, `Turn`, `Tilt` and `Scale` put it right. It stays upright like a cup; with `"TurnsWithHand": true` it turns with the hand like a knife. It is there only while the pose plays. If its model uses a material that only one faction has, make one pose for each faction: in the other town the pose would play without the thing, and `Player.log` names the material.

## A moment

`BeaverMoments/YourMod.Greeting.blueprint.json`:

```json
{
  "BeaverMomentSpec": {
    "Id": "YourMod.Greeting",
    "Pose": "YourMod.Wave",
    "When": "MeetsSomebody",
    "Chance": 0.3,
    "EveryHours": 6
  }
}
```

| `When` | Begins |
|---|---|
| `Walks` | while it walks. The pose must be from `Walking` |
| `Wanders` | while it has nothing to do |
| `GoesToBed` | on the way to bed. From `Walking` |
| `NeedIsLow` | while the need in `Need` is in the red: at 0 or below, the same moment as critical for thirst and hunger |
| `NeedIsFine` | once, when that need comes out of the red. Someone who fills it earlier never has this moment. Inside a building it waits until the beaver or bot comes out |
| `NearBuilding` | while it is within `Within` tiles (5 when left out) of one of `Buildings` with somebody inside. Not from `Walking` |
| `WakesUp` | in the morning, when it gets up. Not from `Walking` |
| `GetsJob` | when it gets a job |
| `LeavesWater` | when it comes out of the water |
| `MeetsSomebody` | when it walks past another one. From `Walking` |
| `BuildingFinished` | near a building that was just finished (8 tiles); `Buildings` may name which |
| `SomebodyDied` | near a beaver that died (5 tiles) |
| `Firework` | near a firework that goes up (20 tiles) |
| `WonderStarts`, `BadtideStarts`, `DroughtStarts`, `WorkBegins`, `WorkEnds` | in the whole town |

- **Nobody loses time.** A pose that isn't from `Walking` plays only for beavers that have nothing to do and stand about, or just before their work for `WakesUp`, `GetsJob` and `NeedIsFine`. In a moment it may take at most 3 seconds. If you want to see it every time, make it from `Walking`.
- Only beavers that the player can see and that are near enough do it, and only a few start in each frame.
- `Chance` is from 0 to 1, rolled each time the moment comes. `EveryHours`: the same beaver does it at most that often.
- `Factions`, `Age`, `Kinds` (kinds of bots, `BOTS.md`), `Names`, `Workplaces` and `NoJob` say who, as for looks.
- Instead of `Pose`, `"Animation": "BeaverAdult_idle_tapping_tail", "Seconds": 2` plays one that the game's model has. The names are in `ANIMATIONS.md`.

## When the game runs fast

Everything here follows the speed of the game. Above x3 a pose that plays once would be over before anyone sees it, so it doesn't start, and one that is running ends. Poses with `Repeats`, such as a limp, and the places in buildings go on. The player can switch this off in Mod Settings, or switch off all moments or all animations there. Then what a moment has started ends at once.

## From code

`Poses.Play(beaver, "YourMod", "YourMod.Wave")` for a moment that only you know, and `Poses.Stop`. False means that it can't play now, also because the game runs faster than x3 and the pose plays only once: go on without it. Every pose that isn't from `Walking` ends when the beaver walks away, so keep it where it is, for example with `Habits.Wait`. `Poses.PlayNear(place, tiles, "YourMod", pose)` asks everybody near (it is no moment, so the player's switch for moments doesn't count for it), `Poses.Has` and `Poses.Playing` tell, and `Poses.SetShown("YourMod.", false)` hides all your moments and actions for a switch in your own settings.

## When something is wrong

A file that can't be used is left out with one line in Player.log that says why; the others go on. "Package Beaver: report to Player.log" in the developer panel says how many poses and moments there are and how many beavers play one.
