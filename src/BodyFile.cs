using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Newtonsoft.Json.Linq;

namespace BeaverKit
{
    /// <summary>How a part that the game's beaver doesn't have moves.</summary>
    internal enum PartMove
    {
        /// <summary>Keeps still on its limb.</summary>
        Still,
        /// <summary>Hangs down and swings.</summary>
        Hang,
        /// <summary>Keeps its shape and swings a little.</summary>
        Sway,
        /// <summary>A wing: beats in the air and in water, is folded at rest.</summary>
        Flap,
        /// <summary>A wing that is always folded.</summary>
        Fold,
        /// <summary>One more leg or arm: goes with the others.</summary>
        Step
    }

    /// <summary>
    /// The small text file beside a model, Mouse.body.json for Mouse.glb, where a modder puts right what was guessed wrong. All of it may be left out, and so may
    /// the file. A word in it that isn't known stops the model, with the known ones in the message, because a typing error would do nothing otherwise.
    /// </summary>
    internal sealed class BodyFile
    {
        private static readonly string[] Known = { "Turned", "Height", "Joints", "Parts", "Hat", "Backpack", "Hands", "Chance", "Copy", "Repairs" };
        private static readonly Dictionary<string, Limb> LimbNames = new Dictionary<string, Limb>(StringComparer.OrdinalIgnoreCase)
        {
            ["Hips"] = Limb.Pelvis, ["Chest"] = Limb.Chest, ["Head"] = Limb.Head, ["Arm"] = Limb.ArmPlus, ["Forearm"] = Limb.ForearmPlus, ["Hand"] = Limb.HandPlus,
            ["Thigh"] = Limb.ThighPlus, ["Shin"] = Limb.ShinPlus, ["Foot"] = Limb.FootPlus, ["Tail"] = Limb.Tail, ["TailEnd"] = Limb.Paddle
        };

        internal bool? Turned;
        /// <summary>False for an animal that doesn't stand like a beaver: then only the file's own animations play, one for each group of the game's.</summary>
        internal bool Copy = true;
        /// <summary>By the name of the animation, without the word for the body.</summary>
        internal readonly Dictionary<string, Repair> Repairs = new Dictionary<string, Repair>(StringComparer.OrdinalIgnoreCase);
        internal float? Height;
        /// <summary>How many beavers have it, for a model in the folder BeaverModels: 0.1 is one in ten.</summary>
        internal float Chance = .1f;
        internal readonly Dictionary<Joint, Vector3> Joints = new Dictionary<Joint, Vector3>();
        /// <summary>By the name of the bone.</summary>
        internal readonly Dictionary<string, PartMove> Moves = new Dictionary<string, PartMove>(StringComparer.OrdinalIgnoreCase);
        internal readonly Dictionary<string, Limb> Limbs = new Dictionary<string, Limb>(StringComparer.OrdinalIgnoreCase);
        /// <summary>How far things that hang on the body are moved, and how much bigger they are.</summary>
        internal (Vector3 Position, float Size) Hat = (Vector3.Zero, 1f), Backpack = (Vector3.Zero, 1f), Hands = (Vector3.Zero, 1f);

        internal static BodyFile Read(string text)
        {
            JObject all;
            try
            {
                all = JObject.Parse(text);
            }
            catch (Newtonsoft.Json.JsonException error)
            {
                throw new GlbException("its .body.json can't be read: " + error.Message, error);
            }

            var file = new BodyFile();
            foreach (var (name, value) in all)
            {
                switch (One(name, Known, "word"))
                {
                    case "Turned": file.Turned = value.Type == JTokenType.Boolean ? (bool)value : throw Wrong(name, "true or false"); break;
                    case "Height":
                        file.Height = Number(value, name);
                        if (!(file.Height >= .1f && file.Height <= 2f)) throw Wrong(name, "a number of tiles between 0.1 and 2");
                        break;
                    case "Chance":
                        file.Chance = Number(value, name);
                        if (!(file.Chance >= 0f && file.Chance <= 1f)) throw Wrong(name, "a number from 0 to 1");
                        break;
                    case "Copy": file.Copy = value.Type == JTokenType.Boolean ? (bool)value : throw Wrong(name, "true or false"); break;
                    case "Repairs":
                        foreach (var (move, what) in Object(value, name)) file.Repairs[move] = RepairOf(what, move);
                        break;
                    case "Joints":
                        foreach (var (joint, place) in Object(value, name)) file.Joints[JointOf(joint)] = Place(place, joint);
                        break;
                    case "Parts":
                        foreach (var (bone, what) in Object(value, name))
                        {
                            var word = One(what.ToString(), Enum.GetNames(typeof(PartMove)).Where(move => move != nameof(PartMove.Step)).Concat(LimbNames.Keys).ToArray(), "part");
                            if (LimbNames.TryGetValue(word, out var limb)) file.Limbs[bone] = limb;
                            else file.Moves[bone] = (PartMove)Enum.Parse(typeof(PartMove), word);
                        }

                        break;
                    case "Hat": file.Hat = Thing(value, name); break;
                    case "Backpack": file.Backpack = Thing(value, name); break;
                    case "Hands": file.Hands = Thing(value, name); break;
                }
            }

            return file;
        }

        private static (Vector3, float) Thing(JToken value, string name)
        {
            var (place, size) = (Vector3.Zero, 1f);
            foreach (var (word, one) in Object(value, name))
            {
                if (One(word, new[] { "Position", "Size" }, "word") == "Position") place = Place(one, name);
                else size = Number(one, name);
            }

            if (!(size >= .1f && size <= 5f)) throw Wrong(name, "a Size between 0.1 and 5");
            return (place, size);
        }

        private static Repair RepairOf(JToken value, string name)
        {
            var (arms, height, hands) = (1f, 0f, 0f);
            foreach (var (word, one) in Object(value, name))
            {
                switch (One(word, new[] { "Arms", "Height", "Hands" }, "word"))
                {
                    case "Arms": arms = Within(one, name + " Arms", 0f, Repair.MostArms); break;
                    case "Height": height = Within(one, name + " Height", -Repair.MostHeight, Repair.MostHeight); break;
                    case "Hands": hands = Within(one, name + " Hands", -Repair.MostHands, Repair.MostHands); break;
                }
            }

            return new Repair(arms, height, hands);
        }

        private static float Within(JToken value, string name, float least, float most) =>
            Number(value, name) is var number && number >= least && number <= most ? number : throw Wrong(name, FormattableString.Invariant($"a number from {least} to {most}"));

        /// <summary>The file again, with what was changed. Only what isn't as usual is written.</summary>
        internal string Write()
        {
            var all = new JObject();
            if (Turned is { } turned) all["Turned"] = turned;
            if (Height is { } height) all["Height"] = Short(height);
            if (Chance != .1f) all["Chance"] = Short(Chance);
            if (!Copy) all["Copy"] = false;
            if (Joints.Count > 0) all["Joints"] = new JObject(Joints.OrderBy(one => one.Key).Select(one => new JProperty(NameOf(one.Key), Row(one.Value))));
            var parts = Limbs.Select(one => new JProperty(one.Key, LimbNames.First(name => name.Value == one.Value).Key)).Concat(Moves.Select(one => new JProperty(one.Key, one.Value.ToString()))).ToList();
            if (parts.Count > 0) all["Parts"] = new JObject(parts);
            Hung("Hat", Hat);
            Hung("Backpack", Backpack);
            Hung("Hands", Hands);
            var repairs = new JObject();
            foreach (var (move, repair) in Repairs.OrderBy(one => one.Key, StringComparer.Ordinal))
            {
                var one = new JObject();
                if (repair.Arms != 1f) one["Arms"] = Short(repair.Arms);
                if (repair.Height != 0f) one["Height"] = Short(repair.Height);
                if (repair.Hands != 0f) one["Hands"] = Short(repair.Hands);
                if (one.Count > 0) repairs[move] = one;
            }

            if (repairs.Count > 0) all["Repairs"] = repairs;
            return Json.Write(all);

            void Hung(string name, (Vector3 Position, float Size) thing)
            {
                var one = new JObject();
                if (thing.Position != Vector3.Zero) one["Position"] = Row(thing.Position);
                if (thing.Size != 1f) one["Size"] = Short(thing.Size);
                if (one.Count > 0) all[name] = one;
            }

            static JArray Row(Vector3 place) => new JArray(Short(place.X), Short(place.Y), Short(place.Z));
            static decimal Short(float number) => Json.Short(number, 4);
        }

        /// <summary>The name of a joint for both sides together.</summary>
        internal static string NameOf(Joint joint) => joint.ToString().Replace("Plus", "").Replace("Minus", "");

        /// <summary>One side is written, for both: the joints of a body are alike left and right.</summary>
        private static Joint JointOf(string name)
        {
            var names = Enum.GetNames(typeof(Joint)).Where(one => !one.EndsWith("Minus")).ToDictionary(one => one.Replace("Plus", ""), StringComparer.OrdinalIgnoreCase);
            return (Joint)Enum.Parse(typeof(Joint), names[One(name, names.Keys.ToArray(), "joint")]);
        }

        private static string One(string word, string[] known, string kind) => known.FirstOrDefault(one => string.Equals(one, word, StringComparison.OrdinalIgnoreCase))
            ?? throw new GlbException($"its .body.json has the {kind} \"{word}\", which isn't known. Known are {string.Join(", ", known)}");

        private static JObject Object(JToken value, string name) => value as JObject ?? throw Wrong(name, "a list in { }");

        private static float Number(JToken value, string name) => value.Type is JTokenType.Float or JTokenType.Integer ? (float)value : throw Wrong(name, "a number");

        private static Vector3 Place(JToken value, string name) => value is JArray { Count: 3 } list ? new Vector3(Number(list[0], name), Number(list[1], name), Number(list[2], name)) : throw Wrong(name, "three numbers in [ ]");

        private static GlbException Wrong(string name, string wants) => new GlbException($"its .body.json needs {wants} for {name}");
    }
}
