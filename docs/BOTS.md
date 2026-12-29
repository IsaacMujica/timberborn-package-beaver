# New kinds of bots

![The two bots of the sample mod: a porter for Folktails and a dasher for Iron Teeth](pictures/bots.jpg)

The game has one bot for each faction. With one file you get another kind: its own body, name, speed, load and needs. It comes out of the same factory, works like every bot, and needs no code.

`BotKinds/YourMod.Porter.blueprint.json`:

```json
{
  "BotKindSpec": {
    "Id": "YourMod.Porter",
    "Factions": [ "Folktails" ],
    "Makers": [ "BotAssembler" ],
    "Chance": 0.5,
    "NameLocKey": "YourMod.Porter.Name"
  },
  "BeaverLookSpec": {
    "Body": "BeaverModels/Porter.glb"
  },
  "BeaverRuleSpec": {
    "TitleLocKey": "YourMod.Porter.Title",
    "Bonuses": [
      { "Id": "CarryingCapacity", "MultiplierDelta": 0.5 },
      { "Id": "MovementSpeed", "MultiplierDelta": -0.15 }
    ]
  }
}
```

Half of all bots of the Folktails then are porters: they carry half as much again and walk a little slower. The sample mod "Package Beaver sample: new models" has this file, and one for Iron Teeth.

A look and a rule in the same file belong to the kind by themselves, so leave out their `Id`, `Factions` and `Age`. Both are optional, and all their lines work: `MODDERS.md` lists them, `MODELS.md` says how to make a body.

| Line | Meaning | When left out |
|---|---|---|
| `Id` | Unique name. Start it with your mod's name. It is saved, so never change it | needed |
| `Factions` | `Folktails`, `IronTeeth` or a modded one | all |
| `Makers` | Template names of the buildings that make it, with or without the faction: `BotAssembler` or `BotAssembler.Folktails` | every building that makes bots |
| `Recipe` | Id of a recipe. Only bots made with it are of this kind | any recipe |
| `Chance` | 0 to 1: how many of these bots are of this kind. The others stay as the game makes them, or go to other kinds | 1 |
| `NameLocKey` | A text of your `Localizations`, with `{0}` for the number: `Porterbot {0}` | the game's name |
| `OwnNeeds` | Ids of needs that only this kind has, see below | none |

- **Several kinds share.** Two mods with 0.5 each get half of the bots each. If all together want more than every bot, each gets its fair part.
- **Chosen by the player.** A kind with a `Recipe` comes before those without. Never add a second recipe to a building of the game that has only one, such as the Bot Assembler: every such building in a saved town would then stand without a recipe. Make a factory of your own with several recipes instead, and name the recipe here.
- **Never add a second file with a `BotSpec`.** The game allows only one for each faction and stops with two.

## A need of its own

1. Write a need file in your mod's `Needs` folder, like the game's `Need.Bot.Grease`, with `"CharacterType": "Bot"` and an `Id` of your own.
2. Add it to the needs of each faction, in `NeedCollections/NeedCollection.Folktails.blueprint.json` and the same for `IronTeeth`:

```json
{
  "NeedCollectionSpec": {
    "Needs#append": [ "YourMod.Resin" ]
  }
}
```

3. Name it in `OwnNeeds`. Package Beaver switches it off for all other bots, so it stands still and counts nothing there.
4. Fill it as the game does: with a good that has it in its effects, or with a building.

The opposite, a kind that does without one of the game's needs, is the line `NeedsOff` of the rule.

If your mod must work without Package Beaver too, leave this out: then every bot would have the need.

## More for one kind

`"Kinds": [ "YourMod.Porter" ]` in any other look, rule or moment (`POSES.md`) makes it for these bots only: a hat for a job, a wave of the hand. It works for a kind of another mod too.

## From code

| Call | What it does |
|---|---|
| `Bots.Kinds` | Ids of all kinds that this faction has |
| `Bots.KindOf(bot)` | Its kind. Null for the game's own bots and for beavers |
| `Bots.Of(kind)` | All living bots of that kind, with null those of the game |
| `Bots.SetKind(bot, kind)` | Makes it one of that kind, or with null one of the game's own. Look, bonuses and needs change at once, the name stays. False for a beaver or an unknown kind |

In `Life.Born` a new bot already has its kind and its name.

## Good to know

- The kind is saved with the bot. Without your mod it is a normal bot, and has its kind again when the mod is back. Without Package Beaver the town opens too, with normal bots; each keeps the name it was given.
- Bots that a developer's button makes have no kind. For a test let a factory finish one, or call `Bots.SetKind`.
- For the game all kinds are bots. Statistics count them together, and they live in the same way.
- Don't ship the game's bot or a changed one: make your own body, as for beavers.
