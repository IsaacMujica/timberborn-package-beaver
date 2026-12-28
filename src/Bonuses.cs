using System.Collections.Generic;
using System.Linq;
using Timberborn.BaseComponentSystem;
using Timberborn.BonusSystem;

namespace BeaverKit
{
    /// <summary>
    /// The game's bonuses for one beaver or bot, such as "WorkingSpeed", "MovementSpeed", "CarryingCapacity", "LifeExpectancy". Each one is yours under
    /// a key, so setting it again never adds it twice. They are not saved: set them when Life.Appeared tells you about a beaver.
    /// </summary>
    public static class Bonuses
    {
        /// <summary>All ids in this game, those from mods too.</summary>
        public static IReadOnlyCollection<string> Ids => Town.Current?.BonusIds.ToList() ?? new List<string>();

        /// <summary>0.2 is 20% more, -0.2 is 20% less, 0 takes it off. All mods' bonuses are added up. False for an unknown bonus.</summary>
        public static bool Set(BaseComponent beaver, string key, string bonus, float delta) => KitBeaver.Of(beaver)?.AddBonus(key, bonus, delta) == true;

        /// <summary>
        /// Scales the total of all bonuses: with 1.25 a beaver at 160% gets 200%. 1 takes it off. It stays right when other bonuses change. Use it when
        /// something must be worth the same for everybody.
        /// </summary>
        public static bool Scale(BaseComponent beaver, string key, string bonus, float factor) => KitBeaver.Of(beaver)?.ScaleBonus(key, bonus, factor) == true;

        /// <summary>What counts in the end, from all mods and the game: 1 is the usual.</summary>
        public static float Total(BaseComponent beaver, string bonus) =>
            KitBeaver.Of(beaver) is { } kit && Town.Current.BonusIds.Contains(bonus) && kit.GetComponent<BonusManager>() is { } manager && manager ? manager.Multiplier(bonus) : 1f;
    }
}
