using System;
using System.Collections.Generic;
using System.Linq;

namespace BeaverKit
{
    /// <summary>What the rules need to know about one beaver.</summary>
    internal readonly struct Who
    {
        internal readonly string Seed, Name, Workplace, Kind;
        internal readonly bool Kit, Bot;

        internal Who(string seed, string name, string workplace, bool kit, bool bot = false, string kind = null)
        {
            Seed = seed;
            Name = name;
            Workplace = workplace;
            Kit = kit;
            Bot = bot;
            Kind = kind;
        }
    }

    /// <summary>What one beaver shows, part by part.</summary>
    internal sealed class Outcome
    {
        internal readonly List<Look> Active = new List<Look>();
        internal readonly List<Look> Marks = new List<Look>();
        internal Look Fur, Dye, Shade, Size, Hat, Back, Body, Portrait;
        /// <summary>Looks that had to give way: part, winner, other.</summary>
        internal readonly List<(string Part, Look Winner, Look Other)> GaveWay = new List<(string, Look, Look)>();
    }

    /// <summary>
    /// How several mods share one beaver. Fur, shade, size, hat, back, body and portrait: one, by the player's pick, then priority. Marks: all, in order.
    /// Dye: the newest one given, and the one before it shows again when it ends.
    /// </summary>
    internal static class LookRules
    {
        internal static Outcome Decide(IReadOnlyCollection<Look> looks, IReadOnlyList<Given> given, Who who, Func<string, bool> isOn)
        {
            var outcome = new Outcome();
            var claims = new List<Claim>();
            for (var i = 0; i < given.Count; i++)
            {
                var look = looks.FirstOrDefault(one => one.Id == given[i].Id);
                if (look != null && Fits(look, who)) claims.Add(new Claim(look, i + 1, given[i].Picked));
            }

            // A group has one look at a time. What was given comes before what a rule says.
            var taken = new HashSet<string>(claims.Where(claim => claim.Look.Group != null).Select(claim => claim.Look.Group));
            foreach (var look in looks.OrderByDescending(look => look.Priority).ThenBy(look => look.Id, StringComparer.Ordinal))
            {
                if (!Fits(look, who) || !look.Takes(who) || claims.Any(claim => claim.Look == look)) continue;
                if (look.Group != null && !taken.Add(look.Group)) continue;
                claims.Add(new Claim(look, 0, false));
            }

            outcome.Active.AddRange(claims.Select(claim => claim.Look));
            var ranked = claims.OrderByDescending(claim => claim.Picked).ThenByDescending(claim => claim.Look.Priority).ThenByDescending(claim => claim.Newness)
                .ThenBy(claim => claim.Look.Id, StringComparer.Ordinal).ToList();
            outcome.Fur = First(Looks.Fur, look => look.HasFur(who.Kit));
            outcome.Shade = First(Looks.Dye, look => look.Shade != null);
            outcome.Size = First(Looks.Bodies, look => look.Size != null);
            outcome.Hat = who.Kit ? null : First(Looks.Hats, look => look.HasHat);
            outcome.Back = who.Kit ? null : First(Looks.Hats, look => look.HasBack, Looks.Back);
            outcome.Body = First(Looks.Bodies, look => look.BodyFor(who.Kit) != null);
            outcome.Portrait = First(Looks.Portraits, look => look.HasPortrait(who.Kit));
            if (isOn(Looks.Dye))
            {
                outcome.Dye = claims.Where(claim => claim.Look.Dye != null).OrderByDescending(claim => claim.Newness).ThenByDescending(claim => claim.Look.Priority)
                    .ThenBy(claim => claim.Look.Id, StringComparer.Ordinal).FirstOrDefault().Look;
            }

            if (isOn(Looks.Marks))
            {
                outcome.Marks.AddRange(claims.Where(claim => claim.Look.HasMark(who.Kit)).OrderBy(claim => claim.Look.MarkOrder)
                    .ThenBy(claim => claim.Look.Id, StringComparer.Ordinal).Select(claim => claim.Look));
            }

            return outcome;

            Look First(string part, Func<Look, bool> has, string name = null)
            {
                if (!isOn(part)) return null;
                Look winner = null;
                foreach (var claim in ranked)
                {
                    if (!has(claim.Look)) continue;
                    if (winner == null) winner = claim.Look;
                    else outcome.GaveWay.Add((name ?? part, winner, claim.Look));
                }

                return winner;
            }
        }

        private static bool Fits(Look look, Who who) => !look.Broken && !look.Hidden && look.FitsAge(who);

        /// <summary>Between 0 and 1, and always the same for the same beaver and look. So nothing has to be saved for it.</summary>
        internal static double Roll(string seed, string id)
        {
            var hash = 14695981039346656037UL;
            foreach (var letter in seed + "/" + id) hash = (hash ^ letter) * 1099511628211UL;
            // Two last stirs: ids that differ only at the end must not give nearly the same number.
            hash = (hash ^ hash >> 33) * 0xff51afd7ed558ccdUL;
            hash = (hash ^ hash >> 33) * 0xc4ceb9fe1a85ec53UL;
            return (hash ^ hash >> 33) / 18446744073709551616.0;
        }

        private readonly struct Claim
        {
            internal readonly Look Look;
            /// <summary>0 for a rule, then higher for what was given later.</summary>
            internal readonly int Newness;
            internal readonly bool Picked;

            internal Claim(Look look, int newness, bool picked)
            {
                Look = look;
                Newness = newness;
                Picked = picked;
            }
        }
    }
}
