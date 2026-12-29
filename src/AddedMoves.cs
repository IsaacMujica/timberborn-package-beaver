using System.Collections.Generic;
using HarmonyLib;
using Timberborn.CharacterModelSystem;

namespace BeaverKit
{
    /// <summary>
    /// Another mod may give beavers animations under names of its own. The game saves the name of the one that a beaver plays, and a town with a name that is gone,
    /// because that mod was removed, doesn't load any more. So when Habits.Play uses such a name, the save says that the beaver stands for the rest of the time.
    /// </summary>
    internal static class AddedMoves
    {
        // Every body of the game has it.
        internal const string Standing = "ForcedIdle";

        private static readonly HashSet<string> Stock = new HashSet<string>
        {
            "BeaverAdult_idle_tapping_tail", "BeaverAdult_idle_watching", "BeaverChild_idle_clapping", "BeaverChild_idle_waiting", "BeaverChild_idle_watching", "Building", "CarryInHands", "CarryOnArm", "CharacterControl",
            "Charging", "Contaminated", "Cutting", "CuttingFlipped", "Dancing", "Dead", "DeadNoAnimation", "Detailing", "Exercising",
            "Floating", "FloatingSleeping", "Flying", "ForcedAPose", "ForcedIdle", "ForcedSwimming", "ForcedWalking", "Jumping", "Massaging",
            "MovingDown", "MovingUp", "NoEnergy", "NoFuel", "Piloting", "Planting", "Punching", "PushingWork", "RunningProhibited",
            "Scratching", "Showering", "Sitting", "Sleeping", "Stepping", "Stranded", "Swimming", "Swinging", "TeethSharpening",
            "Walking", "WalkingSpeed", "WalkingWork", "Working", "WorkingSpeed", "WorkshopSpeed", "Zipline", "ZiplineDown", "ZiplineUp"
        };

        private static readonly HashSet<string> Played = new HashSet<string>();

        internal static bool IsStock(string name) => Stock.Contains(name);

        /// <summary>False when it can't be kept out of the save, so it mustn't be played.</summary>
        internal static bool CanPlay(string name)
        {
            if (Stock.Contains(name)) return true;
            if (!Patches.Use(typeof(AddedMoves))) return false;
            Played.Add(name);
            return true;
        }

        internal static string Saved(string name) => name != null && Played.Contains(name) ? Standing : name;

        [HarmonyPatch(typeof(AnimateExecutor), nameof(AnimateExecutor.Save))]
        private static class Save
        {
            private static void Prefix(ref string ____animationName, out string __state)
            {
                __state = ____animationName;
                ____animationName = Saved(____animationName);
            }

            private static void Finalizer(ref string ____animationName, string __state) => ____animationName = __state;
        }
    }
}
