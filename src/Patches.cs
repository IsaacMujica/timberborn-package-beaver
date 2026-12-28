using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;

namespace BeaverKit
{
    /// <summary>
    /// Changes to the game's own methods. Each part is changed only when it is first used, so a game in which no mod uses it runs the game's code.
    /// </summary>
    internal static class Patches
    {
        private static readonly Dictionary<Type, bool> Done = new Dictionary<Type, bool>();

        /// <summary>`part` holds the Harmony patches. False when the game has changed and they don't fit any more.</summary>
        internal static bool Use(Type part)
        {
            if (Done.TryGetValue(part, out var works)) return works;
            try
            {
                var harmony = new Harmony(ModStarter.Id);
                foreach (var patch in part.GetNestedTypes(BindingFlags.NonPublic)) harmony.CreateClassProcessor(patch).Patch();
                works = true;
            }
            catch (Exception error)
            {
                Log.Problem($"{part.Name} can't be used with this version of the game: {error}");
            }

            Done[part] = works;
            return works;
        }
    }
}
