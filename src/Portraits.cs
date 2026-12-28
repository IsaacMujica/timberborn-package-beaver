using System;
using HarmonyLib;
using Timberborn.BaseComponentSystem;
using Timberborn.BeaverContaminationSystem;
using Timberborn.Beavers;
using Timberborn.SingletonSystem;
using UnityEngine;

namespace BeaverKit
{
    /// <summary>A look's own portrait in the panel. The game is only touched once a look brings one.</summary>
    public sealed class Portraits : IPostLoadableSingleton
    {
        private static bool _patched;

        private readonly LookBook _book;

        public Portraits(LookBook book) => _book = book;

        public void PostLoad()
        {
            if (_patched) return;
            foreach (var look in _book.All)
            {
                if (!look.HasPortrait(false) && !look.HasPortrait(true)) continue;
                try
                {
                    new Harmony(ModStarter.Id).Patch(Target(), postfix: new HarmonyMethod(typeof(Portraits), nameof(Choose)));
                    _patched = true;
                }
                catch (Exception error)
                {
                    Log.Problem("portraits stay as the game has them: " + error);
                }

                return;
            }
        }

        // The class is internal, so it is looked up by name.
        internal static System.Reflection.MethodInfo Target() =>
            AccessTools.Method(Type.GetType("Timberborn.BeaversUI.BeaverEntityBadge, Timberborn.BeaversUI", true), "GetEntityAvatar");

        private static void Choose(BaseComponent __instance, ref Sprite __result)
        {
            var book = Looks.Book;
            if (book == null) return;
            var looks = __instance.GetComponent<BeaverLooks>();
            var look = looks ? looks.Shown.Portrait : null;
            if (look == null) return;
            // A sick beaver keeps the game's green picture: the player has to see it.
            var sick = __instance.GetComponent<Contaminable>();
            if (sick && sick.IsContaminated) return;
            try
            {
                __result = (__instance.GetComponent<Child>() ? look.KitPortrait : look.Portrait)();
            }
            catch (Exception error)
            {
                book.Fail(look, "portrait", error);
                looks.Show();
            }
        }
    }
}
