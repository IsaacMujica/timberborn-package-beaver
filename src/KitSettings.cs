using System;

namespace BeaverKit
{
    /// <summary>The player's switches. Without Mod Settings everything is on.</summary>
    internal static class KitSettings
    {
        internal const int UsualMemoryLimit = 256;

        internal static bool Fur = true, Marks = true, Dye = true, Hats = true, Bodies = true, Portraits = true, Photos = true, KeepFur = true;

        internal static bool Family = true, FamilyPanel = true, FoldNeeds = true, Habits = true, Bonuses = true, Moves = true, Moments = true, CalmWhenFast = true;

        internal const int UsualHatDistance = 90;

        internal static bool SkipFarHats = true;

        /// <summary>In tiles from the camera. The game starts at 32 and zooms out to about 150.</summary>
        internal static int HatDistance = UsualHatDistance;

        /// <summary>Megabytes on the graphics card for drawn pictures.</summary>
        internal static int MemoryLimit = UsualMemoryLimit;

        internal static event Action Changed;

        internal static void Tell() => Changed?.Invoke();

        internal static bool IsOn(string part) => part switch
        {
            Looks.Fur => Fur,
            Looks.Marks => Marks,
            Looks.Dye => Dye,
            Looks.Hats => Hats,
            Looks.Bodies => Bodies,
            Looks.Portraits => Portraits,
            Looks.Family => Family,
            Looks.Habits => Habits,
            Looks.Bonuses => Bonuses,
            Looks.Animations => Moves,
            _ => false
        };
    }
}
