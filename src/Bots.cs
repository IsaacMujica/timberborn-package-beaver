using System;
using System.Collections.Generic;
using System.Linq;
using Timberborn.BaseComponentSystem;

namespace BeaverKit
{
    /// <summary>
    /// Kinds of bots, which come from BotKindSpec files (docs/BOTS.md). A bot keeps its kind in the save. Without Package Beaver, or without the mod that the kind belongs to,
    /// it is a bot of the game like any other.
    /// </summary>
    public static class Bots
    {
        /// <summary>The ids of all kinds that this faction has.</summary>
        public static IReadOnlyList<string> Kinds => Town.Current?.Kinds.All.Select(kind => kind.Id).ToList() ?? new List<string>();

        /// <summary>Null for a bot of the game's own kind, for a beaver, and while the mod of its kind is missing.</summary>
        public static string KindOf(BaseComponent bot) => KitBeaver.Of(bot)?.Kind;

        /// <summary>All living bots of this kind. Null for those of the game's own kind.</summary>
        public static IEnumerable<BaseComponent> Of(string kind) => Town.Current?.Beavers.Where(one => one.IsBot && one.Alive && one.Kind == kind) ?? Enumerable.Empty<BaseComponent>();

        /// <summary>
        /// Makes this bot one of that kind, or with null one of the game's own. Its look, its bonuses and its needs change at once; its name stays. False for a beaver and
        /// for a kind that isn't there.
        /// </summary>
        public static bool SetKind(BaseComponent bot, string kind) => KitBeaver.Of(bot) is { IsBot: true } one && (kind == null || Town.Needed.Kinds.Find(kind) != null) && one.SetKind(kind);
    }
}
