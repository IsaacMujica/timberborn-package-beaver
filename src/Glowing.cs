using HarmonyLib;
using Timberborn.SelectionSystem;

namespace BeaverKit
{
    /// <summary>
    /// The game colours what it highlights through each beaver's own materials. Hats share theirs, so they are told here. It is called when a highlight
    /// begins, changes or ends, not all the time.
    /// </summary>
    internal static class Glowing
    {
        [HarmonyPatch(typeof(HighlightableObject), nameof(HighlightableObject.UpdateColorAndHighlight))]
        private static class Changed
        {
            private static void Postfix(HighlightableObject __instance, bool ____isHighlighted) => __instance.GetComponent<BeaverLooks>()?.Glow(____isHighlighted);
        }
    }
}
