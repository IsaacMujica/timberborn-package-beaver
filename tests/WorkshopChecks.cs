using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using BeaverKit;
using Newtonsoft.Json.Linq;

/// <summary>What the workshop window does with files and numbers, tried with made-up mods and with broken files. The practice body stands in for the game's beaver.</summary>
internal static class WorkshopChecks
{
    private const string Pose = "{ \"BeaverPoseSpec\": { \"Id\": \"Mine.Wave\", \"From\": \"Standing\", \"Seconds\": 2, \"Note\": \"kept\", \"Keys\": [ { \"At\": 0 }, { \"At\": 0.5, \"RightHand\": { \"On\": \"Mouth\", \"X\": 0.1 } }, { \"At\": 1 } ] } }";

    internal static IEnumerable<(string Name, Func<bool> Good)> All() => Files().Concat(Drafts()).Concat(Groups()).Concat(Models()).Concat(Stage());

    private static bool Says(Action act, params string[] words)
    {
        try
        {
            act();
            return false;
        }
        catch (Exception error) when (error is WorkshopException || error is GlbException)
        {
            return words.All(word => error.Message.Contains(word, StringComparison.OrdinalIgnoreCase));
        }
    }

    private static bool Near(float one, float other, float by = .001f) => Math.Abs(one - other) < by;

    private static T InFolder<T>(Func<string, T> act)
    {
        var folder = Directory.CreateTempSubdirectory("workshop").FullName;
        try
        {
            return act(folder);
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    private static IEnumerable<(string, Func<bool>)> Files()
    {
        var practice = Path.Combine(CopyChecks.Here(), "models", "PracticeBody.glb");
        yield return ("workshop: a new mod has a manifest that asks for Package Beaver, and a model that can be read", () => InFolder(mods =>
        {
            var mod = WorkshopFiles.NewMod(mods, "my river otters", practice, "0.14.0.4", "1.1.2.9");
            var manifest = JObject.Parse(File.ReadAllText(Path.Combine(mod.Folder, "manifest.json")));
            return mod.Id == "MyRiverOtters" && (string)manifest["Id"] == mod.Id && (string)manifest["Name"] == "my river otters" && (string)manifest["RequiredMods"][0]["Id"] == "LocalAI.BeaverKit"
                && (string)manifest["RequiredMods"][0]["MinimumVersion"] == "0.14.0.4" && WorkshopFiles.Models(mod.Folder).Single() == "BeaverModels/MyRiverOtters.glb"
                && GlbFile.Read(File.ReadAllBytes(Path.Combine(mod.Folder, WorkshopFiles.Models(mod.Folder)[0]))).Corners.Count > 100;
        }));
        yield return ("workshop: a mod that is there already is never written over", () => InFolder(mods =>
        {
            Directory.CreateDirectory(Path.Combine(mods, "Otters"));
            return Says(() => WorkshopFiles.NewMod(mods, "otters", practice, "1", "1"), "already", "Otters") && !Directory.EnumerateFileSystemEntries(Path.Combine(mods, "Otters")).Any();
        }));
        yield return ("workshop: names that can't be a file are told apart", () => new[] { "", "  ", null, "a/b", "..", "../x", "1abc", "nut\u00F1", "a.b", "CON:", new string('a', 41) }.All(name => WorkshopFiles.ProblemWithName(name) != null)
            && new[] { "Otters", "my otters 2", "A-b_c" }.All(name => WorkshopFiles.ProblemWithName(name) == null));
        yield return ("workshop: nothing is written outside of the mod", () => InFolder(mods =>
        {
            Directory.CreateDirectory(Path.Combine(mods, "Mine"));
            return Says(() => WorkshopFiles.Write(Path.Combine(mods, "Mine"), "../x.json", "{}"), "outside") && Says(() => WorkshopFiles.Write(Path.Combine(mods, "Mine"), "../Mine2/x.json", "{}"), "outside") && Directory.GetFileSystemEntries(mods).Length == 1;
        }));
        yield return ("workshop: saving again replaces the file and leaves nothing beside it", () => InFolder(mod =>
        {
            WorkshopFiles.Write(mod, "BeaverPoses/a.blueprint.json", "one");
            WorkshopFiles.Write(mod, "BeaverPoses/a.blueprint.json", "two");
            return Directory.GetFiles(Path.Combine(mod, "BeaverPoses")).Length == 1 && File.ReadAllText(Path.Combine(mod, "BeaverPoses", "a.blueprint.json")) == "two";
        }));
        yield return ("workshop: animations are found by what is in the file", () => InFolder(mod =>
        {
            WorkshopFiles.Write(mod, "Blueprints/deep/wave.blueprint.json", Pose);
            WorkshopFiles.Write(mod, "BeaverPoses/other.blueprint.json", "{\"BeaverLookSpec\":{}}");
            return WorkshopFiles.PosesIn(mod).SequenceEqual(new[] { "Blueprints/deep/wave.blueprint.json" }) && WorkshopFiles.PosesIn(Path.Combine(mod, "none")).Count == 0;
        }));
        yield return ("workshop: a moment that it writes is one that the mod takes", () =>
        {
            var (stands, walks) = (PoseDraft.Open(Pose).Read(out _), PoseDraft.Open(Pose.Replace("Standing", "Walking")).Read(out _));
            return WorkshopFiles.Whens.All(when =>
            {
                var text = WorkshopFiles.Moment("Mine.Wave", when, .3f, 6f);
                // Some moments come to a beaver on its way, and then only a pose from Walking may play.
                var rule = WorkshopFiles.RuleOf(text, stands, out var problem) ?? (problem.Contains("Walking") ? WorkshopFiles.RuleOf(text, walks, out problem) : null);
                if (rule == null) Console.WriteLine("      " + when + ": " + problem);
                return rule != null && rule.When == when && Near(rule.EveryHours, 6f) && rule.IsLucky(.29f) && !rule.IsLucky(.31f);
            }) && WorkshopFiles.RuleOf(WorkshopFiles.Moment("Mine.Wave", MomentRule.Walks, .3f, 6f), stands, out var why) == null && why.Contains("Walking");
        });
        yield return ("workshop: a file that another program saves is seen once", () => InFolder(folder =>
        {
            var file = Path.Combine(folder, "a.glb");
            var watch = new FileWatch();
            var first = watch.HasChanged(file);
            File.WriteAllText(file, "1");
            File.SetLastWriteTimeUtc(file, new DateTime(2026, 1, 1));
            var made = watch.HasChanged(file);
            var again = watch.HasChanged(file);
            File.SetLastWriteTimeUtc(file, new DateTime(2026, 1, 2));
            watch.Seen(file);
            return !first && made && !again && !watch.HasChanged(file);
        }));
    }

    private static IEnumerable<(string, Func<bool>)> Drafts()
    {
        yield return ("workshop: a new animation can be taken hold of at once, but is saved only when it moves something", () =>
        {
            var draft = PoseDraft.New("Mine.New");
            var before = draft.ReadToShow(out var none) != null && none == null && draft.Read(out var problem) == null && problem.Contains("part of the body");
            draft.Set(0f, Grip.Tail, "Up", 20f);
            return before && draft.Read(out var last) != null && last == null && !draft.Text.Contains("Head");
        });
        yield return ("workshop: a file that isn't changed keeps its text", () => PoseDraft.Open(Pose) is var draft && draft.Read(out _) != null && draft.Text == Pose);
        yield return ("workshop: a change keeps what the workshop doesn't know, and undo brings the old text back", () =>
        {
            var draft = PoseDraft.Open(Pose);
            draft.Set(.5f, Grip.Head, "Nod", 20f);
            var changed = draft.Text;
            var kept = changed.Contains("kept") && Near(draft.Get(.5f, Grip.Head, "Nod"), 20f) && draft.HeldOn(.5f, Grip.RightHand) == "Mouth";
            draft.Undo();
            var old = draft.Text == Pose && draft.CanRedo;
            draft.Redo();
            return kept && old && draft.Text == changed;
        });
        yield return ("workshop: one drag is one step to undo", () =>
        {
            var draft = PoseDraft.Open(Pose);
            draft.Begin();
            for (var i = 1; i < 9; i++) draft.Set(.5f, Grip.Tail, "Up", i * 5f);
            draft.End();
            draft.Undo();
            return draft.Text == Pose && !draft.CanUndo;
        });
        yield return ("workshop: a position is made where something is dragged, in its order", () =>
        {
            var draft = PoseDraft.Open(Pose);
            draft.Hold(.25f, Grip.LeftHand, "Chest", new Vector3(.1f, .05f, .02f));
            return draft.Times.SequenceEqual(new[] { 0f, .25f, .5f, 1f }) && draft.HeldOn(.25f, Grip.LeftHand) == "Chest" && Near(draft.Get(.25f, Grip.LeftHand, "X"), .1f) && draft.Read(out _) != null;
        });
        yield return ("workshop: positions don't pass each other and the last one stays", () =>
        {
            var draft = PoseDraft.Open(Pose);
            var far = draft.MoveKey(.5f, 5f);
            var taken = draft.RemoveKey(far) && draft.RemoveKey(0f) && !draft.RemoveKey(1f);
            return far < 1f && far > .9f && taken && draft.Times.Count == 1 && !PoseDraft.Open(Pose).RemoveKey(.7f);
        });
        yield return ("workshop: broken animation files get a clear word", () => Says(() => PoseDraft.Open("{ \"BeaverPoseSpec\": "), "can't be read") && Says(() => PoseDraft.Open("{}"), "BeaverPoseSpec") && Says(() => PoseDraft.Open("{\"BeaverPoseSpec\":{\"Id\":\"a\"}}"), "Keys")
            && Says(() => PoseDraft.Open("{\"BeaverPoseSpec\":{\"Keys\":[3]}}"), "Keys"));
        yield return ("workshop: numbers that the game wouldn't take are told and not thrown", () =>
            new[] { Pose.Replace("\"Seconds\": 2", "\"Seconds\": 99"), Pose.Replace("\"Mouth\"", "\"Knee\""), Pose.Replace("Standing", "Flying"), Pose.Replace("0.1", "\"much\"") }.All(text => PoseDraft.Open(text).Read(out var problem) == null && !string.IsNullOrEmpty(problem)));
    }

    private static IEnumerable<(string, Func<bool>)> Groups()
    {
        yield return ("groups: each of the game's animations has a group with a name", () => new[] { ("BeaverAdult_walk", "walk"), ("BeaverAdult_walk_box", "carry"), ("BeaverAdult_sleeping", "sleep"), ("BeaverAdult_floating", "swim"), ("BeaverAdult_sitting", "sit"), ("BeaverAdult_building", "work"), ("BeaverAdult_idle", "stand") }
            .All(one => MoveGroups.GroupOf(one.Item1) == one.Item2));
        yield return ("groups: a bird with three animations always has one to play", () =>
        {
            var groups = new MoveGroups(new[] { "Own_Stand", "Own_Walking", "Own_Sleep" });
            string Best(string game) => groups.Best("BeaverAdult_" + game, "BeaverAdult_" + game);
            return Best("idle") == "Own_Stand" && Best("walk") == "Own_Walking" && Best("walk_box") == "Own_Walking" && Best("swim") == "Own_Walking" && Best("sleeping") == "Own_Sleep" && Best("sitting") == "Own_Stand" && Best("building") == "Own_Stand" && Best("anything") == "Own_Stand";
        });
        yield return ("groups: its own animation of the same name comes first", () => new MoveGroups(new[] { "Own_Stand", "Own_sitting", "Own_dancing" }) is var groups && groups.Best("BeaverAdult_dancing", "BeaverAdult_dancing") == "Own_dancing" && groups.Best("BeaverAdult_sitting", "BeaverAdult_sitting") == "Own_sitting");
    }

    private static IEnumerable<(string, Func<bool>)> Models()
    {
        var bytes = File.ReadAllBytes(Path.Combine(CopyChecks.Here(), "models", "PracticeBody.glb"));
        var model = GlbFile.Read(bytes);
        var rest = model.Corners.ToArray();
        ushort[] Clip(IReadOnlyList<Vector3[]> frames) => Halves.Pictures(rest, frames, frames.Select(_ => Enumerable.Repeat(Quaternion.Identity, rest.Length).ToArray()).ToList()).Offsets;
        var game = new Lazy<GameRead>(() => new GameRead(rest, model.Triangles.ToArray(), new Dictionary<string, ushort[]>
        {
            ["BeaverAdult_walk"] = Clip(model.Clips.Single(clip => clip.Name == "walk").Corners), ["BeaverAdult_idle"] = Clip(CopyChecks.Turned(model, 240).ToArray())
        }, "BeaverAdult"));
        ModelBody Make(string text, bool kit = false) => new ModelBody(bytes, text, game.Value, kit);

        yield return ("files: the text beside a model is written as it was read", () =>
        {
            const string text = "{\"Turned\":true,\"Height\":0.5,\"Chance\":0.25,\"Copy\":false,\"Joints\":{\"Neck\":[0,0.4,0.05],\"Shoulder\":[0.1,0.35,0]},\"Parts\":{\"wing.L\":\"Flap\",\"claw\":\"Hand\"},\"Hat\":{\"Position\":[0,0.1,0],\"Size\":1.2},\"Repairs\":{\"walk\":{\"Arms\":0.5,\"Height\":0.02,\"Hands\":-0.03}}}";
            var once = BodyFile.Read(text).Write();
            return BodyFile.Read(once).Write() == once && JToken.DeepEquals(JToken.Parse(once)["Repairs"], JToken.Parse(text)["Repairs"]) && JToken.DeepEquals(JToken.Parse(once)["Joints"], JToken.Parse(text)["Joints"]) && (bool)JToken.Parse(once)["Copy"] == false
                && once.Contains("wing.L") && once.Contains("claw");
        });
        yield return ("files: a repair that is too much or has a wrong word gets a clear word", () => Says(() => BodyFile.Read("{\"Repairs\":{\"walk\":{\"Arms\":9}}}"), "Arms", "2") && Says(() => BodyFile.Read("{\"Repairs\":{\"walk\":{\"Legs\":1}}}"), "Legs") && Says(() => BodyFile.Read("{\"Repairs\":3}"), "Repairs") && Says(() => BodyFile.Read("{\"Copy\":\"no\"}"), "Copy"));
        yield return ("scores: the game's own shape fits its own animations", () => Make("{}") is var body && body.Try("BeaverAdult_walk", true) is var (made, score) && made.Places.Length > 5 && score.Fits == Fits.Good && score.Why == "fits");
        yield return ("repair: higher lifts all corners, and the file says it as well as the sliders", () =>
        {
            var plain = Make("{}").Try("BeaverAdult_walk", true).Made;
            var file = Make("{\"Repairs\":{\"walk\":{\"Height\":0.1}}}").Try("BeaverAdult_walk", true).Made;
            var slider = Make("{}").Try("BeaverAdult_walk", true, new Repair(1f, .1f, 0f)).Made;
            return plain.Places.Zip(file.Places, (one, other) => one.Zip(other, (a, b) => Math.Abs(b.Y - a.Y - .1f)).Max()).Max() < .002f && file.Places[3].Zip(slider.Places[3], Vector3.Distance).Max() < 1e-4f;
        });
        yield return ("repair: a body in the air is told apart from one on the ground", () => Make("{}").Try("BeaverAdult_walk", true, new Repair(1f, .3f, 0f)).Score.Fits == Fits.Bad);
        yield return ("repair: without swing the hands hardly move, with twice as much they move further", () =>
        {
            float Way(float arms)
            {
                var made = Make("{}").Try("BeaverAdult_walk", true, new Repair(arms, 0f, 0f)).Made;
                var hand = made.Joints.Select((joints, f) => joints[(int)Limb.HandPlus] - joints[(int)Limb.Chest]).ToArray();
                var middle = hand.Aggregate(Vector3.Zero, (sum, one) => sum + one) / hand.Length;
                return hand.Max(one => Vector3.Distance(one, middle));
            }

            var (none, normal, twice) = (Way(0f), Way(1f), Way(2f));
            return none < .5f * normal && twice > 1.3f * normal;
        });
        yield return ("repair: apart moves both hands out by the same", () =>
        {
            var (plain, wide) = (Make("{}").Try("BeaverAdult_walk", true).Made, Make("{}").Try("BeaverAdult_walk", true, new Repair(1f, 0f, .05f)).Made);
            float Out(int limb) => Enumerable.Range(0, plain.Joints.Length).Average(f => Math.Abs(wide.Joints[f][limb].X) - Math.Abs(plain.Joints[f][limb].X));
            return Out((int)Limb.HandPlus) > .015f && Near(Out((int)Limb.HandPlus), Out((int)Limb.HandMinus), .01f);
        });
        yield return ("groups: a file that isn't copied plays only its own animations, also on a kit, only smaller", () =>
        {
            var (adult, kit) = (Make("{\"Copy\":false}"), Make("{\"Copy\":false}", true));
            var best = adult.Best("BeaverAdult_walk");
            return adult.Names.All(adult.IsOwn) && adult.IsOwn(best) && kit.IsOwn(kit.Best("BeaverAdult_idle")) && Near(kit.Body.Height / adult.Body.Height, NewBody.KitSize, .01f)
                && Near(kit.Try(best, true).Made.Places[2].Max(place => place.Y) / adult.Try(best, true).Made.Places[2].Max(place => place.Y), NewBody.KitSize, .02f);
        });
        yield return ("groups: the hen of the sample has something to do for all that beavers do", () =>
        {
            var hen = new ModelBody(File.ReadAllBytes(Path.Combine(CopyChecks.Here(), "models", "Hen.glb")), "{\"Copy\":false}", game.Value, false);
            string Best(string move) => hen.Best("BeaverAdult_" + move);
            var asleep = hen.Try(Best("sleeping"), true).Made.Places[5].Max(place => place.Y);
            return Best("walk") == Best("walk_log") && Best("sitting") == Best("idle") && Best("teeth_sharpening") != Best("idle") && Best("swimming") != Best("walk") && asleep < .9f * hen.Body.Height;
        });
        yield return ("groups: a file without animations that isn't copied gets a clear word", () => Says(() => new ModelBody(GlbChecks.Changed(all => all.Remove("animations")), "{\"Copy\":false}", game.Value, false), "Copy", "Stand"));
        yield return ("workshop: a joint that was moved bends the model there", () => Make("{\"Joints\":{\"Elbow\":[0.15,0.3,0.01]}}") is var body && Near(body.Body.Points[(int)Joint.ElbowPlus].X, .15f) && Near(body.Body.Points[(int)Joint.ElbowMinus].X, -.15f));
    }

    private static IEnumerable<(string, Func<bool>)> Stage()
    {
        yield return ("stage: dragging follows the mouse from every side", () =>
        {
            foreach (var (around, above) in new[] { (0f, 0f), (90f, 10f), (200f, 40f), (-35f, 80f) })
            {
                var camera = new StageCamera { Around = around, Above = above };
                var place = new Vector3(.1f, .3f, -.05f);
                var (before, after) = (camera.Show(place), camera.Show(place + camera.Way(13f, -7f)));
                if (!Near(after.X - before.X, 13f, .05f) || !Near(after.Y - before.Y, -7f, .05f)) return false;
            }

            return true;
        });
        yield return ("stage: only the front of a box is drawn, the far sides first", () =>
        {
            var model = GlbFile.Read(File.ReadAllBytes(Path.Combine(CopyChecks.Here(), "models", "PracticeBody.glb")));
            var camera = new StageCamera();
            var body = new StageBody(camera, model.Corners.ToArray(), model.Triangles);
            float Far(int first) => Enumerable.Range(first, 3).Sum(i => camera.Show(model.Corners[body.Triangles[i]]).Z);
            var steps = Enumerable.Range(0, body.Triangles.Count / 3 - 1).Select(i => Far(i * 3) - Far(i * 3 + 3)).ToList();
            return body.Triangles.Count > model.Triangles.Count / 4 && body.Triangles.Count < model.Triangles.Count * 3 / 4 && (steps.All(step => step > -1e-3f) || steps.All(step => step < 1e-3f));
        });
        yield return ("stage: the wheel has an end on both sides", () =>
        {
            var camera = new StageCamera();
            camera.Zoom(1000f);
            var far = camera.High;
            camera.Zoom(-1000f);
            return Near(far, StageCamera.Farthest) && Near(camera.High, StageCamera.Nearest);
        });
    }
}
