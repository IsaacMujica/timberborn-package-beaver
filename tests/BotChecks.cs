using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using BeaverKit;
using Timberborn.BlueprintSystem;
using Timberborn.SerializationSystem;

/// <summary>Kinds of bots, and bodies for bots. Porter.glb is ours; here it also stands in for the game's bot, because it is put together in the same way.</summary>
internal static class BotChecks
{
    internal static IEnumerable<(string Name, Func<bool> Good)> All()
    {
        var samples = Path.Combine(CopyChecks.Here(), "..", "example", "models", "BotKinds");
        BotKind Kind(string id, string more = "", string faction = "Folktails") => BotKind.From(Read("{\"BotKindSpec\":{\"Id\":\"" + id + "\"" + more + "}}").GetSpec<BotKindSpec>(), faction, out _);
        string Chosen(IEnumerable<BotKind> kinds, string maker, string recipe, double luck) => BotKind.Choose(kinds, maker, recipe, luck)?.Id;

        yield return ("kinds: the factory and the chance decide", () =>
        {
            var half = new[] { Kind("A", ",\"Makers\":[\"BotAssembler\"],\"Chance\":0.5") };
            return Chosen(half, "BotAssembler.Folktails", "Bot.Folktails", .49) == "A" && Chosen(half, "BotAssembler.Folktails", "Bot.Folktails", .51) == null && Chosen(half, "BotAssemblerLarge.Folktails", "Bot.Folktails", 0) == null && Chosen(half, null, null, 0) == null;
        });
        yield return ("kinds: a recipe that the player chose comes first", () =>
        {
            var kinds = new[] { Kind("Any"), Kind("Named", ",\"Recipe\":\"My.Bot\"") };
            return Chosen(kinds, "M", "My.Bot", .3) == "Named" && Chosen(kinds, "M", "Bot.Folktails", .3) == "Any";
        });
        yield return ("kinds: several share the bots, and never more than all of them", () =>
        {
            var some = new[] { Kind("A", ",\"Chance\":0.2"), Kind("B", ",\"Chance\":0.3") };
            var many = new[] { Kind("A"), Kind("B"), Kind("C", ",\"Chance\":0") };
            return Chosen(some, "M", "r", .1) == "A" && Chosen(some, "M", "r", .4) == "B" && Chosen(some, "M", "r", .6) == null && Chosen(many, "M", "r", .4) == "A" && Chosen(many, "M", "r", .9) == "B";
        });
        yield return ("kinds: the same bot always gets the same one, and a half is a half", () =>
        {
            var half = new[] { Kind("A", ",\"Chance\":0.5") };
            var count = Enumerable.Range(0, 20000).Count(i => Chosen(half, "M", "r", LookRules.Roll(new Guid(i, 3, 4, 1, 2, 3, 4, 5, 6, 7, 8).ToString("N"), "BeaverKit.Kind")) != null);
            return count is > 9600 and < 10400;
        });
        yield return ("kinds: wrong lines get a word, another faction gets none", () =>
        {
            string Problem(string text, string faction = "Folktails") => BotKind.From(Read("{\"BotKindSpec\":" + text + "}").GetSpec<BotKindSpec>(), faction, out var problem) == null ? problem ?? "none" : "good";
            return Problem("{}").Contains("no Id") && Problem("{\"Id\":\"a\",\"Chance\":2}").Contains("Chance") && Problem("{\"Id\":\"a\",\"Factions\":[\"IronTeeth\"]}") == "none" && Problem("{\"Id\":\"a\"}") == "good";
        });
        yield return ("kinds: the number of the game's name goes into the new one", () => BotKind.NumberIn("Timberbot 12") == "12" && BotKind.NumberIn("Bolt") == "Bolt");
        yield return ("kinds: a look and a rule in the same file are for that kind alone", () =>
        {
            foreach (var (name, faction, other) in new[] { ("Porter", "Folktails", "IronTeeth"), ("Dasher", "IronTeeth", "Folktails") })
            {
                var file = Read(File.ReadAllText(Path.Combine(samples, $"BeaverKitSampleModels.{name}.blueprint.json")));
                var id = "BeaverKitSampleModels." + name;
                var look = Look.From(file.GetSpec<BeaverLookSpec>(), faction, null, null, out var wrong);
                var rule = Rule.From(file.GetSpec<BeaverRuleSpec>(), faction, out var bad);
                Who Bot(string kind) => new Who("s", "n", null, false, true, kind);
                if (wrong != null || bad != null || look.Id != id || look.Body != $"BeaverModels/{name}.glb" || rule.Id != id) return false;
                if (Look.From(file.GetSpec<BeaverLookSpec>(), other, null, null, out wrong) != null || Rule.From(file.GetSpec<BeaverRuleSpec>(), other, out bad) != null || wrong != null || bad != null) return false;
                foreach (var one in new Audience[] { look, rule }) if (!one.Takes(Bot(id)) || one.Takes(Bot(null)) || one.Takes(Bot("X")) || one.Takes(new Who("s", "n", null, false)) || one.Takes(new Who("s", "n", null, true))) return false;
                if (!File.Exists(Path.Combine(samples, "..", "BeaverModels", name + ".glb"))) return false;
            }

            return true;
        });
        yield return ("kinds: Kinds in a file of its own, and never for beavers", () =>
        {
            var rule = Rule.From(Read("{\"BeaverRuleSpec\":{\"Id\":\"r\",\"Kinds\":[\"A\"],\"NeedsOff\":[\"Grease\"]}}").GetSpec<BeaverRuleSpec>(), "Folktails", out var none);
            Rule.From(Read("{\"BeaverRuleSpec\":{\"Id\":\"r\",\"Kinds\":[\"A\"],\"Age\":\"Kit\",\"NeedsOff\":[\"Grease\"]}}").GetSpec<BeaverRuleSpec>(), "Folktails", out var problem);
            return none == null && rule.Takes(new Who("s", "n", null, false, true, "A")) && !rule.Takes(new Who("s", "n", null, false, true)) && problem.Contains("Kit");
        });
        yield return ("kinds: the texts of the samples are there in both languages", () => new[] { "enUS", "esES" }.All(language =>
        {
            var lines = File.ReadAllLines(Path.Combine(samples, "..", "Localizations", language + ".csv"));
            return Directory.GetFiles(samples).Select(file => Read(File.ReadAllText(file))).SelectMany(file => new[] { file.GetSpec<BotKindSpec>().NameLocKey, file.GetSpec<BeaverRuleSpec>().TitleLocKey }).All(key => lines.Count(line => line.StartsWith(key + ",")) == 1)
                && lines.Where(line => line.Contains(".Name,")).All(line => line.Split('"')[1].Contains("{0}"));
        }));

        byte[] Bytes(string name) => File.ReadAllBytes(Path.Combine(samples, "..", "BeaverModels", name + ".glb"));
        var bot = GlbFile.Read(Bytes("Porter"));
        var rest = bot.Corners.ToArray();
        var frames = CopyChecks.Turned(bot, 240).ToArray();
        ushort[] Clip(Vector3[][] all) => Halves.Pictures(rest, all, all.Select(frame => frame.Select(_ => Quaternion.Identity).ToArray()).ToArray()).Offsets;
        var read = new Lazy<GameRead>(() => new GameRead(rest, bot.Triangles.ToArray(), new Dictionary<string, ushort[]> { ["Bot_A-Pose"] = Clip(new[] { rest }), ["Bot_idle"] = Clip(frames.Take(200).ToArray()), ["Bot_walk"] = Clip(frames.Skip(200).ToArray()) }, "Bot"));
        yield return ("bots: every stiff piece is found on its own limb", () =>
        {
            var names = new Dictionary<string, Limb>
            {
                ["hips"] = Limb.Pelvis, ["chest"] = Limb.Chest, ["head"] = Limb.Head, ["arm.R"] = Limb.ArmPlus, ["forearm.R"] = Limb.ForearmPlus, ["hand.R"] = Limb.HandPlus, ["thigh.R"] = Limb.ThighPlus, ["shin.R"] = Limb.ShinPlus,
                ["foot.R"] = Limb.FootPlus, ["arm.L"] = Limb.ArmMinus, ["forearm.L"] = Limb.ForearmMinus, ["hand.L"] = Limb.HandMinus, ["thigh.L"] = Limb.ThighMinus, ["shin.L"] = Limb.ShinMinus, ["foot.L"] = Limb.FootMinus, ["tail"] = Limb.Tail, ["tail.end"] = Limb.Paddle
            };
            var wrong = Enumerable.Range(0, rest.Length).Where(v => names[bot.Bones[bot.Held[v][0].Bone].Name] != (Limb)read.Value.Body.LimbOf[v]).ToList();
            if (wrong.Count > 0) Console.WriteLine(string.Join(", ", wrong.GroupBy(v => (bot.Bones[bot.Held[v][0].Bone].Name, (Limb)read.Value.Body.LimbOf[v])).Select(one => $"{one.Key}: {one.Count()}")));
            return wrong.Count == 0;
        });
        yield return ("bots: a limb that a bot doesn't have goes with the one it hangs on", () =>
        {
            // Without hands and without the end of the tail.
            bool Stays(int v) => bot.Bones[bot.Held[v][0].Bone].Name is var name && !name.StartsWith("hand") && name != "tail.end";
            var keep = Enumerable.Range(0, rest.Length).Where(Stays).ToArray();
            var at = keep.Select((v, i) => (v, i)).ToDictionary(one => one.v, one => one.i);
            var triangles = Enumerable.Range(0, bot.Triangles.Count / 3).Where(t => Stays(bot.Triangles[3 * t])).SelectMany(t => new[] { at[bot.Triangles[3 * t]], at[bot.Triangles[3 * t + 1]], at[bot.Triangles[3 * t + 2]] }).ToArray();
            var small = keep.Select(v => rest[v]).ToArray();
            var body = Limbs.Search(small, frames.Select(frame => keep.Select(v => frame[v]).ToArray()).ToArray(), GameRead.Seen("Bot"), Limbs.Pieces(small, triangles));
            var fit = Limbs.Fit(body, keep.Select(v => frames[7][v]).ToArray());
            return fit.All(one => !float.IsNaN(one.Turn.X) && !float.IsNaN(one.Shift.X)) && body.Points.All(point => !float.IsNaN(point.X)) && fit[(int)Limb.HandPlus] == fit[(int)Limb.ForearmPlus] && fit[(int)Limb.Paddle] == fit[(int)Limb.Tail];
        });
        foreach (var name in new[] { "Porter", "Dasher" })
        {
            yield return ($"bots: {name} walks as the bot does, and stays whole", () =>
            {
                var body = new ModelBody(Bytes(name), null, read.Value, false);
                var (made, score) = body.Try(body.Best("Bot_walk"), true);
                var game = read.Value.MotionOf("Bot_walk");
                var arm = Enumerable.Range(0, made.Places.Length).Max(f => CopyChecks.Degrees(made.Turns[f][(int)Limb.ArmPlus] * Quaternion.Conjugate(game.Fits[f][(int)Limb.ArmPlus].Turn)));
                Console.WriteLine($"     {name}: arm off by {arm:0.0} degrees, {score.Why} {score.Stretch:0.00}/{score.Gap:0.00}, {string.Join("; ", body.Notes)}");
                return body.Best("Bot_walk") == "Bot_walk" && made.Places.All(frame => frame.All(place => !float.IsNaN(place.X))) && score.Fits == Fits.Good && score.Stretch < 1.05f;
            });
        }

        yield return ("bots: a file's own animation comes first, the rest is the bot's", () =>
        {
            var body = new ModelBody(Bytes("Otter"), null, read.Value, false);
            return body.IsOwn(body.Best("Bot_walk")) && body.IsOwn(body.Best("Bot_walk_with_box")) && body.Make("Bot_idle", true).Offsets.All(half => !float.IsNaN(Halves.ToFloat(half)));
        });
        yield return ("bots: a sample's part keeps its shape", () =>
        {
            var body = new ModelBody(Bytes("Dasher"), null, read.Value, false);
            var pieces = Limbs.Pieces(body.Body.Rest, body.Model.Triangles.ToArray());
            return pieces.Count > 40 && pieces.All(piece => piece.All(v => body.Body.LimbOf[v] == body.Body.LimbOf[piece[0]]));
        });
    }

    /// <summary>A whole file with all its specs, as the game reads it.</summary>
    private static Blueprint Read(string json)
    {
        var data = new SerializedObjectReaderWriter(new JsonMerger()).ReadJson(json);
        var basic = new BasicDeserializer(null);
        typeof(BasicDeserializer).GetField("_assetRefDeserializer", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(basic, new AssetRefDeserializer(null));
        var specs = new[] { typeof(BotKindSpec), typeof(BeaverLookSpec), typeof(BeaverRuleSpec) }.Where(type => data.Has(type.Name)).Select(type => (ComponentSpec)basic.Deserialize(data.Get<SerializedObject>(type.Name), type));
        return new Blueprint("test", specs, ImmutableArray<Blueprint>.Empty);
    }
}
