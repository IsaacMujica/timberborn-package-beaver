using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json.Linq;

namespace BeaverKit
{
    /// <summary>A mod that the workshop may write to: one in the player's own Mods folder, never one that Steam brought.</summary>
    internal sealed class WorkMod
    {
        internal readonly string Name, Id, Folder;

        internal WorkMod(string name, string id, string folder) => (Name, Id, Folder) = (name, id, folder);
    }

    /// <summary>The files that the workshop reads and writes. Nothing of the game in it, so it can be tried with made-up folders.</summary>
    internal static class WorkshopFiles
    {
        internal const string Poses = "BeaverPoses", Moments = "BeaverMoments", PoseEnding = ".blueprint.json";
        private const int LongestName = 40;

        /// <summary>What is wrong with a name for a mod or an animation, or null. It becomes part of a file's name, so not every sign may be in it.</summary>
        internal static string ProblemWithName(string name) =>
            string.IsNullOrWhiteSpace(name) ? "Give it a name."
            : name.Length > LongestName ? $"The name may have {LongestName} letters at most."
            : !name.All(one => one is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or ' ' or '-' or '_') ? "Only letters from a to z, numbers, spaces, - and _ can be in the name."
            : !(name[0] is >= 'a' and <= 'z' or >= 'A' and <= 'Z') ? "The name has to begin with a letter."
            : null;

        /// <summary>"my otters" becomes "MyOtters".</summary>
        internal static string OneWord(string name) => string.Concat(name.Split(new[] { ' ', '-', '_' }, StringSplitOptions.RemoveEmptyEntries).Select(word => char.ToUpperInvariant(word[0]) + word.Substring(1)));

        /// <summary>A mod with one model, ready to be changed. Throws with a sentence for the player when the folder is there already.</summary>
        internal static WorkMod NewMod(string mods, string name, string practiceBody, string version, string game)
        {
            if (ProblemWithName(name) is { } problem) throw new WorkshopException(problem);
            var word = OneWord(name);
            var folder = Path.Combine(mods, word);
            if (Directory.Exists(folder)) throw new WorkshopException($"There is a folder {word} in your Mods folder already. Take another name.");
            var manifest = new JObject
            {
                ["Name"] = name.Trim(), ["Version"] = "0.1.0", ["Id"] = word, ["MinimumGameVersion"] = game, ["Description"] = "A new look for beavers.",
                ["RequiredMods"] = new JArray(new JObject { ["Id"] = "LocalAI.BeaverKit", ["MinimumVersion"] = version })
            };
            Directory.CreateDirectory(Path.Combine(folder, GlbBodies.Folder));
            Write(folder, "manifest.json", Json.Write(manifest));
            if (practiceBody != null && File.Exists(practiceBody)) File.Copy(practiceBody, Path.Combine(folder, GlbBodies.Folder, word + ".glb"));
            return new WorkMod(name.Trim(), word, folder);
        }

        /// <summary>The paths inside the mod, with / as the game writes them.</summary>
        internal static IReadOnlyList<string> Models(string folder) => In(folder, GlbBodies.Folder, ".glb");

        internal static IReadOnlyList<string> PosesIn(string folder)
        {
            // Mods keep blueprint files wherever they like, so the content counts.
            if (!Directory.Exists(folder)) return Array.Empty<string>();
            return Directory.GetFiles(folder, "*" + PoseEnding, SearchOption.AllDirectories).Where(file => new FileInfo(file).Length < 1000000 && File.ReadAllText(file).Contains("\"BeaverPoseSpec\""))
                .Select(file => file.Substring(folder.TrimEnd('/', '\\').Length + 1).Replace('\\', '/')).OrderBy(file => file, StringComparer.Ordinal).ToList();
        }

        private static IReadOnlyList<string> In(string folder, string part, string ending)
        {
            var place = Path.Combine(folder, part);
            if (!Directory.Exists(place)) return Array.Empty<string>();
            return Directory.GetFiles(place).Where(file => file.EndsWith(ending, StringComparison.OrdinalIgnoreCase)).Select(file => part + "/" + Path.GetFileName(file)).OrderBy(file => file, StringComparer.Ordinal).ToList();
        }

        internal static string TextOf(string model) => Path.ChangeExtension(model, ".body.json");

        internal static string PoseFile(string id) => $"{Poses}/{id}{PoseEnding}";

        /// <summary>Which beavers play it, and when. Null for a pose that only code or a building asks for.</summary>
        internal static string Moment(string pose, string when, float chance, float everyHours) => Json.Write(new JObject
        {
            ["BeaverMomentSpec"] = new JObject { ["Id"] = pose, ["Pose"] = pose, ["When"] = when, ["Chance"] = Json.Short(chance, 2), ["EveryHours"] = Json.Short(everyHours, 1) }
        });

        /// <summary>Those that need nothing more to be said. A need or a building has to be named, which is for the file itself.</summary>
        internal static readonly string[] Whens = MomentRule.Whens.Except(new[] { MomentRule.NeedIsLow, MomentRule.NeedIsFine, MomentRule.NearBuilding }).ToArray();

        /// <summary>The moment as the game would read it, or null with what is wrong.</summary>
        internal static MomentRule RuleOf(string text, FilePose pose, out string problem) =>
            MomentRule.From(JObject.Parse(text)["BeaverMomentSpec"].ToObject<BeaverMomentSpec>(), null, id => id == pose.Id ? new PoseMotion(pose) : null, out problem);

        internal static string MomentFile(string id) => $"{Moments}/{id}{PoseEnding}";

        /// <summary>First beside the old file and then in its place, so that a full disk never leaves half a file.</summary>
        internal static void Write(string folder, string path, string text)
        {
            var file = Path.GetFullPath(Path.Combine(folder, path));
            if (!file.StartsWith(Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw new WorkshopException($"{path} is outside of the mod.");
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            var half = file + ".new";
            File.WriteAllText(half, text, new UTF8Encoding(false));
            if (File.Exists(file)) File.Replace(half, file, null);
            else File.Move(half, file);
        }
    }

    /// <summary>Something that the person at the workshop should read as it is.</summary>
    internal sealed class WorkshopException : Exception
    {
        internal WorkshopException(string message) : base(message)
        {
        }
    }

    /// <summary>Tells when a file was saved by another program. Asked a few times a second, and only while the workshop is open.</summary>
    internal sealed class FileWatch
    {
        private readonly Dictionary<string, DateTime> _seen = new Dictionary<string, DateTime>();

        /// <summary>True once for each change. The first question about a file is never a change.</summary>
        internal bool HasChanged(string file)
        {
            // For a file that isn't there it is a day in 1601.
            var now = File.GetLastWriteTimeUtc(file);
            var known = _seen.TryGetValue(file, out var before);
            _seen[file] = now;
            return known && now != before;
        }

        internal void Seen(string file) => _seen[file] = File.GetLastWriteTimeUtc(file);
    }
}
