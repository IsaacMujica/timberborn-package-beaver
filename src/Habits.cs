using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Timberborn.BaseComponentSystem;
using Timberborn.BehaviorSystem;
using Timberborn.CharacterModelSystem;
using Timberborn.EnterableSystem;
using Timberborn.NeedBehaviorSystem;
using Timberborn.WalkingSystem;
using Timberborn.Wandering;
using Timberborn.WorkSystem;
using UnityEngine;

namespace BeaverKit
{
    /// <summary>
    /// Things that beavers and bots do by themselves, at a named place in their day. Dying, thirst and other urgent needs always come first.
    /// Several mods can use the same place: the higher priority is asked first, and the first one that wants the turn gets it.
    /// </summary>
    public static class Habits
    {
        /// <summary>Asked before work. Work waits, so keep it short and rare.</summary>
        public const string BeforeWork = "BeforeWork";
        /// <summary>Asked when there is no work to do. Beavers have not looked for food, fun or sleep yet.</summary>
        public const string AfterWork = "AfterWork";
        /// <summary>Asked when they would only wander around.</summary>
        public const string FreeTime = "FreeTime";

        internal static readonly string[] Places = { BeforeWork, AfterWork, FreeTime };

        /// <summary>
        /// Adds a habit; call it in Load(). `who` is asked often, so let it only look at something that you know already. `act` starts something and
        /// returns the game's Decision: use Play, WalkTo, GoInside or Wait, or Decision.ReleaseNow() to pass. With `everyHours` a beaver does it at most
        /// that often, and they don't all start together. A beaver that is away is asked only with `alsoAway`.
        /// </summary>
        public static void Add(string id, string place, Func<BaseComponent, bool> who, Func<BehaviorAgent, Decision> act, int priority = 0, float everyHours = 0f, bool alsoAway = false)
        {
            if (!Places.Contains(place)) throw new ArgumentException($"Package Beaver: \"{place}\" is no place for a habit. There are {string.Join(", ", Places)}.");
            Town.Needed.Habits.Add(new Habit(id, place, who, act, priority, everyHours, alsoAway));
        }

        public static void Remove(string id) => Town.Current?.Habits.Remove(id);

        /// <summary>False when it was never added, or is off after an error, or the player switched habits off.</summary>
        public static bool IsWorking(string id) => KitSettings.Habits && Town.Current?.Habits.Find(id) is { Broken: false };

        /// <summary>Plays an animation for some hours. Passes when the model doesn't have it. With `comeBack` your habit is asked again when it is over. A name that isn't the game's own is not saved.</summary>
        public static Decision Play(BehaviorAgent agent, string animation, float hours, bool comeBack = false)
        {
            if (!KitSettings.Moves || !Moves.Has(agent, animation) || !AddedMoves.CanPlay(animation)) return Decision.ReleaseNow();
            var play = agent.GetComponent<AnimateExecutor>();
            if (!play) return Decision.ReleaseNow();
            play.Launch(animation, hours);
            return After(play, comeBack);
        }

        /// <summary>Passes when there is no way.</summary>
        public static Decision WalkTo(BehaviorAgent agent, Vector3 position, bool comeBack = false)
        {
            var walk = agent.GetComponent<WalkToPositionExecutor>();
            return walk ? After(walk, walk.Launch(position), comeBack) : Decision.ReleaseNow();
        }

        /// <summary>Walks into a building. Passes when there is no way or no room.</summary>
        public static Decision GoInside(BehaviorAgent agent, Enterable building, bool comeBack = false)
        {
            var walk = agent.GetComponent<WalkInsideExecutor>();
            return walk && building ? After(walk, walk.Launch(building), comeBack) : Decision.ReleaseNow();
        }

        /// <summary>Stays where it is.</summary>
        public static Decision Wait(BehaviorAgent agent, float hours, bool comeBack = false)
        {
            var wait = agent.GetComponent<WaitExecutor>();
            if (!wait) return Decision.ReleaseNow();
            wait.LaunchForSpecifiedTime(hours);
            return After(wait, comeBack);
        }

        private static Decision After(IExecutor executor, bool comeBack) => comeBack ? Decision.ReturnWhenFinished(executor) : Decision.ReleaseWhenFinished(executor);

        private static Decision After(IExecutor executor, ExecutorStatus status, bool comeBack) => status switch
        {
            ExecutorStatus.Running => After(executor, comeBack),
            // It is there already.
            ExecutorStatus.Success => comeBack ? Decision.ReturnNextTick() : Decision.ReleaseNextTick(),
            _ => Decision.ReleaseNow()
        };
    }

    internal sealed class Habit : Entry
    {
        internal readonly string Place;
        internal readonly float EveryHours;
        private readonly Func<BaseComponent, bool> _who;
        private readonly Func<BehaviorAgent, Decision> _act;
        private readonly bool _alsoAway;

        internal Habit(string id, string place, Func<BaseComponent, bool> who, Func<BehaviorAgent, Decision> act, int priority, float everyHours, bool alsoAway) : base(id, priority)
        {
            Place = place;
            EveryHours = everyHours;
            _who = who;
            _act = act;
            _alsoAway = alsoAway;
        }

        internal bool IsFor(KitBeaver beaver) => !Broken && (_alsoAway || beaver.AwayOwner == null) && Run(() => _who == null || _who(beaver), false);

        internal Decision Act(BehaviorAgent agent) => Run(() => _act(agent), Decision.ReleaseNow());
    }

    /// <summary>The habits of this town, in the order in which they are asked.</summary>
    internal sealed class HabitList
    {
        private static readonly AccessTools.FieldRef<BehaviorManager, List<RootBehavior>> Turns = AccessTools.FieldRefAccess<BehaviorManager, List<RootBehavior>>("_rootBehaviors");

        private readonly Dictionary<string, List<Habit>> _habits = Habits.Places.ToDictionary(place => place, _ => new List<Habit>());
        private bool _changed;

        internal IReadOnlyList<Habit> At(string place) => _habits[place];

        internal IEnumerable<Habit> All => _habits.Values.SelectMany(habits => habits);

        internal Habit Find(string id) => All.FirstOrDefault(habit => habit.Id == id);

        internal void Add(Habit habit)
        {
            Remove(habit.Id);
            // A new list, because this may be called from a habit that is running.
            _habits[habit.Place] = _habits[habit.Place].Append(habit).OrderByDescending(one => one.Priority).ThenBy(one => one.Id, StringComparer.Ordinal).ToList();
            _changed = true;
        }

        internal void Remove(string id)
        {
            foreach (var place in Habits.Places) if (_habits[place].Any(one => one.Id == id)) _habits[place] = _habits[place].Where(one => one.Id != id).ToList();
        }

        /// <summary>A habit was added while the town runs. Between two ticks no beaver is in the middle of its list.</summary>
        internal void Settle(IEnumerable<KitBeaver> beavers)
        {
            if (!_changed) return;
            _changed = false;
            foreach (var beaver in beavers) Install(beaver);
        }

        /// <summary>Puts a turn for each used place into the beaver's list. A place that no mod uses costs nothing.</summary>
        internal void Install(KitBeaver beaver)
        {
            var manager = beaver.GetComponent<BehaviorManager>();
            if (!manager || !beaver.Alive) return;
            var turns = Turns(manager);
            foreach (var place in Habits.Places)
            {
                if (_habits[place].Count == 0) continue;
                HabitTurn turn = place switch
                {
                    Habits.BeforeWork => beaver.GetComponent<BeaverKitBeforeWork>(),
                    Habits.AfterWork => beaver.GetComponent<BeaverKitAfterWork>(),
                    _ => beaver.GetComponent<BeaverKitFreeTime>()
                };
                if (!turn || turns.Contains(turn)) continue;
                turns.Insert(HabitOrder.PlaceFor(place, turns.Select(one => one.GetType()).ToList()), turn);
            }
        }
    }

    internal static class HabitOrder
    {
        /// <summary>Kits have no work, so before and after it is the same spot for them. Bots look after their needs before they work.</summary>
        internal static int PlaceFor(string place, List<Type> turns)
        {
            var work = turns.IndexOf(typeof(WorkerRootBehavior));
            var needs = turns.IndexOf(typeof(NeederRootBehavior));
            var after = turns.IndexOf(typeof(BeaverKitAfterWork));
            var wander = turns.IndexOf(typeof(WanderRootBehavior));
            var end = wander >= 0 ? wander : turns.Count;
            return place switch
            {
                Habits.BeforeWork => work >= 0 ? work : after >= 0 ? after : needs >= 0 ? needs : end,
                Habits.AfterWork => work >= 0 ? work + 1 : needs >= 0 ? needs : end,
                _ => end
            };
        }
    }

    /// <summary>One place in a beaver's list. The save knows it by its class name, so the names stay.</summary>
    public abstract class HabitTurn : RootBehavior, IAwakableComponent
    {
        private readonly Town _town;
        private readonly Dictionary<Habit, double> _next = new Dictionary<Habit, double>();
        private KitBeaver _beaver;
        private Habit _comesBack;

        protected HabitTurn(Town town) => _town = town;

        protected abstract string Place { get; }

        public void Awake() => _beaver = GetComponent<KitBeaver>();

        public override Decision Decide(BehaviorAgent agent)
        {
            if (!KitSettings.Habits) return Decision.ReleaseNow();
            var before = _comesBack;
            _comesBack = null;
            if (before != null && Try(before, agent, out var next)) return next;
            foreach (var habit in _town.Habits.At(Place))
            {
                if (habit == before || !habit.IsFor(_beaver) || !IsTime(habit)) continue;
                if (!Try(habit, agent, out next)) continue;
                if (habit.EveryHours > 0f) _next[habit] = _town.Now + habit.EveryHours / 24.0;
                return next;
            }

            return Decision.ReleaseNow();
        }

        private bool Try(Habit habit, BehaviorAgent agent, out Decision decision)
        {
            decision = habit.Act(agent);
            if (decision.ShouldReleaseNow) return false;
            if (decision.ShouldReturnToBehavior) _comesBack = habit;
            return true;
        }

        /// <summary>The first time comes after a part of the wait that is different for each beaver, or a loaded town would stop all at once.</summary>
        private bool IsTime(Habit habit)
        {
            if (habit.EveryHours <= 0f) return true;
            if (_next.TryGetValue(habit, out var next)) return _town.Now >= next;
            _next[habit] = _town.Now + habit.EveryHours / 24.0 * LookRules.Roll(_beaver.Id, habit.Id);
            return false;
        }
    }

    public sealed class BeaverKitBeforeWork : HabitTurn
    {
        public BeaverKitBeforeWork(Town town) : base(town)
        {
        }

        protected override string Place => Habits.BeforeWork;
    }

    public sealed class BeaverKitAfterWork : HabitTurn
    {
        public BeaverKitAfterWork(Town town) : base(town)
        {
        }

        protected override string Place => Habits.AfterWork;
    }

    public sealed class BeaverKitFreeTime : HabitTurn
    {
        public BeaverKitFreeTime(Town town) : base(town)
        {
        }

        protected override string Place => Habits.FreeTime;
    }
}
