using HarmonyLib;
using Timberborn.Characters;
using UnityEngine;

namespace BeaverKit
{
    /// <summary>A mod may give a beaver another fur at any moment and tells nobody. The marks then go on that one, a frame later. Only used once a picture of ours is on a beaver.</summary>
    internal static class OtherFurs
    {
        [HarmonyPatch(typeof(CharacterMaterialModifier), nameof(CharacterMaterialModifier.SetTexture))]
        private static class Changed
        {
            private static void Postfix(CharacterMaterialModifier __instance, int propertyId, Texture texture) => __instance.GetComponent<BeaverLooks>()?.HasNewFur(propertyId, texture);
        }
    }
}
