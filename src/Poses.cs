using System;
using Timberborn.BaseComponentSystem;
using UnityEngine;

namespace BeaverKit
{
    /// <summary>
    /// Plays a pose, from a file (BeaverPoseSpec) of any mod or one of Package Beaver's own, when only your code knows the moment. For moments that the game
    /// knows, a BeaverMomentSpec file is enough. A pose goes on top of what the beaver does, so it costs no time and is never saved. One at a time: a place in
    /// a building and a cart come first, and one that is running isn't interrupted.
    /// </summary>
    public static class Poses
    {
        /// <summary>False when no file has this Id, or its file was left out.</summary>
        public static bool Has(string pose) => pose != null && Poser.Current?.Find(pose) != null;

        /// <summary>
        /// A pose that repeats goes on until Stop, any other ends by itself. One for walking rests while the beaver stands. Every other one ends when the beaver
        /// walks away, so keep it where it is, for example with Habits.Wait. False when it can't play now, also for a pose that plays once while the game runs faster than x3.
        /// </summary>
        public static bool Play(BaseComponent beaver, string owner, string pose)
        {
            if (string.IsNullOrEmpty(owner)) throw new ArgumentException("Package Beaver: Poses.Play needs the name of your mod.");
            return KitBeaver.Of(beaver) is { } kit && Poser.Current?.Find(pose) is { } motion && Poser.Current.Play(kit, owner, motion);
        }

        public static bool Stop(BaseComponent beaver, string owner) => KitBeaver.Of(beaver) is { } kit && Poser.Current?.PlayedBy(kit) == owner && owner != null && Poser.Current.Stop(kit);

        /// <summary>The Id of the pose or the game's animation that plays through Poses or a moment, or null.</summary>
        public static string Playing(BaseComponent beaver) => KitBeaver.Of(beaver) is { } kit ? Poser.Current?.Playing(kit) : null;

        /// <summary>
        /// Everybody within so many tiles whom the player can see and who has nothing to do, or is walking when the pose is for that. They don't start all at
        /// once. Returns how many will.
        /// </summary>
        public static int PlayNear(Vector3 place, float tiles, string owner, string pose)
        {
            if (string.IsNullOrEmpty(owner)) throw new ArgumentException("Package Beaver: Poses.PlayNear needs the name of your mod.");
            return Moments.Current is { } moments && Poser.Current?.Find(pose) is { } motion ? moments.Call(place, tiles, owner, motion) : 0;
        }

        /// <summary>The same as Looks.SetShown: hides all moments and actions whose Id starts with this text, or shows them again; for a switch in your own settings.</summary>
        public static void SetShown(string idStart, bool shown) => Looks.SetShown(idStart, shown);
    }
}
