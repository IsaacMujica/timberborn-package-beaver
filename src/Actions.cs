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

        private ActionRule(string id, string[] buildings, string slot, ActionPose pose, float stay) => (Id, _buildings, _slot, Pose, Stay) = (id, buildings, slot, pose, stay);

        internal string Id { get; }

        internal ActionPose Pose { get; }

        /// <summary>In hours, 0 when it isn't used.</summary>
        internal float Stay { get; }

        internal const float LongestStay = .5f;

        internal static ActionRule From(BeaverActionSpec spec, out string problem)
        {
            var buildings = spec.Buildings.IsDefault ? ImmutableArray<string>.Empty : spec.Buildings;
            var pose = ActionPose.All.FirstOrDefault(one => one.Name == spec.Action);
            problem = string.IsNullOrWhiteSpace(spec.Id) ? "it has no Id"
                : buildings.Length == 0 || buildings.Any(string.IsNullOrWhiteSpace) ? "Buildings is empty"
                : pose == null ? $"Action \"{spec.Action}\" is not one of {string.Join(", ", ActionPose.All.Select(one => one.Name))}"
                : spec.Stay is { } stay && !(stay >= 0f && stay <= LongestStay) ? "Stay must be from 0 to 0.5 hours"
                : null;
            return problem == null ? new ActionRule(spec.Id, buildings.ToArray(), spec.Slot ?? "", pose, spec.Stay ?? 0f) : null;
        }

        internal bool IsFor(string building) => _buildings.Any(name => building == name || building.StartsWith(name + ".", StringComparison.Ordinal));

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
        private readonly Dictionary<string, ActionClip> _clips = new Dictionary<string, ActionClip>();
        private readonly Dictionary<KitBeaver, Act> _acts = new Dictionary<KitBeaver, Act>();
        private List<ActionRule> _rules;
        private bool _waiting;

        public Actions(ISpecService specs, Town town)
        {
            _specs = specs;
            _town = town;
            KitSettings.Changed += OnSettings;
        }

        /// <summary>Read when the first building asks, because buildings of a save may come before our Load would.</summary>
        internal IReadOnlyList<ActionRule> Rules => _rules ??= Read();

        internal string Report => $"{Rules.Count} kinds of places in buildings, {_acts.Count} beavers there, {_acts.Values.Count(act => act.On)} with an animation of ours";

        public void Unload()
        {
            KitSettings.Changed -= OnSettings;
            _acts.Clear();
            foreach (var clip in _clips.Values) clip.Dispose();
        }

        /// <summary>Only does something while a beaver waits for its clip.</summary>
        public void UpdateSingleton()
        {
            if (!_waiting) return;
            _waiting = false;
            foreach (var act in _acts.Values) if (!act.On && !act.Clip.Failed) Try(act);
        }

        internal void Start(KitBeaver beaver, ActionRule rule)
        {
            if (beaver.IsBot) return;
            Stop(beaver);
            var pose = rule.Pose;
            var body = beaver.IsKit ? "BeaverChild" : "BeaverAdult";
            if (!_clips.TryGetValue(body + pose.Name, out var clip)) _clips[body + pose.Name] = clip = new ActionClip(body, pose);
            Try(_acts[beaver] = new Act(beaver, clip, rule.Stay));
        }

        /// <summary>How long this beaver should stay where it is now, in hours. 0 when it does nothing of ours there.</summary>
        internal float StayOf(KitBeaver beaver) => KitSettings.Moves && _acts.TryGetValue(beaver, out var act) && !act.Clip.Failed ? act.Stay : 0f;

        internal void Stop(KitBeaver beaver)
        {
            if (_acts.Remove(beaver, out var act)) act.Set(false);
        }

        private void Try(Act act)
        {
            if (!KitSettings.Moves || !act.Beaver || !act.Beaver.Alive) return;
            if (act.Clip.GiveTo(act.Beaver)) act.Set(true);
            else _waiting = true;
        }

        private void OnSettings()
        {
            if (!KitSettings.Moves) foreach (var act in _acts.Values) act.Set(false);
            _waiting = KitSettings.Moves && _acts.Count > 0;
        }

        private List<ActionRule> Read()
        {
            var rules = new List<ActionRule>();
            try
            {
                foreach (var spec in _specs.GetSpecs<BeaverActionSpec>())
                {
                    var rule = ActionRule.From(spec, out var problem);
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
            internal readonly ActionClip Clip;

            internal readonly float Stay;

            internal Act(KitBeaver beaver, ActionClip clip, float stay) => (Beaver, Clip, Stay) = (beaver, clip, stay);

            internal bool On { get; private set; }

            internal void Set(bool on)
            {
                if (On == on) return;
                On = on;
                if (Beaver) Beaver.GetComponent<CharacterAnimator>().SetBool(Clip.Switch, on);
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
            _places.EntererAssignedToSlot += OnCame;
            _places.EntererUnassignedFromSlot += OnLeft;
        }

        internal float StayOf(KitBeaver beaver) => _places == null ? 0f : _actions.StayOf(beaver);

        private void OnCame(object sender, Enterer enterer)
        {
            var beaver = KitBeaver.Of(enterer);
            if (!beaver) return;
            foreach (ISlot slot in (IEnumerable)Slots.GetValue(_places))
            {
                if (slot.AssignedEnterer != enterer) continue;
                // The last file counts, as it does for looks.
                var rule = _rules.LastOrDefault(one => one.IsForSlot(slot.Name));
                if (rule != null) _actions.Start(beaver, rule);
                return;
            }
        }

        private void OnLeft(object sender, Enterer enterer)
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
        }
    }

    internal sealed class ActionClip : MadeClip
    {
        private static readonly string[] OnHead = { "#Head", "#Teeth" }, OnBody = { "#Head", "#Teeth", "#Backpack", "#CarriedInHands" };
        private readonly ActionPose _pose;
        private ActionPose.Bend[] _bends;

        internal ActionClip(string body, ActionPose pose) : base($"{body}_{pose.Name}_BeaverKit", $"{body}_{pose.Stock}", body + "_A-pose", "BeaverKit" + pose.Name, ("BeaverKit" + pose.Name, true)) => _pose = pose;

        protected override string WithoutIt => "beavers do the building's usual animation";

        protected override (Plain.Vector3[], Plain.Quaternion[]) Make(Plain.Vector3[] rest, Plain.Quaternion[] flat, Plain.Vector3[] moved, Plain.Quaternion[] turned)
        {
            var made = _pose.Make(rest, flat, moved, turned);
            _bends = made?.Bends;
            return (made?.Moved, made?.Turned);
        }

        protected override (int First, int Second, float Part) Between(int frame, int stockFrames) => _pose.Between(frame, stockFrames);

        protected override (Plain.Vector3, Plain.Quaternion) Hang(string part, int frame, Plain.Vector3 place, Plain.Quaternion turn) =>
            _bends[frame].Hung(place, turn, OnHead.Contains(part), OnBody.Contains(part));
    }
}
