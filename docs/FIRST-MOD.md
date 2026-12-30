# Your first change to beavers

Four small steps, no code and no pictures. At the end, three beavers in ten are blue, and some of them dance in their free time. A real mod to learn from follows below.

## 1. Make the mod's folder

In `Documents/Timberborn/Mods`, make a folder `MyMod` with this `manifest.json`. The last part says that your mod needs Package Beaver.

```json
{
  "Name": "My mod",
  "Version": "1.0.0",
  "Id": "MyName.MyMod",
  "MinimumGameVersion": "1.1.2.9",
  "Description": "Blue beavers that dance.",
  "RequiredMods": [
    {
      "Id": "LocalAI.BeaverKit",
      "MinimumVersion": "0.14.0.5"
    }
  ],
  "OptionalMods": []
}
```

## 2. Give some beavers a look

Save this as `MyMod/BeaverLooks/MyMod.Blue.blueprint.json`. `Chance` 0.3 is three beavers in ten.

```json
{
  "BeaverLookSpec": {
    "Id": "MyMod.Blue",
    "Chance": 0.3,
    "Dye": "#3B6EA8"
  }
}
```

## 3. Give some beavers a habit

Save this as `MyMod/BeaverRules/MyMod.Dancers.blueprint.json`. They dance in their free time, at most every 8 hours, and walk 5% faster.

```json
{
  "BeaverRuleSpec": {
    "Id": "MyMod.Dancers",
    "Chance": 0.3,
    "Bonuses": [ { "Id": "MovementSpeed", "MultiplierDelta": 0.05 } ],
    "Habit": { "Place": "FreeTime", "Animation": "Dancing", "Hours": 0.4, "EveryHours": 8 }
  }
}
```

## 4. Start the game and look

Switch on Harmony, Package Beaver and your mod, and open a town. If something doesn't show, turn on the developer mode (Alt + Shift + Z), press **Package Beaver: report to Player.log**, and read the lines with `[BeaverKit]` in `Player.log`.

# A real mod: Better Beavers

[Better Beavers](https://github.com/IsaacMujica/timberborn-better-beavers) changes how beavers look, and every look in it is one small file that Package Beaver reads. You can copy its way of working.

![Five Folktails workers with hats of their jobs](pictures/better-beavers-hats.jpg)

## A hat for a job

Cooks, bakers and millers of the Folktails wear this hat while they work there. `Workplaces` names the buildings, and `HatModel` is the hat's own model.

```json
{
  "BeaverLookSpec": {
    "Id": "DapperBeavers.Job.Cook.Folktails",
    "Factions": [
      "Folktails"
    ],
    "Age": "Adult",
    "Workplaces": [
      "Grill.Folktails",
      "Bakery.Folktails",
      "Gristmill.Folktails"
    ],
    "Priority": 10,
    "HatModel": "DapperBeavers/DapperBeavers.Job.Cook.Folktails.Model.blueprint"
  }
}
```

[This file on GitHub](https://github.com/IsaacMujica/timberborn-better-beavers/blob/main/mod/BeaverLooks/DapperBeavers.Job.Cook.Folktails.blueprint.json)

## A hat for beavers without a job

`NoJob` takes it off when the beaver finds work. All these hats share one `Group`, so nobody wears two.

```json
{
  "BeaverLookSpec": {
    "Id": "DapperBeavers.Free.Earmuffs.IronTeeth",
    "Factions": [
      "IronTeeth"
    ],
    "Age": "Adult",
    "NoJob": true,
    "Chance": 0.0625,
    "Group": "DapperBeavers.FreeHat",
    "Priority": 4,
    "HatModel": "DapperBeavers/DapperBeavers.Free.Earmuffs.IronTeeth.Model.blueprint"
  }
}
```

[This file on GitHub](https://github.com/IsaacMujica/timberborn-better-beavers/blob/main/mod/BeaverLooks/DapperBeavers.Free.Earmuffs.IronTeeth.blueprint.json)

## White paws

![Folktails beavers with different fur markings](pictures/better-beavers-fur.jpg)

`Mark` is a see-through picture that is drawn over the fur. `PictureSize` 512 saves memory on the graphics card.

```json
{
  "BeaverLookSpec": {
    "Id": "DapperBeavers.Fur.WhiteSocks.Folktails",
    "Factions": [
      "Folktails"
    ],
    "Chance": 0.0376,
    "Group": "DapperBeavers.Fur",
    "Priority": 10,
    "Mark": "DapperBeavers/DapperBeavers.Fur.WhiteSocks.Folktails",
    "PictureSize": 512
  }
}
```

[This file on GitHub](https://github.com/IsaacMujica/timberborn-better-beavers/blob/main/mod/BeaverLooks/DapperBeavers.Fur.WhiteSocks.Folktails.blueprint.json)

## A smaller beaver

No picture and no model, one number is enough.

```json
{
  "BeaverLookSpec": {
    "Id": "DapperBeavers.Size.Small.IronTeeth",
    "Factions": [
      "IronTeeth"
    ],
    "Chance": 0.15,
    "Group": "DapperBeavers.Size",
    "Priority": 2,
    "Size": 0.94
  }
}
```

[This file on GitHub](https://github.com/IsaacMujica/timberborn-better-beavers/blob/main/mod/BeaverLooks/DapperBeavers.Size.Small.IronTeeth.blueprint.json)

The names start with DapperBeavers because that was the mod's first name. The Id also decides which beavers get a look, so it never changes.

# Where to go next

- `MODDERS.md`: furs, marks, hats, bodies, habits, bonuses, and everything for code
- `MODELS.md`: an otter, a dragon or your own animal from one `.glb` file
- `POSES.md`: a wave, a yawn or a limp, and when they do it
- `BOTS.md`: your own bot with its own body, name, speed and needs
- `WORKSHOP.md`: try models and animations in the game
