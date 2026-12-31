using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using HarmonyLib;
using Timberborn.BaseComponentSystem;
using Timberborn.BehaviorSystem;
using Timberborn.BlueprintSystem;
using Timberborn.CharacterModelSystem;
using Timberborn.EnterableSystem;
using Timberborn.InventoryNeedSystem;
using Timberborn.SingletonSystem;
using Timberborn.SlotSystem;
using Timberborn.TemplateSystem;
using Plain = System.Numerics;

namespace BeaverKit
{
    /// <summary>One file about places in buildings, read and checked.</summary>
    internal sealed class ActionRule
    {
        private readonly string[] _buildings;
        private readonly string _slot;
        private readonly float _chance;

        private ActionRule(string id, string[] buildings, string slot, PoseMotion motion, float stay, float chance, bool inTurns) =>
            (Id, _buildings, _slot, Motion, Stay, _chance, InTurns) = (id, buildings, slot, motion, stay, chance, inTurns);

        internal string Id { get; }

        internal PoseMotion Motion { get; }

        /// <summary>In hours, 0 when it isn't used.</summary>
        internal float Stay { get; }

        /// <summary>Every second beaver of a building starts half a round later.</summary>
        internal bool InTurns { get; }

        internal const float LongestStay = .5f;

        internal static ActionRule From(BeaverActionSpec spec, Func<string, PoseMotion> poses, out string problem)
        {
            var buildings = spec.Buildings.IsDefault ? ImmutableArray<string>.Empty : spec.Buildings;
            var motion = spec.Action == null ? null : poses(spec.Action);
            problem = string.IsNullOrWhiteSpace(spec.Id) ? "it has no Id"
                : buildings.Length == 0 || buildings.Any(string.IsNullOrWhiteSpace) ? "Buildings is empty"
                : motion == null ? $"Action \"{spec.Action}\" is not one of {string.Join(", ", ActionPose.All.Select(one => one.Name))} or the Id of a pose file"
                : motion.Walking ? $"Action \"{spec.Action}\" is a pose for walking"
                : spec.Chance is { } chance && !(chance > 0f && chance <= 1f) ? "Chance must be above 0 and at most 1"
                : spec.Stay is { } stay && !(stay >= 0f && stay <= LongestStay) ? "Stay must be from 0 to 0.5 hours"
                : null;
            return problem == null ? new ActionRule(spec.Id, buildings.ToArray(), spec.Slot ?? "", motion, spec.Stay ?? 0f, spec.Chance ?? 1f, spec.InTurns) : null;
        }

        internal bool IsFor(string building) => Names(_buildings, building);

        /// <summary>A name without a faction stands for the building of each faction.</summary>
        internal static bool Names(string[] names, string building) => names.Any(name => building == name || building.StartsWith(name + ".", StringComparison.Ordinal));

        /// <summary>`luck` is from 0 to 1, new for each visit.</summary>
        internal bool Takes(bool kit, bool bot, float luck) => luck < _chance && Motion.IsFor(kit, bot) && !Looks.IsHidden(Id);

        /// <summary>By the same test as the game's, which looks how the name of a place begins.</summary>
        internal bool IsForSlot(string slot) => slot.StartsWith("#Slot#" + _slot, StringComparison.Ordinal);
    }

    /// <summary>
    /// The beavers that do something at a building. The game puts each one at its place and plays the stock animation; on top of that ours is switched on.
    /// So whenever ours can't play, the beaver does what the building's own file says.
    /// </summary>
    public sealed class Actions : IUpdatableSingleton, IUnloadableSingleton
    {
        private readonly ISpecService _specs;
        private readonly Town _town;
        private readonly Poser _poser;
        private readonly System.Random _luck = new System.Random();
        private readonly Dictionary<KitBeaver, Act> _acts = new Dictionary<KitBeaver, Act>();
        private List<ActionRule> _rules;
        private readonly List<Act> _waiting = new List<Act>();

        public Actions(ISpecService specs, Town town, Poser poser)
        {
            _specs = specs;
            _town = town;
            _poser = poser;
            _poser.IsAtPlace = Has;
            Current = this;
            KitSettings.Changed += OnSettings;
        }

        internal static Actions Current { get; private set; }

        /// <summary>Read when the first building asks, because buildings of a save may come before our Load would.</summary>
        internal IReadOnlyList<ActionRule> Rules => _rules ??= Read();

        internal string Report => $"{Rules.Count} kinds of places in buildings, {_acts.Count} beavers there, {_acts.Values.Count(act => act.On)} with an animation of ours";

        public void Unload()
        {
            KitSettings.Changed -= OnSettings;
            _acts.Clear();
            _waiting.Clear();
            if (Current == this) Current = null;
        }

        /// <summary>Only does something while a beaver waits for its clip.</summary>
        public void UpdateSingleton()
        {
            if (_waiting.Count == 0) return;
            var since = Costs.Begin();
            for (var i = _waiting.Count - 1; i >= 0; i--)
            {
                if (Waits(_waiting[i])) continue;
                _waiting[i].InLine = false;
                _waiting.RemoveAt(i);
            }

            Costs.End(Costs.Places, since);
        }

        /// <summary>The last file that wants this visit counts, as it does for looks.</summary>
        internal ActionRule Choose(IEnumerable<ActionRule> rules, KitBeaver beaver) => rules.LastOrDefault(rule => rule.Takes(beaver.IsKit, beaver.IsBot, (float)_luck.NextDouble()));

        internal bool Has(KitBeaver beaver) => _acts.ContainsKey(beaver);

        internal void Start(KitBeaver beaver, ActionRule rule, int place)
        {
            Stop(beaver);
            // A place in a building comes before any moment.
            _poser.Stop(beaver);
            Try(_acts[beaver] = new Act(beaver, rule, rule.InTurns && place % 2 == 1));
        }

        /// <summary>How long this beaver should stay where it is now, in hours. 0 when it does nothing of ours there.</summary>
        internal float StayOf(KitBeaver beaver) => KitSettings.Moves && _acts.TryGetValue(beaver, out var act) && !act.Rule.Motion.Failed(act.Beaver) ? act.Rule.Stay : 0f;

        internal void Stop(KitBeaver beaver)
        {
            if (_acts.Remove(beaver, out var act)) act.End();
        }

        /// <summary>At the start, and when something was hidden, shown or switched on.</summary>
        private void Try(Act act)
        {
            act.Hidden = Looks.IsHidden(act.Rule.Id);
            if (!Waits(act) || act.InLine) return;
            act.InLine = true;
            _waiting.Add(act);
        }

        /// <summary>Begins if it can. True when it has to be asked again in the next frame.</summary>
        private static bool Waits(Act act)
        {
            try
            {
                if (act.Over || !KitSettings.Moves || !act.Beaver || !act.Beaver.Alive) return false;
                if (act.Hidden) act.Set(false);
                if (act.Hidden || act.On || act.Rule.Motion.Broken) return false;
                if (!act.IsReady()) return !act.Rule.Motion.Failed(act.Beaver);
                if (!act.IsTurn()) return true;
                act.Set(true);
            }
            catch (Exception error)
            {
                act.Rule.Motion.Break(error);
            }

            return false;
        }

        /// <summary>A mod has hidden something or shows it again.</summary>
        internal void Refresh()
        {
            foreach (var act in _acts.Values) Try(act);
        }

        private void OnSettings()
        {
            foreach (var act in _acts.Values)
            {
                if (KitSettings.Moves) Try(act);
                else act.Set(false);
            }
        }

        private List<ActionRule> Read()
        {
            var rules = new List<ActionRule>();
            try
            {
                foreach (var spec in _specs.GetSpecs<BeaverActionSpec>())
                {
                    var rule = ActionRule.From(spec, _poser.Find, out var problem);
                    if (rule != null) rules.Add(rule);
                    else Log.Problem($"action {spec.Id} of {_town.SourceOf(spec.Blueprint)} is left out: {problem}");
                }
            }
            catch (Exception error)
            {
                Log.Problem("an action file can't be read, so it and the ones after it are left out: " + error);
            }

            if (rules.Count > 0) Log.Write($"{rules.Count} actions at buildings: {string.Join(", ", rules.Select(rule => rule.Id))}");
            return rules;
        }

        private sealed class Act
        {
            internal readonly KitBeaver Beaver;
            internal readonly ActionRule Rule;
            private readonly bool _second;

            internal Act(KitBeaver beaver, ActionRule rule, bool second) => (Beaver, Rule, _second) = (beaver, rule, second);

            /// <summary>By the setting of a mod.</summary>
            internal bool Hidden;

            /// <summary>It is in the list of those who wait.</summary>
            internal bool InLine;

            /// <summary>The beaver has gone from this place.</summary>
            internal bool Over { get; private set; }

            private bool _ready;

            /// <summary>Asked until it is a yes, which holds for as long as the beaver is here.</summary>
            internal bool IsReady() => _ready || (_ready = Rule.Motion.Ready(Beaver));

            internal void End()
            {
                Over = true;
                Set(false);
            }

            /// <summary>All that take turns look at the same clock, so nobody has to know the others. A tenth of a round is room enough for slow frames.</summary>
            internal bool IsTurn()
            {
                if (!Rule.InTurns) return true;
                var at = UnityEngine.Time.time / Rule.Motion.Seconds % 1f;
                return (_second ? (at + .5f) % 1f : at) < .1f;
            }

            internal bool On { get; private set; }

            internal void Set(bool on)
            {
                if (On == on) return;
                On = on;
                if (Beaver) Rule.Motion.Set(Beaver, on);
            }
        }
    }

    /// <summary>On every building with places for beavers. It listens only where a file asks for an action.</summary>
    public sealed class ActionSpots : BaseComponent, IAwakableComponent
    {
        private static readonly System.Reflection.FieldInfo Slots = AccessTools.Field(typeof(SlotManager), "_slots");

        private readonly Actions _actions;
        private SlotManager _places;
        private List<ActionRule> _rules;

        public ActionSpots(Actions actions) => _actions = actions;

        public void Awake()
        {
            var name = GetComponent<TemplateSpec>()?.TemplateName;
            if (name == null || _actions.Rules.Count == 0) return;
            _rules = _actions.Rules.Where(rule => rule.IsFor(name)).ToList();
            if (_rules.Count == 0) return;
            if (Slots == null)
            {
                Log.Once("the places in a building are kept in another way now, so beavers do the game's animations there");
                return;
            }

            if (_rules.Any(rule => rule.Stay > 0f)) Patches.Use(typeof(Meals));
            _places = GetComponent<SlotManager>();
            _places.EntererAssignedToSlot += (_, enterer) => Safely(OnCame, enterer);
            _places.EntererUnassignedFromSlot += (_, enterer) => Safely(OnLeft, enterer);
        }

        internal float StayOf(KitBeaver beaver) => _places == null ? 0f : _actions.StayOf(beaver);

        /// <summary>The game is in the middle of putting a beaver somewhere, so an error of ours must not reach it.</summary>
        private static void Safely(Action<Enterer> what, Enterer enterer)
        {
            try
            {
                what(enterer);
            }
            catch (Exception error)
            {
                Log.Once("a beaver does the game's own animation at its place, after an error: " + error);
            }
        }

        private void OnCame(Enterer enterer)
        {
            var beaver = KitBeaver.Of(enterer);
            if (!beaver) return;
            var place = -1;
            foreach (ISlot slot in (IEnumerable)Slots.GetValue(_places))
            {
                place++;
                if (slot.AssignedEnterer != enterer) continue;
                var rule = _actions.Choose(_rules.Where(one => one.IsForSlot(slot.Name)), beaver);
                if (rule != null) _actions.Start(beaver, rule, place);
                return;
            }
        }

        private void OnLeft(Enterer enterer)
        {
            var beaver = KitBeaver.Of(enterer);
            if (beaver) _actions.Stop(beaver);
        }
    }

    /// <summary>
    /// At a store that beavers eat from, a portion is gone in the moment they arrive, and the game asks at once if they want another. With `Stay` they wait
    /// at their place first. What and how much a portion gives is the game's own.
    /// </summary>
    internal static class Meals
    {
        [HarmonyPatch(typeof(InventoryNeedBehavior), nameof(InventoryNeedBehavior.Decide))]
        private static class AfterPortion
        {
            private static void Postfix(InventoryNeedBehavior __instance, BehaviorAgent agent, ref Decision __result)
            {
                try
                {
                    // Only right after a portion does the game want to be asked again without anything to do until then.
                    if (!__result.ShouldReturnToBehavior || __result.Executor != null || __result.ShouldReleaseNow) return;
                    var spots = __instance.GetComponent<ActionSpots>();
                    var beaver = spots ? KitBeaver.Of(agent) : null;
                    var hours = beaver ? spots.StayOf(beaver) : 0f;
                    var wait = hours > 0f ? agent.GetComponent<WaitExecutor>() : null;
                    if (!wait) return;
                    wait.LaunchForSpecifiedTime(hours);
                    __result = Decision.ReturnWhenFinished(wait);
                }
                catch (Exception error)
                {
                    Log.Once("a beaver doesn't wait after a portion, after an error: " + error);
                }
            }
        }
    }
}
