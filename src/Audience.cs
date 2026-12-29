using System;
using System.Collections.Generic;
using System.Linq;

namespace BeaverKit
{
    /// <summary>Who something in a file is for. Looks and rules have the same lines for it.</summary>
    internal class Audience
    {
        internal string Id;
        internal bool Adults = true;
        internal bool Kits = true;
        /// <summary>Only when a mod asks for it: what fits a beaver seldom fits a bot.</summary>
        internal bool Bots;
        /// <summary>0 for what only code gives.</summary>
        internal float Chance;
        internal HashSet<string> Names;
        internal HashSet<string> Workplaces;
        /// <summary>Only adults, or bots, without a workplace.</summary>
        internal bool NoJob;
        /// <summary>Only bots of these kinds.</summary>
        internal HashSet<string> OfKinds;

        internal bool FitsAge(Who who) => who.Bot ? Bots && (OfKinds == null || who.Kind != null && OfKinds.Contains(who.Kind)) : who.Kit ? Kits : Adults;

        /// <summary>True for a beaver that gets it by itself.</summary>
        internal bool Takes(Who who)
        {
            if (Chance <= 0f || !FitsAge(who)) return false;
            if (Names != null && (who.Name == null || !Names.Contains(who.Name.Trim()))) return false;
            if (Workplaces != null && (who.Workplace == null || !Workplaces.Contains(who.Workplace))) return false;
            if (NoJob && (who.Kit || who.Workplace != null)) return false;
            return Chance >= 1f || LookRules.Roll(who.Seed, Id) < Chance;
        }

        /// <summary>Null, or what is wrong. `usual` is the chance when the file says nothing about who.</summary>
        internal string Read(string id, string age, float? chance, IReadOnlyCollection<string> names, IReadOnlyCollection<string> workplaces, bool noJob, float usual, IReadOnlyCollection<string> kinds = null)
        {
            if (!string.IsNullOrEmpty(age) && age != "Adult" && age != "Kit" && age != "Bot") return $"Age \"{age}\" is not Adult, Kit or Bot";
            if (noJob && age == "Kit") return "NoJob is for adults, and Age is Kit";
            if (noJob && workplaces != null && workplaces.Count > 0) return "NoJob and Workplaces can't both be there";
            if (kinds != null && kinds.Count > 0)
            {
                if (!string.IsNullOrEmpty(age) && age != "Bot") return $"Kinds are kinds of bots, and Age is {age}";
                age = "Bot";
                OfKinds = Set(kinds);
            }

            Id = id;
            NoJob = noJob;
            Bots = age == "Bot";
            Adults = !Bots && age != "Kit";
            Kits = !Bots && age != "Adult";
            Names = Set(names);
            Workplaces = Set(workplaces);
            Chance = Math.Clamp(chance ?? (Names != null || Workplaces != null || noJob || OfKinds != null ? 1f : usual), 0f, 1f);
            return null;
        }

        private static HashSet<string> Set(IReadOnlyCollection<string> texts) =>
            texts == null || texts.Count == 0 ? null : new HashSet<string>(texts.Select(text => text.Trim()), StringComparer.OrdinalIgnoreCase);
    }
}
