using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Timberborn.BaseComponentSystem;
using UnityEngine;

namespace BeaverKit
{
    /// <summary>
    /// The looks of beavers, for other mods. Call it on the main thread. Add looks from Load() of a singleton of yours in the Game context;
    /// they are forgotten when the player leaves the town. Every beaver argument may be any component of the beaver.
    /// </summary>
    public static class Looks
    {
        /// <summary>For all of Package Beaver. 1 had only Looks; 3 added bodies, titles and shares of the shift; 4 hat models; 5 pulling, shades and sizes; 6 things on the back, bots, life stories and SetShown; 7 poses and moments.</summary>
        public const int ApiVersion = 10;

        // The parts that the player can switch off, for IsOn.
        public const string Fur = "Fur";
        public const string Marks = "Marks";
        public const string Dye = "Dye";
        /// <summary>Things on the back too.</summary>
        public const string Hats = "Hats";
        public const string Bodies = "Bodies";
        public const string Portraits = "Portraits";
        public const string Family = "Family";
        public const string Habits = "Habits";
        public const string Bonuses = "Bonuses";
        public const string Animations = "Animations";

        /// <summary>Not a switch of its own: the player switches it with Hats.</summary>
        internal const string Back = "Back";

        internal static LookBook Book;
        private static readonly HashSet<string> HiddenStarts = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>True while a town is open.</summary>
        public static bool IsReady => Book != null;

        /// <summary>A beaver got, lost or ended a look that was given to it. Not raised for looks that come from a rule.</summary>
        public static event Action<BaseComponent> Changed;

        /// <summary>False when the player switched that part off, so that your panel promises nothing that can't show.</summary>
        public static bool IsOn(string part) => KitSettings.IsOn(part);

        /// <summary>
        /// Something drawn over the fur, under work clothes and bandages. `picture` gets the first beaver that needs it, adult or kit, and all
        /// others of that age share the answer. Keep the picture until the town closes; it stays yours to destroy.
        /// In a `group` a beaver has one look at a time, and the newest replaces the older one for good. A higher `order` is drawn later, so on top.
        /// </summary>
        public static void AddMark(string id, Func<BaseComponent, Texture> picture, string group = null, int order = 0) =>
            Add(new Look { Id = id, Group = group, MarkOrder = order, Mark = picture, KitMark = picture });

        /// <summary>A whole fur picture. The highest `priority` wins.</summary>
        public static void AddFur(string id, Func<BaseComponent, Texture> picture, string group = null, int priority = 0) =>
            Add(new Look { Id = id, Group = group, Priority = priority, Fur = picture, KitFur = picture });

        /// <summary>One colour over fur and marks; its alpha is the strength, about 0.4 is usual. The newest one given shows, and the one before it comes back when it ends.</summary>
        public static void AddDye(string id, Color color, string group = null) => Add(new Look { Id = id, Group = group, Dye = color });

        /// <summary>
        /// A lighter, darker or redder coat: this colour is multiplied into fur, marks and dye. It draws no picture, so it costs no memory. White changes nothing.
        /// The highest `priority` wins.
        /// </summary>
        public static void AddShade(string id, Color color, string group = null, int priority = 0) =>
            Add(new Look { Id = id, Group = group, Priority = priority, Shade = new Color(color.r, color.g, color.b, 1f) });

        /// <summary>A slightly smaller or larger beaver, from 0.8 to 1.2, with its hat and tools. Only what you see: speed, seats and the place to click stay.</summary>
        public static void AddSize(string id, float size, string group = null, int priority = 0) =>
            Add(new Look { Id = id, Group = group, Priority = priority, Size = Math.Clamp(size, Look.SmallestSize, Look.LargestSize) });

        /// <summary>A thing on the head of adults: an AttachmentId that your mod appends to BeaverAdult.blueprint.json. A job's own hat always wins.</summary>
        public static void AddHat(string id, string attachment, string group = null, int priority = 0) =>
            Add(new Look { Id = id, Group = group, Priority = priority, Hat = new Worn { Attachment = attachment } });

        /// <summary>A hat with a model of your own: the path of a blueprint file of your mod with a model in it. Position and rotation count from the head's bone.</summary>
        public static void AddHatModel(string id, string model, Vector3 position = default, Vector3 rotation = default, float scale = 1f, string group = null, int priority = 0) =>
            Add(new Look { Id = id, Group = group, Priority = priority, Hat = new Worn { Model = model, Position = position, Rotation = rotation, Scale = scale } });

        /// <summary>
        /// A thing on the back of adults, such as a cape: an AttachmentId as for AddHat. What the game puts there wins: the backpack of haulers and gatherers,
        /// and the builder's hammer. The player switches it with the hats.
        /// </summary>
        public static void AddBack(string id, string attachment, string group = null, int priority = 0) =>
            Add(new Look { Id = id, Group = group, Priority = priority, Back = new Worn { Attachment = attachment } });

        /// <summary>The same with a model of your own, as for AddHatModel. Position and rotation count from the bone of the back.</summary>
        public static void AddBackModel(string id, string model, Vector3 position = default, Vector3 rotation = default, float scale = 1f, string group = null, int priority = 0) =>
            Add(new Look { Id = id, Group = group, Priority = priority, Back = new Worn { Model = model, Position = position, Rotation = rotation, Scale = scale } });

        /// <summary>
        /// Lets bots have a look that was added by a call; in a file it is "Age": "Bot". A bot has other bones, another shape and no fur, so try each one:
        /// a mark needs a picture made for its body. Portraits and kits' parts do nothing for bots.
        /// </summary>
        public static void AllowBots(string id)
        {
            if (Book?.Find(id) is not { Bots: false } look) return;
            look.Bots = true;
            Book.ShowAll();
        }

        /// <summary>
        /// Hides all looks, moments and actions whose id starts with this text, from files too, or shows them again; for a switch in your own settings. Call it at any time, also
        /// before a town is open. It holds until the game is closed. A hidden look counts as not there, but beavers keep what was given to them.
        /// </summary>
        public static void SetShown(string idStart, bool shown)
        {
            if (string.IsNullOrEmpty(idStart)) throw new ArgumentException("Package Beaver: SetShown needs the start of an id.");
            if (shown ? HiddenStarts.Remove(idStart) : HiddenStarts.Add(idStart))
            {
                Book?.Hide();
                Moments.Current?.Refresh();
            }
        }

        internal static bool IsHidden(string id) => HiddenStarts.Any(start => id.StartsWith(start, StringComparison.Ordinal));

        /// <summary>
        /// Another body: the path of a blueprint file of your mod with a model in it, for adults and for kits, or null for one of them. It plays its own
        /// clips with the same names as the game's body. `picture` is put on it as its fur, or null for what the model has.
        /// </summary>
        public static void AddBody(string id, string adult, string kit = null, Func<BaseComponent, Texture> picture = null, string group = null, int priority = 0) =>
            Add(new Look { Id = id, Group = group, Priority = priority, Body = adult, KitBody = kit, BodyPicture = picture });

        /// <summary>Takes a look out of this town, for all beavers. What was given stays in the save.</summary>
        public static void Remove(string id) => Book?.Remove(id);

        /// <summary>True when a file or a call has added this look for the faction in play.</summary>
        public static bool Exists(string id) => Book?.Find(id) != null;

        /// <summary>Gives a look to one beaver. It is saved, and a kit keeps it when it grows up. `days` may have a fraction; 0 means until you take it.</summary>
        public static bool Give(BaseComponent beaver, string id, float days = 0f) => Give(beaver, id, days, false);

        /// <summary>The same, for a choice that the player made. It comes before every priority.</summary>
        public static bool Pick(BaseComponent beaver, string id) => Give(beaver, id, 0f, true);

        /// <summary>False when the beaver didn't have it from Give or Pick.</summary>
        public static bool Take(BaseComponent beaver, string id) => Of(beaver) is { } looks && looks.Take(id);

        /// <summary>True when it was given, also while something else covers it.</summary>
        public static bool Has(BaseComponent beaver, string id) => Of(beaver)?.Given.Any(given => given.Id == id) == true;

        /// <summary>Which look of this group was given to the beaver, or null. Ask this first when you bring over data from an older save.</summary>
        public static string InGroup(BaseComponent beaver, string group) =>
            Of(beaver)?.Given.Select(given => Book.Find(given.Id)).FirstOrDefault(look => look != null && look.Group == group)?.Id;

        /// <summary>0 when it doesn't have the look or keeps it for good.</summary>
        public static float DaysLeft(BaseComponent beaver, string id)
        {
            var until = Of(beaver)?.Given.FirstOrDefault(given => given.Id == id)?.Until ?? 0;
            return until > 0 ? (float)Math.Max(0, until - Book.Now) : 0f;
        }

        /// <summary>All looks of a beaver, from rules too, also those that something else covers.</summary>
        public static IReadOnlyList<string> All(BaseComponent beaver) =>
            Of(beaver)?.Shown.Active.Select(look => look.Id).ToList() ?? new List<string>();

        /// <summary>What each look does in this town, and which ones had to give way to another.</summary>
        public static string Report()
        {
            if (Book == null) return "no town is open";
            var text = new StringBuilder();
            var beavers = Book.Beavers;
            text.Append($"{Book.All.Count} looks, {beavers.Count} beavers and bots");
            foreach (var look in Book.All.OrderBy(look => look.Id, StringComparer.Ordinal))
            {
                text.Append($"\n{look.Id}{(look.Source == "" ? "" : " (" + look.Source + ")")}: {beavers.Count(beaver => beaver.Shown.Active.Contains(look))} beavers");
                if (look.Broken) text.Append(", OFF after an error");
                if (look.Hidden) text.Append(", hidden by its mod");
            }

            foreach (var pair in beavers.SelectMany(beaver => beaver.Shown.GaveWay).GroupBy(pair => pair).OrderByDescending(group => group.Count()))
            {
                text.Append($"\n{pair.Key.Part}: {pair.Key.Other.Id} gave way to {pair.Key.Winner.Id} on {pair.Count()} beavers");
            }

            return text.ToString();
        }

        internal static void Clear()
        {
            Book = null;
            Changed = null;
        }

        internal static void Tell(BeaverLooks beaver)
        {
            if (Changed == null) return;
            foreach (Action<BaseComponent> listener in Changed.GetInvocationList())
            {
                try
                {
                    listener(beaver);
                }
                catch (Exception error)
                {
                    Log.Problem($"a mod that listens to Looks.Changed failed ({listener.Method.DeclaringType}): {error}");
                }
            }
        }

        private static void Add(Look look)
        {
            if (Book == null) throw new InvalidOperationException("Package Beaver: add looks while a town loads, from Load() of a singleton in the Game context.");
            Book.Add(look);
        }

        private static bool Give(BaseComponent beaver, string id, float days, bool picked)
        {
            var looks = Of(beaver);
            if (looks == null || Book.Find(id) is not { } look || looks.IsBot && !look.Bots) return false;
            looks.Give(id, days > 0f ? Book.Now + days : 0, picked);
            return true;
        }

        private static BeaverLooks Of(BaseComponent beaver)
        {
            if (Book == null || !beaver) return null;
            var looks = beaver.GetComponent<BeaverLooks>();
            return looks ? looks : null;
        }
    }
}
