using HarmonyLib;
using Timberborn.BaseComponentSystem;
using Timberborn.CharacterModelSystem;
using UnityEngine;

namespace BeaverKit
{
    /// <summary>
    /// How the body of a beaver or bot moves. An animation that a model doesn't have gives a line in the log and is left out. The clips of each model are
    /// listed in docs/ANIMATIONS.md. To let a beaver play one by itself, use Habits.Play.
    /// </summary>
    public static class Moves
    {
        private static readonly AccessTools.FieldRef<CharacterModel, Transform> Target = AccessTools.FieldRefAccess<CharacterModel, Transform>("_target");

        /// <summary>False, with one line in the log for each name, when this body has no such animation.</summary>
        public static bool Has(BaseComponent beaver, string animation)
        {
            var kit = KitBeaver.Of(beaver);
            if (!kit || string.IsNullOrEmpty(animation)) return false;
            if (kit.GetComponent<CharacterAnimator>().HasParameter(animation)) return true;
            Log.Once($"{kit.Name} has no animation \"{animation}\". Names are different for adults, kits and bots");
            return false;
        }

        /// <summary>Turns the body, not up or down. Walking turns it again.</summary>
        public static bool Face(BaseComponent beaver, Vector3 toward)
        {
            if (!(Model(beaver) is { } model)) return false;
            model.LookToward(toward);
            return true;
        }

        /// <summary>
        /// Puts the body on `place` in every frame until Free, also when the place moves: a seat, a sled, a boat. A dead body keeps lying. One mod at a time,
        /// and not saved, so do it again after loading. Keep the beaver busy meanwhile, or it walks on without its body.
        /// </summary>
        public static bool Place(BaseComponent beaver, string owner, Transform place, string animation = null)
        {
            var kit = KitBeaver.Of(beaver);
            if (!KitSettings.Moves || !(Model(beaver) is { } model) || !place || owner == null || kit.PlacedBy != null && kit.PlacedBy != owner) return false;
            if (PullsFor(kit) is { } puller && puller != owner) return false;
            Poser.Current?.Stop(kit);
            kit.PlacedBy = owner;
            if (kit.Alive && animation != null && Has(kit, animation))
            {
                model.AnimateFollowingTarget(place, animation);
                return true;
            }

            model.StopAnimating();
            model.Show();
            Target(model) = place;
            StayDown(kit);
            return true;
        }

        /// <summary>The body is where the beaver is again.</summary>
        public static bool Free(BaseComponent beaver, string owner)
        {
            if (!(KitBeaver.Of(beaver) is { } kit) || kit.PlacedBy == null || kit.PlacedBy != owner) return false;
            kit.PlacedBy = null;
            kit.GetComponent<CharacterModel>().StopAnimating();
            StayDown(kit);
            return true;
        }

        public static string PlacedBy(BaseComponent beaver) => KitBeaver.Of(beaver)?.PlacedBy;

        /// <summary>
        /// Lets the beaver pull `vehicle`, a cart or a sled of yours, until StopPulling: it follows at `ropeLength` tiles, measured from the beaver to the
        /// pivot of the vehicle, and its +z side points to the beaver. An adult leans into it with both arms back; kits and bots walk as usual. The hands
        /// are .14 to each side, .21 high and .08 behind the beaver, so shafts and ropes of the vehicle end there. One mod at a time, and not saved, so do
        /// it again after loading. It ends by itself when the beaver dies. You still send the beaver where it should go.
        /// </summary>
        public static bool Pull(BaseComponent beaver, string owner, Transform vehicle, float ropeLength = 1.1f) =>
            KitBeaver.Of(beaver) is { } kit && Pulling.Current?.Start(kit, owner, vehicle, ropeLength) == true;

        /// <summary>
        /// Lets the beaver push `vehicle`, a wheelbarrow of yours, until StopPulling: its pivot stays `ahead` tiles in front of the beaver, and its +z side
        /// points away from it. While it walks, an adult, a kit or a bot holds both hands out to the handles; docs/MODDERS.md says where they are. All
        /// else is as for Pull.
        /// </summary>
        public static bool Push(BaseComponent beaver, string owner, Transform vehicle, float ahead = .6f) =>
            KitBeaver.Of(beaver) is { } kit && Pulling.Current?.Start(kit, owner, vehicle, ahead, true) == true;

        /// <summary>The vehicle stays where it is. For Push too.</summary>
        public static bool StopPulling(BaseComponent beaver, string owner) => KitBeaver.Of(beaver) is { } kit && Pulling.Current?.Stop(kit, owner) == true;

        public static string PullsFor(BaseComponent beaver) => KitBeaver.Of(beaver) is { } kit ? Pulling.Current?.PulledBy(kit) : null;

        /// <summary>Leaving a seat ends its animation, and a body would stand up.</summary>
        private static void StayDown(KitBeaver kit)
        {
            if (!kit.Alive) kit.GetComponent<CharacterAnimator>().SetBool("DeadNoAnimation", true);
        }

        private static CharacterModel Model(BaseComponent beaver)
        {
            var model = KitBeaver.Of(beaver)?.GetComponent<CharacterModel>();
            return model ? model : null;
        }
    }
}
