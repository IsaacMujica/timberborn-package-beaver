# Package Beaver (Beaver Kit) for modders

Package Beaver lets mods change beavers one at a time, and lets several mods share the same beaver. On its own it only keeps the family book. It was called Beaver Kit while it was made: its Id (`LocalAI.BeaverKit`), DLL, namespace and file format keep that name.

Most of it needs no code: you write normal blueprint files, as everywhere in Timberborn. For the rest you call `BeaverKit.dll`. There is nothing to copy into your mod.

**New here?** `FIRST-MOD.md` makes a small mod in four steps, and shows how a real one, Better Beavers, does it.

| You want to | Use | Without code |
|---|---|---|
| Change how they look: fur, marks, dye, hats, things on the back, another body, portraits. Bots too | `Looks` | yes, a `BeaverLookSpec` file |
| Give them a new model that does all animations of the game | a `.glb` file in `BeaverModels` | yes, see `WORKSHOP.md` and `MODELS.md` |
| Let them do something by themselves | `Habits` | yes, a `BeaverRuleSpec` file |
| Make some faster, stronger, longer living | `Bonuses` | yes, a `BeaverRuleSpec` file |
| Keep something about each beaver in the save | `Memory` | |
| Know parents, children, where they came from, and their life story | `Family` | |
| Hear about births, growing up, jobs, homes, deaths; send somebody away | `Life` | |
| Say who works, when, and how dangerous it is | `Work` | a shorter shift, injuries: yes |
| Read or fill needs, read the wellbeing | `Needs` | needs off: yes |
| Play animations, put a body on a seat or a boat | `Moves` | as a habit: yes |
| Make new animations: wave, yawn, limp, hold a cup, for beavers and bots, and say when they play | `Poses` | yes, `BeaverPoseSpec` and `BeaverMomentSpec` files, see `POSES.md` |
| Make new kinds of bots: a body, a name, speed, load and needs of their own | `Bots` | yes, `BotKindSpec` files, see `BOTS.md` |
| Give them something to do at your building: scratch, bathe, wallow, sweat, eat | `BeaverActionSpec` | yes, that file is all |
| Show a line or a title in the beaver's panel | `Panel` | a title: yes |

This is the guide for version 0.14 (`Looks.ApiVersion` 10). New in it: the picture in the panel is a photo of the beaver itself, so your looks show there without any work. New in 0.13: kinds of bots (`BOTS.md`), new models for bots, and the line `Kinds`. New in 0.12: a workshop window in the game for models and animations (`WORKSHOP.md`), and animals that don't stand like a beaver. New in 0.11: a new model for beavers is one `.glb` file (`MODELS.md`). New in 0.10: your own animations and when they play (`POSES.md`), `Chance` and `InTurns` for actions, and `Moves.Push`.

# Looks

| Part | What it is | Who wins when two mods want it |
|---|---|---|
| Fur | A whole fur picture | The player's pick, then the higher `Priority`, then the newest one given |
| Marks | A picture drawn over the fur: freckles, stripes, paint | Nobody has to: all are drawn, the higher `MarkOrder` on top |
| Dye | One colour over fur and marks | The newest one given. When it ends, the one before it shows again |
| Shade | A lighter, darker or redder coat. It draws no picture, so it costs no memory | As for fur |
| Size | A slightly smaller or larger beaver, only to look at | As for fur |
| Hat | A thing on the head, adults only | As for fur, but the hat of a beaver's job always shows first |
| Back | A thing on the back, such as a cape or a quiver, adults only | As for fur, but what the game puts there always shows first: the bags of haulers and gatherers, and the builder's hammer |
| Body | Another model in place of the beaver's own | As for fur |
| Portrait | The picture in the beaver's panel. Without one, Package Beaver takes a photo of the beaver with all its looks on, bots too, in the light of the game's day | As for fur. A contaminated beaver keeps the game's green one |

Marks, dye and shade cover the fur only. Work clothes and bandages stay as they are and lie on top.

## Two ways to connect, for all parts

### 1. Blueprint files, no code

One file per look, in any folder of your mod, for example `BeaverLooks/MyMod.Freckles.blueprint.json`. Start the file's name with your mod's name too: two mods with a file of the same name can stop the game. A full mod is in `example/files`.

**With or without Package Beaver.** List `LocalAI.BeaverKit` in `RequiredMods` when your mod is about beavers. When the looks are only an extra, put it in `OptionalMods`: without Package Beaver the game skips the file with a line in the log. That holds only for a file of its own. Never put these specs into a building's blueprint, because there an unknown spec stops the game.

```json
{
  "BeaverLookSpec": {
    "Id": "MyMod.Freckles",
    "Factions": [ "Folktails" ],
    "Chance": 0.4,
    "Mark": "MyMod/Freckles"
  }
}
```

Pictures are paths from your mod's root without the ending, so this one is `MyMod/Freckles.png`. Only `Id` and one thing to show are needed.

| Line | Meaning | When left out |
|---|---|---|
| `Id` | Unique name. Start it with your mod's name. No `\|` in it. It is saved, so never change it | needed |
| `Factions` | `Folktails`, `IronTeeth` or a modded one | all |
| `Age` | `Adult`, `Kit` or `Bot` | adults and kits, where there is something to show. Never bots |
| `Kinds` | Kinds of bots by their `Id`, see `BOTS.md`. Then the look is for bots, and `Age` can be left out | every bot, with `"Age": "Bot"` |
| `Chance` | 0 to 1. The same beaver always gets the same answer, so nothing changes at the next load | 1 with `Names`, `Workplaces` or `NoJob`. Otherwise 0: only code gives it |
| `Names` | Beavers with one of these names. Capitals don't matter | any |
| `Workplaces` | Template names, such as `Inventor.Folktails`. Shown while the beaver works there | any |
| `NoJob` | `true`: only adults without a workplace. It comes and goes with the job. Not together with `Workplaces` | everybody |
| `Group` | A beaver has one look of a group at a time | no group |
| `Priority` | For fur, shade, size, hat, back, body and portrait | 0 |
| `Fur`, `KitFur` | Fur picture for adults and for kits. Their bodies use different layouts, so make two | none |
| `Mark`, `KitMark` | See-through picture for adults and for kits | `KitMark`: the same as `Mark` |
| `MarkOrder` | Higher is on top | 0 |
| `Dye`, `DyeStrength` | `#RRGGBB`, and 0 to 1 | strength 0.38 |
| `Shade` | `#RRGGBB`, multiplied into fur, marks and dye, for adults and kits. White changes nothing, so it can only darken or tint | none |
| `Size` | 0.8 to 1.2, for adults and kits. Hat, tools and another body follow. Speed, seats and the place to click stay | the game's size |
| `PictureSize` | 256 to 1024: the largest side of the picture drawn for this `Mark` or `Dye`. 512 needs a quarter of the memory of 1024, and the fur gets softer from close by. When a beaver has several marks, the largest number counts, and a mark without this line counts as 1024 | 1024 |
| `Hat` | An `AttachmentId`, see below | none |
| `HatModel` | Path of a blueprint file with your own hat in it, see below. Not together with `Hat` | none |
| `HatPosition`, `HatRotation`, `HatScale` | Where it sits, from the head's bone: `{ "X": 0.0, "Y": 0.0, "Z": 0.0 }`, and one number for the size | 0, 0 and 1 |
| `Back`, `BackModel`, `BackPosition`, `BackRotation`, `BackScale` | The same five for a thing on the back, see below | none |
| `Body`, `KitBody` | Path of a blueprint file with a model, see below | none |
| `BodyPicture` | Picture put on that model | what the model has |
| `Portrait`, `KitPortrait` | Square picture with `{ "isSprite": true }` in `<name>.png.meta.json` | none |

**A hat of your own.** `HatModel` is the path of a blueprint file with a `TimbermeshSpec`, written like the one for another body below. It needs no AssetBundle. Put the model in the space of the head's bone: up is +Y, the snout is +Z, one unit is one tile, and the top of the head is at 0. The game's farmer hat goes from (-0.13, -0.05, -0.17) to (0.13, 0.05, 0.12). The hat of a beaver's job shows first, and yours comes back when that one goes. For a job without a hat, use it with `Workplaces`.

**Hats and speed.** All of this goes for things on the back too. Package Beaver doesn't draw hats further than 90 tiles from the camera, and beyond half of that they throw no shadow. This works by itself for every `Hat` and `HatModel`; the player can change the distance or switch it off. All hats of one file share one mesh and one material, and a hat is made when its beaver first wears it. So never change the material of a hat from code: that would change it for all of them. Keep your part small too: one material for each hat, and few triangles.

The game draws only the front of a face. If a model of yours looks inside out, turn the order of its corners round.

**A thing on the back.** `Back` and `BackModel` work like `Hat` and `HatModel`. The bone of the back is tilted, so give your model `"BackRotation": { "X": 47.7, "Y": 180.0, "Z": 0.0 }`: then up is +Y and the snout is +Z again, and 0 is where the bone is, just behind the back. Seen from there, the fur of a standing beaver ends at these places, in tiles:

| Height | -0.10 | -0.05 | 0 | 0.05 | 0.10 |
|---|---|---|---|---|---|
| Fur ends at z | -0.05 | -0.02 | 0.03 | 0.06 | 0.10 |

Keep everything a little behind that line. The game's own bags are there for `Back` without an attachment of yours: `GathererBackpack` is one. The player switches things on the back with the hats.

**A hat of the game.** Add the thing to the game's own beaver file, then name it in `Hat`. The file must be at `Characters/Beaver/BeaverAdult.blueprint.json` in your mod's root. In any other folder, `Blueprints/` too, the game takes it for a new file and your hat is never found.

```json
{
  "TemplateAttachmentsSpec": {
    "Attachments#append": [
      {
        "AttachmentId": "MyMod.StrawHat",
        "Prefab": "Characters/Beaver/Attachments/FarmerHatBeaver.Folktails",
        "Parent": "#Head",
        "Position": { "X": 0.0, "Y": 0.0, "Z": 0.0 },
        "Rotation": { "X": 0.0, "Y": 0.0, "Z": 0.0 },
        "Scale": { "X": 1.0, "Y": 1.0, "Z": 1.0 },
        "CreateInstantly": false
      }
    ]
  }
}
```

**Another body.** The easy way is one `.glb` file: see `MODELS.md`. It brings no animations, because the game's are copied to it. The rest of this part is for a model made with the game's own tools. `Body` then is the path of a blueprint file of your mod, with the ending `.blueprint`, such as `MyMod/MyMod.Mouse.blueprint`:

```json
{
  "Children": {
    "Model_Preserved": {
      "TimbermeshSpec": { "Model": "MyMod/Mouse.Model" }
    }
  }
}
```

- **Animations.** Your model brings its own clips. Name them like the beaver's (`docs/ANIMATIONS.md`) with your own word in front: `Mouse_walk`, `Mouse_idle`. When one is missing, the nearest takes its place: `walk_log`, then `walk`, then `idle`. So `idle` and `walk` are enough to begin with. Speed and length follow the beaver. A model without clips simply goes where the beaver goes.
- **What stays the beaver's:** where it walks, the place you click, and the bones. Hats, tools and backpacks hang on the bones of the unseen body, so on a much smaller model they float.
- **What the other body doesn't show:** fur, marks, dye and shade, green contamination, wet fur, work straps, bandages and tail pictures.
- **Cost.** Each one is a second animated model, so give it to some beavers, not to all.
- The model's materials must be ones that the faction in play has. A wrong name switches the look off.

**Bots.** `"Age": "Bot"` makes a look for bots only. A `Body` from a `.glb` file works as for beavers (`MODELS.md`). They have the same two bones, but another shape and no fur, and a hat made for beavers sits tipped back on them, so give it a rotation of its own: `Dye`, `Shade`, `Size`, `Hat` and `Back` work at once, a `Mark` or `Fur` needs a picture made for the body of that faction's bot, and a portrait of your own does nothing: their picture is always a photo. Try each one in the game. For a look from code, call `Looks.AllowBots(id)` after you added it.

### 2. Code

For what a file can't say. Reference `BeaverKit.dll` with `Private="false"` and list `LocalAI.BeaverKit` in `RequiredMods`. A full mod is in `example/code`.

```csharp
using BeaverKit;

public void Load()   // a singleton of yours in the Game context
{
    Looks.AddMark("MyMod.BluePaint", beaver => MyPicture(), group: "MyMod.Paint");
}

Looks.Give(beaver, "MyMod.BluePaint", days: 0.5f);
```

Later versions only add calls, and those that are here stay as they are, so your mod doesn't have to be built again. Name the oldest version that has what you use in `MinimumVersion`.

## The calls of Looks

Call them on the main thread. A beaver argument may be any component of the beaver.

| Call | What it does |
|---|---|
| `AddMark`, `AddFur`, `AddDye`, `AddShade`, `AddSize`, `AddHat`, `AddHatModel`, `AddBack`, `AddBackModel`, `AddBody` | Adds a look that only code gives. Do it in `Load()`. All are forgotten when the town closes |
| `AllowBots(id)` | Lets bots have a look that you added by a call |
| `SetShown(idStart, shown)` | Hides every look whose id starts with this text, files too, or shows it again. For a switch in your own settings. Call it at any time, also in the main menu: it holds until the game is closed. A hidden look counts as not there, but nobody loses what was given |
| `Give(beaver, id, days)` | Gives a look. False for a bot, unless the look is for bots. `days` may have a fraction, and 0 means for good. Saved, and kept when a kit grows up |
| `Pick(beaver, id)` | The same for something the player chose. It comes before every priority |
| `Take(beaver, id)` | Takes a given look away |
| `Has`, `InGroup`, `DaysLeft` | What was given to this beaver |
| `All(beaver)` | Every look of this beaver, also from files, also covered ones |
| `Exists(id)`, `Remove(id)` | Whether a look is there for the faction in play; takes it out for this town |
| `IsOn(part)` | False when the player switched this part off in the settings. Ask before your panel promises a colour |
| `Changed` | A given look came, went or ended. Add your listener again in each `Load()` |
| `Report()` | Who wears what, and which looks had to give way |

# Rules in a file

For everything that some beavers are like or do, without code. One file per rule, for example `BeaverRules/MyMod.Dancers.blueprint.json`. One or more of the things in the table below.

```json
{
  "BeaverRuleSpec": {
    "Id": "MyMod.Dancers",
    "Factions": [ "Folktails" ],
    "Chance": 0.3,
    "Bonuses": [ { "Id": "MovementSpeed", "MultiplierDelta": 0.05 } ],
    "Habit": { "Place": "FreeTime", "Animation": "Dancing", "Hours": 0.4, "EveryHours": 8 }
  }
}
```

`Id`, `Factions`, `Age`, `Kinds`, `Chance`, `Names`, `Workplaces` and `NoJob` are as for looks, but a rule without any line about who is for every beaver. Bots follow only rules with `"Age": "Bot"` or `Kinds`, and only what a bot has: bonuses, the needs of bots, and habits with an animation of their own body.

| Line | Meaning |
|---|---|
| `Bonuses` | As in the game's own files. All mods add up |
| `NeedsOff` | Ids of needs that stand still and count nothing |
| `WorkShare` | Free after this part of the shift: 0.8 is the first 80% |
| `InjuryFactor` | 0.5 is half the chance to get hurt at work |
| `TitleLocKey` | A text of your `Localizations`, shown behind the age in the panel |
| `Habit` | `Place` is one of the habit places below. The names for `Animation` are in `ANIMATIONS.md` |

# Habits

A beaver asks one thing after the other what to do next, and the first that wants the turn gets it. A habit gets a named place in that list. Dying, thirst and other urgent needs come before all of them.

| Place | Asked |
|---|---|
| `BeforeWork` | before work. Work waits, so keep it short and rare |
| `AfterWork` | when there is no work, before food, fun and sleep |
| `FreeTime` | when they would only wander around |

```csharp
Habits.Add("MyMod.Watch", Habits.AfterWork,
    who: beaver => Memory.Get(beaver, "MyMod.Watcher") != null,
    act: agent => Habits.Play(agent, "BeaverAdult_idle_watching", 0.3f),
    everyHours: 6);
```

- `who` is asked often, for every beaver. Look at something you know already; don't search there.
- `act` starts something and returns the game's `Decision`. `Play`, `WalkTo`, `GoInside` and `Wait` do that for you, and pass the turn when it can't be done. With `comeBack: true` your habit is asked again when it is over, for the next step.
- With `everyHours` a beaver does it at most that often. The first time is spread out, so they don't all stop at once.
- When it throws, this habit alone goes off until the next load, with a line in `Player.log`.

A job of a building is no habit: use the game's `WorkplaceBehavior`.

# Memory

A text under a key of yours for each beaver or bot. It is saved, and a kit takes it along when it grows up. `Set`, `Get`, `SetIfEmpty` (for data from an older version of your mod), `With(key)` for everybody who has one, `OnGrowUp(key, change)` to change it at that moment, and `Keep(key)` to have it in the family book after death, for `GetById`. When your format may change, start the text with a version, like `2|...`. Texts stay in the save while your mod is missing.

# Family

`Family.Of(beaver)` gives a `Person`: id, name, origin, birth place, days of birth, growing up and death, parents and carers. With it: `Parents`, `Children`, `Siblings`, `Ancestors`, `Descendants`, `Generation`, `Relation(a, b)` (a word such as `Parent`; `PodMate` when there is nothing closer), and for pods `Carers` (who brought the food) and `Raised`. The dead stay in the book, up to 5,000.

`person.Story` is its life so far, oldest first: each `LifeEvent` has a `Day`, a `Kind` (`Name`, `Home`, `Job`, `District`) and a `Text`, which is the new name, a template name such as `Lodge.Folktails`, the name of the district, or empty when it lost the thing. Day 0 means it was so before Package Beaver came. It keeps the last 24 lines, at most one a day of each kind and always its first name, and the stories of the last 500 dead.

`person.DiedOf` is why it died, see `Life.Died` below. `PodMates(person)` are those from the same breeding pod, and `MakerOf(bot)` is the template name of the building that made a bot, or null for older ones.

- The game keeps none of this. Whoever was there before Package Beaver has the origin `Earlier` and no parents.
- For a beaver from a pod the list of parents is empty, and the origin is `Pod`.
- Parents are known while the newborn is made, so before it gets its home.
- `Family.OriginOf(beaver)` is "Home", "Pod", "Founder", "Newcomer", "Earlier" or your own word. It is known in `Life.Born`. Null for bots. When the player keeps no family book, it is known for those who came since the town was opened, so in `Life.Born` always, and null for the others.
- Beavers that you bring into the town: `Family.Newcomers("MyMod.River", () => factory.CreateAdult(...))`.
- To take somebody living out of the town again, use `Life.DieAway(beaver, "...")` or the game's `Character.DestroyCharacter()`, never `EntityService.Delete`: only a death takes a beaver off the game's list of characters, and with a deleted one on it the game stops at the next change of a path.
- The player can switch it off. Then `Of` is null for new ones.

# Life

Add your listeners in `Load()`; they are forgotten when the town closes.

| Event | When |
|---|---|
| `Appeared` | once for everybody in each game, at loading too, and again for the adult when a kit grows up. **Set everything that isn't saved here** |
| `Born` | a new one: born, from a pod, a founder, a newcomer, a built bot. Not at loading |
| `GrewUp(kit, adult)` | both are still there |
| `Died` | exactly once: name, age, district, sentence, cause, whether there is a body. `Cause` is `Death.OfAge`, `Accident`, `WornOut` (a bot), `Away`, or the id of the need it died of, such as `Hunger`; empty when nobody knows. Bodies in a loaded town come again with `AlreadyDead`, unless their time is over. That happens while each body is set up, so a building from the same save may be ready before or after it: check both ways, or you care for one beaver twice |
| `BodyGone` | the body is taken away |
| `ChangedJob`, `ChangedHome`, `CameBack` | |

Also `Everybody`, `DaysLeft`, `HomeSince`, `IsKit`, `IsBot`, `IdOf`.

**One mod at a time:**

| Call | What |
|---|---|
| `AddAwayOwner`, `SendAway`, `BringBack`, `AwayWith` | A saved mark that a beaver is away with you. Habits leave it alone. It ends by itself when your building or your mod is gone. You still hide it and keep it busy yourself |
| `DieAway(beaver, sentence)` | It dies far away: no body. Don't call it from that beaver's own habit |
| `AddLastPlace(id, choose, priority)` | Where one goes on the day of old age: `DeathPlace.At(position)`, `DeathPlace.Here`, or null to pass |
| `KeepBody(body, owner, hours)`, `LetBodyGo`, `BodyHoursLeft` | `KeepBody` sets the time from now, so a small number makes it shorter. It goes when the time is over, also without your mod |

# Bonuses, Work and Needs

These are **not saved**. Set them in `Life.Appeared`, under a key of yours. Setting one again replaces it, and nothing stays behind when your mod is gone.

| Call | What |
|---|---|
| `Bonuses.Set(beaver, key, bonus, delta)` | 0.2 is 20% more; 0 takes it off. All mods add up |
| `Bonuses.Scale(beaver, key, bonus, factor)` | Scales the total of all; 1 takes it off |
| `Work.Refuse`, `Work.Allow` | Leaves its job at once and takes none, until every key allows it |
| `Work.SetHours(beaver, key, working)` | false is free time, true is working time, null is the town's hours. Free time wins |
| `Work.SetShare(beaver, key, share)` | Free after this part of the shift: 0.8 is the first 80%. 1 takes it off, and the smallest counts. No timer needed |
| `Work.ScaleInjuries(beaver, key, factor)` | 0.5 is half the chance to get hurt at work |
| `Needs.Fill(beaver, need, points)` | Adds points, or takes them with a number below 0. This one the game saves |
| `Needs.Switch(beaver, key, need, on)` | Off: it stands still and counts nothing |
| `Needs.Wellbeing`, `Points`, `WellbeingFrom`, `IsCritical`, `Of`, `Source` | Reading. `Source` says which mod's file a need is from, and `FromMods()` lists all needs that come from mods |

Bonus ids of the game: `MovementSpeed`, `WorkingSpeed`, `CarryingCapacity`, `LifeExpectancy`, `GrowthSpeed`, `CuttingSuccessChance`. New needs and the buildings that fill them stay in the game's own files.

# Actions at a building

Beavers can do more at your building than the game's own animations. One small file says where, and your building's file stays as it is:

```json
{
  "BeaverActionSpec": {
    "Id": "YourMod.ScratchPosts",
    "Buildings": [ "Gym" ],
    "Slot": "Scratch",
    "Action": "Claw"
  }
}
```

Put it in your mod as `BeaverActions/YourMod.ScratchPosts.blueprint.json`.

- `Buildings`: template names. `Gym` is for every faction, `Gym.Folktails` for one.
- `Slot`: the `SlotKeyword` of the places, as in your `TransformSlotInitializerSpec`. Left out, it is for all places of the building.
- `Stay`: only for a building with a store that beavers eat or drink from. There a portion is gone the moment they arrive, so they would leave before you see them eat. With `"Stay": 0.26` they stay at their place for that many hours after each portion, here one run of `Eat` (5 seconds at normal speed). At most 0.5. What a portion gives is the game's own; a meal takes a bit longer, so let the building hold enough beavers. While they wait, their place is taken.
- `Action`: one of these, or the `Id` of a pose of your own (`POSES.md`) that isn't from `Walking`.
- `Chance`: above 0 and up to 1, rolled for each visit. The others do what an earlier file says, or the game's own animation. So several files for one place give a mix.
- `InTurns`: true lets every second beaver of the building start half a round later, so two who sit together take turns, for example when they talk.

| Action | What the beaver does | Good stock `Animation` for the same place | Where the place should be |
|---|---|---|---|
| `Claw` | stretches up at a post and drags the front paws down in turns | `Scratching` or `ForcedIdle` | the front of the post .15 ahead, clear from .2 to .55 high |
| `Bathe` | sits in water, washes face, arm and belly | `Floating` | at the water, up to .05 below it. The beaver sits .15 lower than the place (a kit .09) |
| `Wallow` | lies on its back in mud, rolls and rubs its belly | `Floating` | up to .05 below the mud, or little of it is seen. It needs about .55 behind the place for the head, and .35 ahead |
| `Sweat` | sits with a heavy head and wipes its brow | `Sitting` | on a bench |
| `Eat` | stands and nibbles something it holds in both paws | `ForcedIdle` | on the floor |

All numbers are tiles from the place, and the beaver looks along its +z side. Adults and kits both have all five.

The stock `Animation` in your building's file is what players see without Package Beaver, when they switch these animations off, and for the first moment. So choose one that fits. Without Package Beaver the game leaves this file alone, with one line in the log, so your mod doesn't have to require Package Beaver. List it under `OptionalMods`.

There is no model or clip to make: Package Beaver bends the game's own beaver when the first one arrives. If two files are for the same place, the last one that wants the visit counts.

# Moves and Panel

`Moves.Place(beaver, owner, transform, animation)` puts a body on a seat, a sled or a boat until `Free`, also a dead one. It isn't saved. `Moves.Face(beaver, point)` turns it, and `Moves.Has(beaver, animation)` asks first. A name that a body doesn't have gives one line in the log and nothing else.

`Moves.Pull(beaver, owner, vehicle, ropeLength)` lets a beaver pull your cart or sled until `StopPulling`. The vehicle is a Transform of yours: it follows as on a rope of that many tiles, with its +z side to the beaver, and an adult leans forward with both arms back at the sides. Let the shafts or ropes of your model end at the hands: .14 to each side, .21 high and .08 behind the beaver, so at z = ropeLength - .08 of the vehicle. Kits and bots walk as usual in front of it. You send the beaver where it should go; Package Beaver only moves the vehicle and the body. It isn't saved, so pull again after loading. The animation is made from the game's own walk when somebody pulls for the first time; if the game changes its beaver, the vehicle still follows and the beaver just walks. It ends by itself when the beaver dies or a kit grows up, and while one mod pulls, another can't use `Place` on that beaver. The code sample has a sled to copy from (`Sleds.cs`): select a beaver and press "give the selected beaver or bot a sled to pull" in the developer panel.

`Moves.Push(beaver, owner, vehicle, ahead)` is the same for a wheelbarrow: its pivot stays `ahead` tiles (.6) in front of the beaver, and its +z side points away from it. While it walks, the beaver holds both hands out. Let the handles of your model end there: for an adult .12 to each side, .22 high and .27 in front of the beaver; for a kit .07, .19 and .15; for a bot .12, .21 and .29. `StopPulling` ends it.

`Panel.Add(id, beaver => text)` adds a line to the box that all mods share in the beaver's panel. Null gives no line. `Panel.AddTitle(id, beaver => text)` puts a short title behind the age: "Age: 12 · Keystone". It is asked every frame while the panel is open.

# Good to know

- **Pictures from code are shared.** `AddMark` and `AddFur` ask for the picture once for adults and once for kits, with the first beaver that wears it. Don't draw something for just that beaver: add one look for each picture. Keep the picture until the town closes, then destroy it yourself.
- **See-through edges.** Give the clear parts of a mark the same colour as the shape and only lower the alpha. Clear black gives a dark rim.
- **Memory.** Each different mix of fur, marks and dye is one picture on the graphics card, up to 1024 x 1024 and about 5 MB. Ten marks that go together freely make many mixes, so put them in a group. At the limit (256 MB, the player can change it) unused pictures go first, then new ones are drawn smaller.
- **When a look fails**, it alone is off until the next load, and `Player.log` has a line with `[BeaverKit]` and its id.
- **A missing mod**: what was given stays in the save and shows again when your mod is back. Without Package Beaver the save loads with stock beavers.
- **Bobingabout Script Pack** keeps furs by itself. When its scripts are there, also inside another mod, Package Beaver leaves the plain fur to them. Marks and dyes go on top of the fur that they give, also after a beaver gets a new name.
- **Two mods want the same**: the page of Package Beaver in Mod Settings lists it for the open town, with the name of the mod that shows and the one that gives way. A look from code is listed under the first word of its id.
- **To test**: developer mode has six buttons that start with "Package Beaver".

Not in this version: hats and things on the back for kits, whose bodies have no such bones; things on other places than head and back; and a panel for the player to choose looks.
