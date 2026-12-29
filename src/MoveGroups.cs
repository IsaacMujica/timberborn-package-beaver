using System;
using System.Collections.Generic;
using System.Linq;

namespace BeaverKit
{
    /// <summary>
    /// For animals that don't stand like a beaver. All that the game's beaver does is one of eight things, so eight animations are enough: stand, walk, swim, sleep,
    /// sit, eat, work and carry. With fewer, the nearest one plays. An animation with a name of the game's own always comes first.
    /// </summary>
    internal sealed class MoveGroups
    {
        /// <summary>Each with the words that also mean it, and what plays when it is missing.</summary>
        internal static readonly (string Name, string[] Also, string Instead)[] All =
        {
            ("stand", new[] { "idle", "rest" }, null), ("walk", new[] { "run", "move" }, "stand"), ("swim", new[] { "float" }, "walk"), ("sleep", new[] { "lie", "death" }, "sit"),
            ("sit", new string[0], "stand"), ("eat", new[] { "drink" }, "work"), ("work", new[] { "build", "dig" }, "stand"), ("carry", new[] { "walk_box" }, "walk")
        };

        // The first word that is in the game's name counts.
        private static readonly (string Part, string Group)[] Words =
        {
            ("BeaverKitEat", "eat"), ("BeaverKitBathe", "sit"), ("BeaverKitSweat", "sit"), ("BeaverKitWallow", "sleep"), ("walk_box", "carry"), ("walk_bucket", "carry"), ("walk_log", "carry"), ("pushing", "carry"), ("floating_sleeping", "sleep"),
            ("sleeping", "sleep"), ("dying", "sleep"), ("death", "sleep"), ("swim", "swim"), ("floating", "swim"), ("flying", "swim"), ("idle_underwater", "swim"), ("walk", "walk"), ("run", "walk"), ("teeth", "eat"),
            ("sitting", "sit"), ("piloting", "sit"), ("massaging", "sit"), ("Zipline", "sit"), ("working", "work"), ("building", "work"), ("cut", "work"), ("dig", "work"), ("detailing", "work"), ("swinging", "work"), ("scratching", "work")
        };

        private readonly IReadOnlyList<string> _own;
        private readonly Dictionary<string, string> _groups = new Dictionary<string, string>();

        /// <summary>`own` are the names in the file, with a word and _ before each.</summary>
        internal MoveGroups(IReadOnlyList<string> own)
        {
            _own = own;
            foreach (var (name, also, _) in All) if (Find(also.Prepend(name).ToArray()) is { } clip) _groups[name] = clip;
        }

        internal static string GroupOf(string game)
        {
            foreach (var (part, group) in Words) if (game.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0) return group;
            return "stand";
        }

        /// <summary>`game` is what the beaver does, and `stock` the game's animation that this was made from; mostly both are the same.</summary>
        internal string Best(string stock, string game)
        {
            if (Find(Move(stock)) is { } same) return same;
            for (var group = GroupOf(game) is var own && own != "stand" ? own : GroupOf(stock); group != null; group = All.Single(one => one.Name == group).Instead) if (_groups.TryGetValue(group, out var clip)) return clip;
            return _own[0];
        }

        private string Find(params string[] names)
        {
            foreach (var name in names) if (_own.FirstOrDefault(one => string.Equals(Move(one), name, StringComparison.OrdinalIgnoreCase)) is { } found) return found;
            foreach (var name in names) if (_own.FirstOrDefault(one => ModelBody.Stem(Move(one)) == ModelBody.Stem(name)) is { } found) return found;
            return null;
        }

        private static string Move(string clip) => clip.Substring(clip.IndexOf('_') + 1);
    }
}
