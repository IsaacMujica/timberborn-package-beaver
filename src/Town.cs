using System;
using System.Collections.Generic;
using System.Linq;
using Timberborn.BlueprintSystem;
using Timberborn.BonusSystem;
using Timberborn.Characters;
using Timberborn.EntitySystem;
using Timberborn.GameFactionSystem;
using Timberborn.LifeSystem;
using Timberborn.Localization;
using Timberborn.MortalSystem;
using Timberborn.NeedSpecs;
using Timberborn.NotificationSystem;
using Timberborn.SingletonSystem;
using Timberborn.TickSystem;
using Timberborn.TimeSystem;
using Timberborn.WorkSystem;

namespace BeaverKit
{
    /// <summary>The open town: its beavers and bots, and everything that mods added for this town. All of it goes when the town closes.</summary>
    public sealed class Town : ILoadableSingleton, IUnloadableSingleton, ITickableSingleton
    {
        internal static Town Current { get; private set; }

        internal readonly FamilyBook Book;
        internal readonly BotKinds Kinds;
        internal readonly IDayNightCycle Clock;
        internal readonly LifeService Lives;
        internal readonly NotificationBus Notifications;
        internal readonly FactionNeedService FactionNeeds;
        internal readonly BlueprintSourceService Sources;
        internal readonly EntityRegistry Entities;
        internal readonly HashSet<string> BonusIds = new HashSet<string>();
        internal readonly HabitList Habits = new HabitList();
        internal readonly List<Rule> Rules = new List<Rule>();
        internal readonly Func<float> ShiftPassed;
        internal readonly Func<bool> IsWorkTime;
        private readonly ISpecService _specs;
        private readonly FactionService _factionService;
        private readonly BonusTypeSpecService _bonusTypes;
        private readonly EventBus _eventBus;
        private readonly ILoc _loc;
        private bool _started;
        private string _gameSource;
        private readonly Dictionary<string, KitBeaver> _beavers = new Dictionary<string, KitBeaver>();
        private readonly Dictionary<string, HashSet<KitBeaver>> _byMemory = new Dictionary<string, HashSet<KitBeaver>>();

        public Town(FamilyBook book, BotKinds kinds, IDayNightCycle clock, LifeService lives, NotificationBus notifications, FactionNeedService factionNeeds, BlueprintSourceService sources,
            EntityRegistry entities, ISpecService specs, FactionService factionService, BonusTypeSpecService bonusTypes, EventBus eventBus, WorkingHoursManager hours, ILoc loc)
        {
            Book = book;
            Kinds = kinds;
            Clock = clock;
            Lives = lives;
            Notifications = notifications;
            FactionNeeds = factionNeeds;
            Sources = sources;
            Entities = entities;
            _specs = specs;
            _factionService = factionService;
            _bonusTypes = bonusTypes;
            _eventBus = eventBus;
            _loc = loc;
            ShiftPassed = () => PartOfShift(Clock.HoursPassedToday, hours.EndHours, hours.WorkedPartOfDay * 24f);
            IsWorkTime = () => hours.AreWorkingHours;
            // From here on, so that another mod's Load() can call us whichever of us comes first.
            Clear();
            Current = this;
        }

        internal IReadOnlyCollection<KitBeaver> Beavers => _beavers.Values;

        /// <summary>In double, because the game's own day with fraction is a float and gets coarse in an old town.</summary>
        internal double Now => Clock.DayNumber + Clock.HoursPassedToday / 24.0;

        /// <summary>0 when the working hours begin, 1 when they end.</summary>
        internal static float PartOfShift(float now, float end, float length) => length <= 0f ? 1f : 1f - (end - now) / length;

        internal static Town Needed => Current ?? throw new InvalidOperationException("Package Beaver: no town is open. Add things from Load() of a singleton in the Game context.");

        public void Load()
        {
            _eventBus.Register(this);
            KitSettings.Changed += OnSettings;
            Patches.Use(typeof(Newborns));
            Patches.Use(typeof(NewBots));
            if (KitSettings.Family) Patches.Use(typeof(Births));
            var bonusTypes = _specs.GetSpecs<BonusTypeSpec>().ToList();
            foreach (var spec in bonusTypes) BonusIds.Add(spec.Id);
            // The game has a word for itself among the mods. A mod may add a bonus or a whole faction, but most bonuses are the game's.
            _gameSource = bonusTypes.GroupBy(spec => SourceOf(spec.Blueprint).Split(new[] { " + " }, StringSplitOptions.None)[0]).OrderByDescending(same => same.Count()).FirstOrDefault()?.Key;
            try
            {
                foreach (var spec in _specs.GetSpecs<BeaverRuleSpec>()) Read(spec);
            }
            catch (Exception error)
            {
                Log.Problem("a rule file can't be read, so it and the ones after it are left out: " + error);
            }

            if (Rules.Count > 0) Log.Write($"{Rules.Count} rules: {string.Join(", ", Rules.Select(rule => rule.Id))}");
        }

        public void Unload()
        {
            KitSettings.Changed -= OnSettings;
            if (Current == this) Clear();
        }

        public void Tick()
        {
            Habits.Settle(Beavers);
            if (_started) return;
            _started = true;
            // Everything of the save is there by now, so a building that isn't is gone.
            foreach (var beaver in Beavers.ToList()) beaver.CheckAway();
        }

        private static void Clear()
        {
            Current = null;
            Life.Clear();
            Work.Clear();
            Panel.Clear();
            Births.Clear();
            Family.Clear();
            Memory.Clear();
            Needs.Clear();
        }

        internal KitBeaver Find(string id) => id != null && _beavers.TryGetValue(id, out var beaver) && beaver ? beaver : null;

        internal void Join(KitBeaver beaver)
        {
            _beavers[beaver.Id] = beaver;
            Moments.Current?.Meet(beaver);
            foreach (var key in beaver.Memories.Keys) Remember(beaver, key, true);
        }

        internal void Leave(KitBeaver beaver)
        {
            // When a kit has grown up, its number belongs to the adult by now.
            if (_beavers.TryGetValue(beaver.Id, out var now) && now == beaver) _beavers.Remove(beaver.Id);
            foreach (var key in beaver.Memories.Keys) Remember(beaver, key, false);
        }

        internal void Remember(KitBeaver beaver, string key, bool has)
        {
            if (!_byMemory.TryGetValue(key, out var beavers)) _byMemory[key] = beavers = new HashSet<KitBeaver>();
            if (has) beavers.Add(beaver);
            else beavers.Remove(beaver);
        }

        internal IEnumerable<KitBeaver> WithMemory(string key) => _byMemory.TryGetValue(key, out var beavers) ? beavers : Enumerable.Empty<KitBeaver>();

        [OnEvent]
        public void OnDying(PreMortalDiedEvent died) => Of(died.Mortal)?.TellDeath(true);

        [OnEvent]
        public void OnKilled(CharacterKilledEvent killed) => Of(killed.Character)?.TellDeath(false);

        [OnEvent]
        public void OnDeleted(EntityDeletedEvent deleted)
        {
            // Bodies that are away are few, and most games have none.
            if (Life.AwayOwners.Count == 0) return;
            var id = deleted.Entity.EntityId.ToString("N");
            foreach (var beaver in Beavers.Where(beaver => beaver.AwayPlace == id).ToList()) beaver.ComeBack();
        }

        private static KitBeaver Of(Timberborn.BaseComponentSystem.BaseComponent beaver) => KitBeaver.Of(beaver);

        private void Read(BeaverRuleSpec spec)
        {
            var rule = Rule.From(spec, _factionService.Current.Id, out var problem);
            if (problem != null) Log.Problem($"rule {BotKinds.Of(spec, spec.Id, default).Id} of {SourceOf(spec.Blueprint)} is left out: {problem}");
            if (rule == null) return;
            if (Rules.RemoveAll(one => one.Id == rule.Id) > 0) Log.Problem($"rule {rule.Id} is there twice. The one of {SourceOf(spec.Blueprint)} counts");
            Rules.Add(rule);
            if (spec.Habit != null) rule.AddHabit(spec.Habit);
            if (!string.IsNullOrEmpty(spec.TitleLocKey)) rule.AddTitle(_loc.T(spec.TitleLocKey));
        }

        /// <summary>False while the save is still being put together.</summary>
        internal bool Started => _started;

        internal string Report() =>
            $"{Beavers.Count} beavers and bots, {Book.People.Count} in the family book, {Rules.Count} rules\nhabits: "
            + string.Join(", ", Habits.All.Select(habit => habit.Id + " " + habit.Place + (habit.Broken ? " OFF after an error" : "")));

        /// <summary>
        /// For hunger, thirst and every food the game uses a copy, changed by the difficulty, and it only knows the file of the first one.
        /// </summary>
        internal Blueprint FileOf(NeedSpec need) => _specs.GetSpecs<NeedSpec>().FirstOrDefault(one => one.Id == need.Id)?.Blueprint ?? need.Blueprint;

        internal string SourceOf(Blueprint blueprint)
        {
            try
            {
                return string.Join(" + ", Sources.Get(blueprint).Sources.Distinct());
            }
            catch (KeyNotFoundException)
            {
                return "an unknown mod";
            }
        }

        /// <summary>A mod that only adds to a file of the game is named second, so the first one made the file.</summary>
        internal bool IsFromGame(Blueprint blueprint)
        {
            try
            {
                return (Sources.Get(blueprint).Sources.FirstOrDefault() ?? "") == _gameSource;
            }
            catch (KeyNotFoundException)
            {
                return false;
            }
        }

        internal string Text(string key) => _loc.T(key);

        internal string Text(string key, string part) => _loc.T(key, part);

        private void OnSettings()
        {
            if (KitSettings.Family) Patches.Use(typeof(Births));
            foreach (var beaver in Beavers.ToList()) beaver.OnSettings();
        }
    }
}
