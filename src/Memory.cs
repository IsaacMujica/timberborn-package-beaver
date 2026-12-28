using System;
using System.Collections.Generic;
using System.Linq;
using Timberborn.BaseComponentSystem;

namespace BeaverKit
{
    /// <summary>
    /// Texts that a mod keeps for a beaver or bot, each under a key. They are saved, and a kit keeps them when it grows up. Start a key with your
    /// mod's name. Other mods can read them. They stay in the save while your mod is missing.
    /// </summary>
    public static class Memory
    {
        internal static readonly List<GrowUp> GrowUps = new List<GrowUp>();
        internal static readonly HashSet<string> KeptKeys = new HashSet<string>();

        /// <summary>An empty text or null forgets it. False for something that is no beaver or bot, or when there was nothing to forget.</summary>
        public static bool Set(BaseComponent beaver, string key, string text)
        {
            if (string.IsNullOrWhiteSpace(key)) throw new ArgumentException("Package Beaver: a memory needs a key.");
            return KitBeaver.Of(beaver)?.Remember(key, text) == true;
        }

        /// <summary>For data from an older save: true when it was empty and has your text now.</summary>
        public static bool SetIfEmpty(BaseComponent beaver, string key, string text) => Get(beaver, key) == null && Set(beaver, key, text);

        /// <summary>Null when there is nothing.</summary>
        public static string Get(BaseComponent beaver, string key) => KitBeaver.Of(beaver) is { } kit && kit.Memories.TryGetValue(key, out var text) ? text : null;

        /// <summary>By the beaver's number in Family. After its death only keys that were named in Keep.</summary>
        public static string GetById(string id, string key)
        {
            var town = Town.Current;
            if (town == null) return null;
            if (town.Find(id) is { } living) return Get(living, key);
            return town.Book.Find(id)?.Kept.TryGetValue(key, out var text) == true ? text : null;
        }

        /// <summary>Everybody in this town who has something under this key. Quick: it doesn't look at the others.</summary>
        public static IReadOnlyList<BaseComponent> With(string key) => Town.Current?.WithMemory(key).Where(beaver => beaver).Cast<BaseComponent>().ToList() ?? new List<BaseComponent>();

        /// <summary>
        /// Changes your text when a kit grows up: it gets the kit, the adult and the text, and returns the new one, or null to forget it.
        /// Without this the adult keeps the text as it is. Call it in Load().
        /// </summary>
        public static void OnGrowUp(string key, Func<BaseComponent, BaseComponent, string, string> change)
        {
            _ = Town.Needed;
            GrowUps.RemoveAll(one => one.Id == key);
            GrowUps.Add(new GrowUp(key, change));
        }

        /// <summary>Keeps this text in the family book after a beaver's death. Call it in Load().</summary>
        public static void Keep(string key)
        {
            _ = Town.Needed;
            KeptKeys.Add(key);
        }

        internal static void Clear()
        {
            GrowUps.Clear();
            KeptKeys.Clear();
        }

        internal sealed class GrowUp : Entry
        {
            private readonly Func<BaseComponent, BaseComponent, string, string> _change;

            internal GrowUp(string key, Func<BaseComponent, BaseComponent, string, string> change) : base(key) => _change = change;

            internal void Apply(KitBeaver kit, KitBeaver adult)
            {
                if (!adult.Memories.TryGetValue(Id, out var text)) return;
                adult.Remember(Id, Run(() => _change(kit, adult, text), text));
            }
        }
    }
}
