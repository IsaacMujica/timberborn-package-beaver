using System;
using System.Collections.Generic;
using System.Linq;
using Timberborn.BaseComponentSystem;
using Timberborn.Effects;
using Timberborn.NeedSystem;
using Timberborn.Wellbeing;

namespace BeaverKit
{
    /// <summary>
    /// Needs and wellbeing of one beaver or bot. New needs, and buildings and goods that fill them, stay in the game's own files. What Fill does is
    /// saved by the game; a need that is switched off is not, so switch it again when Life.Appeared tells you about the beaver.
    /// </summary>
    public static class Needs
    {
        /// <summary>The wellbeing of a beaver has changed.</summary>
        public static event Action<BaseComponent> WellbeingChanged;

        public static int Wellbeing(BaseComponent beaver) => KitBeaver.Of(beaver)?.GetComponent<WellbeingTracker>() is { } tracker && tracker ? tracker.Wellbeing : 0;

        /// <summary>The ids of all needs that it has.</summary>
        public static IReadOnlyList<string> Of(BaseComponent beaver) => Manager(beaver)?.NeedSpecs.Select(need => need.Id).ToList() ?? new List<string>();

        public static bool Has(BaseComponent beaver, string need) => Manager(beaver)?.HasNeed(need) == true;

        /// <summary>From the need's lowest value to its highest, as in its file.</summary>
        public static float Points(BaseComponent beaver, string need) => Has(beaver, need) ? Manager(beaver).GetNeedPoints(need) : 0f;

        /// <summary>What this need gives to the wellbeing now, or takes from it.</summary>
        public static int WellbeingFrom(BaseComponent beaver, string need) => Has(beaver, need) ? Manager(beaver).GetNeedWellbeing(need) : 0;

        /// <summary>True when it is so low that the beaver looks for help, or gets sick or hurt.</summary>
        public static bool IsCritical(BaseComponent beaver, string need) => Has(beaver, need) && Manager(beaver).NeedIsInCriticalState(need);

        /// <summary>
        /// Adds points, and a number below 0 takes them away. The game keeps it between the need's limits. False when the beaver doesn't have this need or
        /// it is off. How much it does depends on the need's Effectiveness, as for food.
        /// </summary>
        public static bool Fill(BaseComponent beaver, string need, float points)
        {
            if (!Has(beaver, need) || float.IsNaN(points)) return false;
            var manager = Manager(beaver);
            if (!manager.NeedIsEnabled(need)) return false;
            // Needs that can't be wasted would refuse a portion that is too large.
            var room = points > 0f ? manager.NeedPointsToMax(need) : manager.GetNeedSpec(need).MinimumValue - manager.GetNeedPoints(need);
            var most = manager.GetNeedSpec(need).Effectiveness;
            if (most > 0f && Math.Abs(points * most) > Math.Abs(room)) points = room / most * .9999f; // a hair less, or rounding makes it too large again
            if (points == 0f) return true;
            manager.ApplyEffect(new InstantEffect(need, points, 1));
            return true;
        }

        /// <summary>Off: it stands still, and counts nothing for the wellbeing. It is on again when nobody keeps it off.</summary>
        public static bool Switch(BaseComponent beaver, string key, string need, bool on) => KitBeaver.Of(beaver)?.SwitchNeed(key, need, on) == true;

        /// <summary>Whose file a need comes from: the game or a mod, or several with a + between them. Null for an unknown one.</summary>
        public static string Source(string need)
        {
            var town = Town.Current;
            var spec = town?.FactionNeeds.GetBeaverNeeds().Concat(town.FactionNeeds.GetBotNeeds()).FirstOrDefault(one => one.Id == need);
            return spec == null ? null : town.SourceOf(town.FileOf(spec));
        }

        /// <summary>The needs that the game itself doesn't have, each with the mod it comes from. Every one of them raises the highest wellbeing that a town can reach.</summary>
        public static IReadOnlyDictionary<string, string> FromMods()
        {
            var town = Town.Current;
            if (town == null) return new Dictionary<string, string>();
            var needs = town.FactionNeeds.GetBeaverNeeds().Concat(town.FactionNeeds.GetBotNeeds()).GroupBy(need => need.Id).Select(same => same.First());
            return needs.Select(need => (need.Id, File: town.FileOf(need))).Where(need => !town.IsFromGame(need.File)).ToDictionary(need => need.Id, need => town.SourceOf(need.File));
        }

        /// <summary>In the player's language.</summary>
        internal static string NameOf(string need)
        {
            var town = Town.Current;
            var key = town.FactionNeeds.GetBeaverNeeds().Concat(town.FactionNeeds.GetBotNeeds()).First(one => one.Id == need).DisplayNameLocKey;
            return string.IsNullOrEmpty(key) ? need : town.Text(key);
        }

        internal static void TellWellbeing(KitBeaver beaver) => Entry.Tell(WellbeingChanged, beaver, "Needs.WellbeingChanged");

        internal static void Clear() => WellbeingChanged = null;

        private static NeedManager Manager(BaseComponent beaver)
        {
            var manager = KitBeaver.Of(beaver)?.GetComponent<NeedManager>();
            return manager ? manager : null;
        }
    }
}
