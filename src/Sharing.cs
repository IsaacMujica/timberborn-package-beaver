using System;
using System.Collections.Generic;
using System.Linq;

namespace BeaverKit
{
    /// <summary>
    /// For the player's settings page: which mods want the same single thing on one beaver, and which needs come from mods. Two looks of one mod aren't
    /// told, because that mod chose their order itself.
    /// </summary>
    internal static class Sharing
    {
        internal readonly struct Clash
        {
            internal readonly string Part, Winner, Other;
            internal readonly int Beavers;

            internal Clash(string part, string winner, string other, int beavers)
            {
                Part = part;
                Winner = winner;
                Other = other;
                Beavers = beavers;
            }
        }

        /// <summary>The most beavers first. One list for each beaver, as LookRules gives it.</summary>
        internal static List<Clash> Clashes(IEnumerable<IReadOnlyList<(string Part, Look Winner, Look Other)>> beavers) => beavers
            .SelectMany(gaveWay => gaveWay.Select(one => (one.Part, Winner: ModOf(one.Winner), Other: ModOf(one.Other))).Where(one => one.Winner != one.Other).Distinct())
            .GroupBy(one => one).Select(group => new Clash(group.Key.Part, group.Key.Winner, group.Key.Other, group.Count()))
            .OrderByDescending(clash => clash.Beavers).ThenBy(clash => clash.Part, StringComparer.Ordinal).ThenBy(clash => clash.Other, StringComparer.Ordinal).ToList();

        /// <summary>The mod whose file it is. A look from a call has only its id, and that begins with the mod's name.</summary>
        internal static string ModOf(Look look) => look.Source != "" ? look.Source : look.Id.Split('.')[0];

        /// <summary>Finished lines for the settings page. `text` gives the player's language.</summary>
        internal static List<string> Lines(Func<string, string[], string> text)
        {
            if (Looks.Book == null || Town.Current == null) return new List<string> { text("Closed", new string[0]) };
            var lines = Clashes(Looks.Book.Beavers.Select(beaver => beaver.Shown.GaveWay))
                .Select(clash => text("Clash", new[] { text(clash.Part, new string[0]), clash.Winner, clash.Other, clash.Beavers.ToString() })).ToList();
            if (lines.Count == 0) lines.Add(text("None", new string[0]));
            lines.AddRange(Needs.FromMods().GroupBy(need => need.Value).OrderBy(mod => mod.Key, StringComparer.Ordinal)
                .Select(mod => text("Needs", new[] { mod.Key, string.Join(", ", mod.Select(need => Needs.NameOf(need.Key)).OrderBy(name => name, StringComparer.Ordinal)) })));
            return lines;
        }
    }
}
