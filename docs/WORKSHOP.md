# The beaver workshop

A window in the game for new beaver models and new animations. It shows them before anybody in the town wears them, says what doesn't fit, and writes all files. You need no code and no Unity.

**Open it:** play a town, turn on the developer mode (Alt + Shift + Z) and choose **Package Beaver: open the beaver workshop** in its panel. Use a town that you don't mind changing. The town goes on behind the window, and you can select beavers while it is open. It reads the game's animations from the beavers in the town, so at least one adult has to live there, and a kit or a bot when you work on those.

At the top, choose your mod. Only mods in `Documents/Timberborn/Mods` are there, because Steam would write over a change in the others. Or type a name and press **Make it**: you get a new mod with a practice body.

![The practice body with its joints, and without](pictures/joints.jpg)

## Model

![The tab Model: a body with a point at each joint, and its size](pictures/workshop-model.jpg)

Your model on a small stage, with a point at each joint. **Adult**, **Kit** and **Bot** choose whose animations it gets; for the bot a bot has to live in the town.

- **Drag a point** to where the body should bend. The other side goes with it. Drag beside the body to turn the stage; the wheel makes it larger.
- **Height**, **Of 100** (how many beavers have it) and **turn it round** are below. A model with many more corners than the game's beaver gets a warning.
- **Save the file in Blender** and it is read again by itself, on the stage and on every beaver that wears it.
- When a file can't be used, the line at the bottom says why.

## Animations

![The tab Animations: the new body and the game's beaver dance side by side, with the list in colors](pictures/workshop-animations.jpg)

All animations of the game on your model, with the game's beaver beside it.

| Color | What it means |
|---|---|
| Green | It fits |
| Yellow | Have a look. The skin is stretched, or the body is a little off the ground |
| Red | It needs a repair |
| White | It comes out of your file |

The colors are measured, not judged by an eye: how far the skin is stretched and how far the body is from the ground. A hand that goes into the belly isn't found, so look at the ones that matter to you.

Click one to see it, and repair it with three sliders: **Arms swing**, **Higher** and **Hands apart**. If many are red, put the joints right first.

## New animation

![The tab New animation: a point at each part that can be dragged, and the line of time](pictures/workshop-new-animation.jpg)

A movement for the game's own beaver, kit or bot. It plays on new models too, except those with `"Copy": false`.

1. Type a name and press **Make it**, or open one that your mod has.
2. Choose what it starts from: Standing, Walking, Sitting or Floating.
3. Press **Play or stop**, pull **Now at** to a time, and drag a hand, a foot, the head, the body or the tail. A position is made there, with a green mark on the line. Between two positions the beaver moves from one to the next.
4. A hand can go with the chest, the mouth, the brow or the ground, so that it stays there when the body moves.
5. Choose when beavers do it, how likely it is and how often at most, and press **Save the moment**. For moments with a need or a building, write the file yourself: `POSES.md`.

One drag is one step for **Undo**. A file that you wrote yourself keeps everything in it that the window doesn't show, such as things in the hands.

## Try it

A model can be tried on a bot too: select one. Which bots wear it later is written in a file, see `BOTS.md`.

**On the selected beaver** and **On ten** show it in the town at once. A model stays on those beavers until you press **Take it off again**. An animation plays once, or until you press **Stop**; nothing of that is saved with the town. Time must run, at x3 or slower.

Moments, and how many beavers have a model, count from the next time that the town is loaded. A new mod is one of the game's mods after the next start of the game.

## Good to know

- The window is in English.
- Nothing is sent anywhere, and no file is written outside of your mod's folder.
- What it writes is explained in `MODELS.md` and `POSES.md`.
