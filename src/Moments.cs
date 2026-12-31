using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Timberborn.BaseComponentSystem;
using Timberborn.BehaviorSystem;
using Timberborn.BlockSystem;
using Timberborn.BlueprintSystem;
using Timberborn.CameraSystem;
using Timberborn.CharacterModelSystem;
using Timberborn.EnterableSystem;
using Timberborn.FireworkSystem;
using Timberborn.GameFactionSystem;
using Timberborn.HazardousWeatherSystem;
using Timberborn.NeedBehaviorSystem;
using Timberborn.NeedSystem;
using Timberborn.SingletonSystem;
using Timberborn.SleepSystem;
using Timberborn.TemplateSystem;
using Timberborn.WalkingSystem;
using Timberborn.Wandering;
using Timberborn.Wonders;
using Timberborn.WorkSystem;
using UnityEngine;

namespace BeaverKit
{
    /// <summary>
    /// Starts poses at the moments that files name, only for beavers that the player can see. A pose over walking costs a beaver nothing. For any other one it
    /// must have nothing to do: it stands about, or has just woken up or got a job, and then waits for a few seconds more.
    /// </summary>
    public sealed class Moments : ILoadableSingleton, IUpdatableSingleton, IUnloadableSingleton
    {
        internal const string Owner = "BeaverKit.Moments";

        /// <summary>How many beavers are looked at in each frame. A town of a thousand takes less than a second.</summary>
        private const int InOneFrame = 20;

        /// <summary>For how many seconds an event still counts for a beaver that is busy.</summary>
        private const float StillFresh = 8f;

        private const float Meeting = 1.6f;

        /// <summary>For how many frames the places of walkers are good enough to leave out those who are far away.</summary>
        private const int PlacesLast = 4;

        private readonly ISpecService _specs;
        private readonly Town _town;
        private readonly Poser _poser;
        private readonly FactionService _factions;
        private readonly EventBus _events;
        private readonly Sight _sight;
        private readonly System.Random _luck = new System.Random();
        private readonly List<Soon> _soon = new List<Soon>();
        private readonly Dictionary<KitBeaver, Seen> _seen = new Dictionary<KitBeaver, Seen>();
        private Walkers _walkers = new Walkers(), _walkersBefore = new Walkers();
        private List<MomentRule> _rules = new List<MomentRule>();
        // Only those that nobody hides.
        private List<MomentRule> _states = new List<MomentRule>(), _meetings = new List<MomentRule>();
        private KitBeaver[] _round = Array.Empty<KitBeaver>();
        private int _next;
        private bool _looks, _wakes, _meet;

        public Moments(ISpecService specs, Town town, Poser poser, FactionService factions, EventBus events, CameraService camera)
        {
            _specs = specs;
            _town = town;
            _poser = poser;
            _factions = factions;
            _events = events;
            _sight = new Sight(camera);
            Current = this;
        }

        internal static Moments Current { get; private set; }

        internal string Report => $"{_rules.Count} moments, {_soon.Count} about to begin";

        public void Load()
        {
            Read();
            if (_rules.Count == 0) return;
            _events.Register(this);
            Life.Died += OnDied;
            KitSettings.Changed += OnSettings;
            if (Any(MomentRule.Firework)) Patches.Use(typeof(Fireworks));
            Sort();
            if (_rules.Any(rule => rule.MayWaitBeforeWork)) Habits.Add(Owner, Habits.BeforeWork, Waits, Wait, int.MaxValue);
        }

        /// <summary>What there is to look for. Hidden moments cost nothing.</summary>
        private void Sort()
        {
            _states = _rules.Where(rule => rule.IsState && !rule.Hidden).ToList();
            _meetings = _rules.Where(rule => rule.When == MomentRule.MeetsSomebody && !rule.Hidden).ToList();
            _wakes = _rules.Any(rule => rule.When == MomentRule.WakesUp && !rule.Hidden);
            _looks = _states.Count > 0 || _meetings.Count > 0 || _wakes;
        }

        public void Unload()
        {
            Life.Died -= OnDied;
            KitSettings.Changed -= OnSettings;
            if (Current == this) Current = null;
        }

        /// <summary>A beaver has come to the town. It listens only to what a file asks for.</summary>
        internal void Meet(KitBeaver beaver)
        {
            if (Any(MomentRule.GetsJob) && beaver.GetComponent<Worker>() is { } worker && worker) worker.GotEmployed += (_, _) => Happened(MomentRule.GetsJob, beaver);
            if (Any(MomentRule.LeavesWater) && beaver.GetComponent<SwimmingAnimator>() is { } swimmer && swimmer)
            {
                swimmer.SwimmingStateChanged += (_, _) =>
                {
                    if (!swimmer.IsSwimming) Happened(MomentRule.LeavesWater, beaver);
                };
            }

            if (Any(MomentRule.NeedIsFine) && beaver.GetComponent<NeedManager>() is { } needs && needs)
            {
                needs.NeedChangedIsFavorable += (_, change) =>
                {
                    if (needs.NeedIsFavorable(change.NeedSpec.Id)) Happened(MomentRule.NeedIsFine, beaver, change.NeedSpec.Id);
                };
            }
        }

        public void UpdateSingleton()
        {
            if (!KitSettings.Moves || !_town.Started) return;
            // What a mod asked for with PlayNear is no moment of a file, so that switch doesn't count for it.
            var since = Costs.Begin();
            if (_soon.Count > 0) Begin();
            if (_looks && KitSettings.Moments) LookAround();
            Costs.End(Costs.Moments, since);
        }

        /// <summary>A mod has hidden something or shows it again: what plays because of something hidden ends.</summary>
        internal void Refresh()
        {
            foreach (var rule in _rules) rule.SeeIfHidden();
            Sort();
            _soon.RemoveAll(soon => soon.Rule?.Hidden == true);
            foreach (var beaver in _seen.Keys) if (_poser.PlayedBy(beaver) is { } owner && _rules.Any(rule => rule.Id == owner && rule.Hidden)) _poser.Stop(beaver);
            // Nobody looks for what is hidden, so what was true before says nothing when it is shown again.
            foreach (var seen in _seen.Values)
            {
                seen.Past.RemoveWhere(rule => rule.Hidden);
                if (!_wakes) seen.Sleeps = false;
            }

            Actions.Current?.Refresh();
        }

        /// <summary>The player has switched moments off: what plays because of one ends now, or a limp would go on for good. What a mod starts by itself goes on.</summary>
        private void OnSettings()
        {
            if (KitSettings.Moments) return;
            _soon.RemoveAll(soon => soon.Rule != null);
            foreach (var beaver in _town.Beavers) if (_poser.PlayedBy(beaver) is { } owner && _rules.Any(rule => rule.Id == owner)) _poser.Stop(beaver);
            // Nobody looks while it is off. Switched on again, a beaver must not do now what it did long ago.
            foreach (var seen in _seen.Values)
            {
                seen.Sleeps = false;
                seen.Past.Clear();
            }
        }

        /// <summary>For Poses.PlayNear.</summary>
        internal int Call(Vector3 place, float tiles, string owner, Motion motion)
        {
            if (!_town.Started || !KitSettings.Moves || Poser.IsTooFast(motion)) return 0;
            var count = 0;
            foreach (var beaver in _town.Beavers)
            {
                if (!IsHere(beaver) || !motion.IsFor(beaver.IsKit, beaver.IsBot) || !IsNear(beaver, place, tiles)) continue;
                Expect(new Soon(beaver, null, owner, motion));
                count++;
            }

            return count;
        }

        private bool Any(string when) => _rules.Any(rule => rule.When == when);

        // Something happened

        [OnEvent]
        public void OnBuildingFinished(EnteredFinishedStateEvent finished)
        {
            try
            {
                Finished(finished.BlockObject);
            }
            catch (Exception error)
            {
                Log.Once("moments don't count a finished building, after an error: " + error);
            }
        }

        private void Finished(BlockObject building)
        {
            var name = building.GetComponent<TemplateSpec>()?.TemplateName;
            if (name == null) return;
            // Hidden ones too: they may be shown later.
            foreach (var rule in _rules) if (rule.When == MomentRule.NearBuilding && rule.IsForBuilding(name)) rule.Places.Add(new Place(building));
            // The game says this again for every building while a town loads. A path is finished too, so without names only what beavers can enter counts.
            if (_town.Started) InTown(MomentRule.BuildingFinished, Place.CenterOf(building), rule => rule.NamesBuildings ? rule.IsForBuilding(name) : building.GetComponent<Enterable>());
        }

        [OnEvent]
        public void OnBuildingGone(ExitedFinishedStateEvent gone)
        {
            foreach (var rule in _rules) if (rule.Places.Count > 0) rule.Places.RemoveAll(place => place.Building == gone.BlockObject);
        }

        [OnEvent]
        public void OnWonder(WonderActivatedEvent started) => InTown(MomentRule.WonderStarts, null);

        [OnEvent]
        public void OnWeather(HazardousWeatherStartedEvent started) => InTown(started.HazardousWeather is BadtideWeather ? MomentRule.BadtideStarts : MomentRule.DroughtStarts, null);

        [OnEvent]
        public void OnShift(WorkingHoursTransitionedEvent changed) => InTown(_town.IsWorkTime() ? MomentRule.WorkBegins : MomentRule.WorkEnds, null);

        private void OnDied(Death death)
        {
            if (!death.AlreadyDead && death.HasBody) InTown(MomentRule.SomebodyDied, death.Beaver.Transform.position);
        }

        private void InTown(string when, Vector3? place, Func<MomentRule, bool> fits = null)
        {
            if (!KitSettings.Moments || !_town.Started) return;
            foreach (var rule in _rules)
            {
                try
                {
                    if (rule.Broken || rule.When != when || fits?.Invoke(rule) == false) continue;
                    foreach (var beaver in _town.Beavers)
                    {
                        if (IsHere(beaver) && (place == null || IsNear(beaver, place.Value, rule.Within)) && MayStart(rule, beaver)) Expect(new Soon(beaver, rule));
                    }
                }
                catch (Exception error)
                {
                    rule.Break(error);
                }
            }
        }

        private void Happened(string when, KitBeaver beaver, string need = null)
        {
            foreach (var rule in _rules)
            {
                try
                {
                    if (rule.When == when && KitSettings.Moments && _town.Started && IsHere(beaver) && (rule.Need == null || rule.Need == need) && MayStart(rule, beaver)) Expect(new Soon(beaver, rule));
                }
                catch (Exception error)
                {
                    rule.Break(error);
                }
            }
        }

        private void Expect(Soon soon)
        {
            // Not all in the same frame, or a crowd would look like one beaver.
            soon.From = Time.time + .2f + .8f * (float)_luck.NextDouble();
            _soon.Add(soon);
        }

        private void Begin()
        {
            for (var i = _soon.Count - 1; i >= 0; i--)
            {
                var soon = _soon[i];
                if (Time.time < soon.From) continue;
                try
                {
                    if (!IsDone(soon)) continue;
                }
                catch (Exception error)
                {
                    if (soon.Rule != null) soon.Rule.Break(error);
                    else soon.Motion.Break(error);
                }

                _soon.RemoveAt(i);
            }
        }

        /// <summary>It has begun, or it is too late for it.</summary>
        private bool IsDone(Soon soon)
        {
            if (!soon.Beaver || !soon.Beaver.Alive || soon.Motion.Broken) return true;
            // It eats or charges on until it is full. What it does because of that waits until it comes out.
            if (soon.Rule?.When == MomentRule.NeedIsFine && soon.Beaver.GetComponent<Enterer>().IsInside)
            {
                soon.From = Time.time;
                return false;
            }

            return Time.time >= soon.From + StillFresh || Start(soon.Beaver, soon.Owner, soon.Motion, soon.Rule?.AlsoInNeed == true);
        }

        // Looking for what lasts a while

        private void LookAround()
        {
            // Where no wave can start, as in a very fast game, nobody has to know who walks where.
            _meet = false;
            foreach (var rule in _meetings) _meet |= !rule.Broken && !Poser.IsTooFast(rule.Motion);
            if (!_meet)
            {
                _walkers.Clear();
                _walkersBefore.Clear();
            }

            for (var i = 0; i < InOneFrame; i++)
            {
                if (_next >= _round.Length)
                {
                    foreach (var gone in _seen.Keys.Where(one => !one || !one.Alive).ToList()) _seen.Remove(gone);
                    _round = _town.Beavers.ToArray();
                    _next = 0;
                    (_walkersBefore, _walkers) = (_walkers, _walkersBefore);
                    _walkers.Clear();
                    Costs.Walkers = _walkersBefore.Who.Count;
                    // A small town is looked at once in a frame, not twice.
                    return;
                }

                var beaver = _round[_next++];
                if (!beaver || !beaver.Alive) continue;
                var seen = SeenOf(beaver);
                if (seen.Broken) continue;
                Costs.Looked++;
                try
                {
                    Look(beaver, seen);
                }
                catch (Exception error)
                {
                    // Something of the game is missing on this one. It lives on without moments.
                    seen.Broken = true;
                    Log.Once("a beaver or bot is left out of moments that last, after an error: " + error);
                }
            }
        }

        private void Look(KitBeaver beaver, Seen seen)
        {
            seen.Know(beaver);
            // It sleeps for hours, so one look in a while is enough.
            if (_wakes) seen.Sleeps = seen.Behavior.IsRunningBehavior<SleepNeedBehavior>() && seen.Behavior.IsRunningExecutor<ApplyEffectExecutor>();
            if (!IsHere(beaver))
            {
                // Out of the picture nothing lasts.
                seen.Past.Clear();
                if (_poser.PlayedBy(beaver) is { } owner) foreach (var rule in _states) if (rule.Id == owner) _poser.Stop(beaver);
                return;
            }

            var walks = seen.Walks;
            foreach (var rule in _states)
            {
                try
                {
                    LookFor(rule, beaver, seen, walks);
                }
                catch (Exception error)
                {
                    rule.Break(error);
                }
            }

            if (!walks || !_meet) return;
            var since = Costs.Begin();
            var place = beaver.Transform.position;
            _walkers.Add(seen, place);
            if (_poser.CanPlay(beaver) && MayMeet(beaver, seen) && !Greet(seen, place, _walkers)) Greet(seen, place, _walkersBefore);
            Costs.End(Costs.Meetings, since);
        }

        private void LookFor(MomentRule rule, KitBeaver beaver, Seen seen, bool walks)
        {
            if (rule.Broken || !Holds(rule, beaver, seen, walks))
            {
                seen.Past.Remove(rule);
                if (_poser.PlayedBy(beaver) == rule.Id) _poser.Stop(beaver);
                return;
            }

            if (seen.Past.Contains(rule) || Poser.IsTooFast(rule.Motion) || !_poser.CanPlay(beaver) || !rule.IsForNow(beaver.Who) || !IsTime(rule, seen)) return;
            if (!rule.IsLucky((float)_luck.NextDouble())) Done(rule, seen);
            else if (Start(beaver, rule.Id, rule.Motion, rule.AlsoInNeed)) Done(rule, seen);
        }

        /// <summary>Most have met somebody in the last hours, so the time is asked first.</summary>
        private bool MayMeet(KitBeaver beaver, Seen seen)
        {
            foreach (var rule in _meetings) if (IsTime(rule, seen) && !Poser.IsTooFast(rule.Motion) && rule.IsForNow(beaver.Who)) return true;
            return false;
        }

        /// <summary>Two that come towards each other. Each one decides alone if it does something. True when they have met, whatever they do.</summary>
        private bool Greet(Seen seen, Vector3 place, Walkers others)
        {
            var beaver = seen.Beaver;
            others.LookAgain();
            Costs.Compared += others.Places.Count;
            for (var at = -1; (at = others.Next(at + 1, place, Meeting)) >= 0;)
            {
                var it = others.Who[at];
                var other = it.Beaver;
                if (other == beaver || !other || !other.Alive) continue;
                var way = other.Transform.position - place;
                if (way.sqrMagnitude > Meeting * Meeting || Math.Abs(way.y) > .5f) continue;
                if (Vector3.Dot(seen.Model.Rotation * Vector3.forward, way) < 0f || Vector3.Dot(it.Model.Rotation * Vector3.forward, way) > 0f) continue;
                Meets(beaver);
                Meets(other);
                return true;
            }

            return false;
        }

        private void Meets(KitBeaver beaver)
        {
            foreach (var rule in _meetings) if (MayStart(rule, beaver)) Start(beaver, rule.Id, rule.Motion, false);
        }

        private static bool Holds(MomentRule rule, KitBeaver beaver, Seen seen, bool walks)
        {
            if (rule.Motion.Walking && !walks) return false;
            switch (rule.When)
            {
                case MomentRule.Walks: return true;
                case MomentRule.Wanders: return seen.Behavior.IsRunningBehavior<WanderRootBehavior>();
                case MomentRule.GoesToBed: return seen.Behavior.IsRunningBehavior<SleepNeedBehavior>();
                case MomentRule.NeedIsLow:
                    var needs = seen.Needs;
                    return needs.HasNeed(rule.Need) && needs.NeedIsEnabled(rule.Need) && !needs.NeedIsFavorable(rule.Need);
                default:
                    foreach (var place in rule.Places) if (place.Building && IsNear(beaver, place.Center, rule.Within) && place.HasSomebody) return true;
                    return false;
            }
        }

        // Who may, and how it starts

        private bool IsHere(KitBeaver beaver) => beaver && beaver.Alive && beaver.AwayOwner == null && _sight.Sees(beaver.Transform.position);

        private static bool IsNear(BaseComponent beaver, Vector3 place, float tiles) => (beaver.Transform.position - place).sqrMagnitude <= tiles * tiles;

        private static bool IsWalking(KitBeaver beaver) => !beaver.GetComponent<Walker>().Stopped() && !beaver.GetComponent<Enterer>().IsInside && !Swims(beaver);

        private static bool Swims(KitBeaver beaver) => beaver.GetComponent<SwimmingAnimator>() is { } swimmer && swimmer && swimmer.IsSwimming;

        private bool MayStart(MomentRule rule, KitBeaver beaver)
        {
            if (Poser.IsTooFast(rule.Motion) || !rule.IsForNow(beaver.Who)) return false;
            var seen = SeenOf(beaver);
            if (!IsTime(rule, seen)) return false;
            Done(rule, seen);
            return rule.IsLucky((float)_luck.NextDouble());
        }

        private Seen SeenOf(KitBeaver beaver) => _seen.TryGetValue(beaver, out var seen) ? seen : _seen[beaver] = new Seen();

        private bool IsTime(MomentRule rule, Seen seen) => rule.EveryHours <= 0f || !seen.Next.TryGetValue(rule, out var next) || _town.Now >= next;

        private void Done(MomentRule rule, Seen seen)
        {
            if (rule.EveryHours > 0f) seen.Next[rule] = _town.Now + rule.EveryHours / 24.0;
            // Without a waiting time it comes once for each time that it is so.
            else if (rule.IsState) seen.Past.Add(rule);
        }

        /// <summary>False when it can't start now; a moment later it may.</summary>
        private bool Start(KitBeaver beaver, string owner, Motion motion, bool alsoInNeed)
        {
            if (!_poser.CanPlay(beaver) || !alsoInNeed && beaver.GetComponent<NeedManager>().AnyNeedIsInCriticalState()) return false;
            if (motion.Walking) return IsWalking(beaver) && _poser.Play(beaver, owner, motion);
            if (Swims(beaver) || !StandsAbout(beaver) || !_poser.Play(beaver, owner, motion)) return false;
            // The game lets it stand for a while between two walks. That while begins again, so that it doesn't walk away from its own pose.
            beaver.GetComponent<WaitExecutor>().LaunchForSpecifiedTime(HoursFor(motion));
            return true;
        }

        private static bool StandsAbout(KitBeaver beaver)
        {
            var behavior = beaver.GetComponent<BehaviorManager>();
            return behavior.IsRunningBehavior<WanderRootBehavior>() && behavior.IsRunningExecutor<WaitExecutor>() && !beaver.GetComponent<Enterer>().IsInside;
        }

        /// <summary>A little longer than the pose, because the clip may come a few frames late.</summary>
        private float HoursFor(Motion motion) => _town.Clock.SecondsToHours(Math.Min(motion.Seconds, MomentRule.LongestStand) + .3f);

        // Before work

        private bool Waits(BaseComponent one)
        {
            var beaver = (KitBeaver)one;
            return KitSettings.Moments && KitSettings.Moves && (Woke(beaver) || _soon.Any(soon => soon.Beaver == beaver && soon.Rule?.MayWaitBeforeWork == true && !soon.Motion.Walking));
        }

        private bool Woke(KitBeaver beaver) => _seen.TryGetValue(beaver, out var seen) && seen.Sleeps && Any(MomentRule.WakesUp);

        private Decision Wait(BehaviorAgent agent)
        {
            var beaver = KitBeaver.Of(agent);
            MomentRule rule = null;
            if (Woke(beaver))
            {
                _seen[beaver].Sleeps = false;
                if (IsHere(beaver)) rule = _rules.FirstOrDefault(one => one.When == MomentRule.WakesUp && MayStart(one, beaver));
            }

            var at = rule != null ? -1 : _soon.FindIndex(soon => soon.Beaver == beaver && soon.Rule?.MayWaitBeforeWork == true && !soon.Motion.Walking);
            if (at >= 0)
            {
                rule = _soon[at].Rule;
                _soon.RemoveAt(at);
            }

            if (rule == null || Poser.IsTooFast(rule.Motion) || Swims(beaver) || beaver.GetComponent<NeedManager>().AnyNeedIsInCriticalState()) return Decision.ReleaseNow();
            // As when it starts to walk: it steps out of its home first.
            var enterer = beaver.GetComponent<Enterer>();
            if (enterer.IsInside) enterer.Exit();
            return _poser.Play(beaver, rule.Id, rule.Motion) ? Habits.Wait(agent, HoursFor(rule.Motion)) : Decision.ReleaseNow();
        }

        private void Read()
        {
            try
            {
                foreach (var spec in _specs.GetSpecs<BeaverMomentSpec>())
                {
                    var rule = MomentRule.From(spec, _factions.Current.Id, _poser.Find, out var problem);
                    if (problem != null) Log.Problem($"moment {spec.Id} of {_town.SourceOf(spec.Blueprint)} is left out: {problem}");
                    if (rule == null) continue;
                    if (_rules.RemoveAll(one => one.Id == rule.Id) > 0) Log.Problem($"moment {rule.Id} is there twice. The one of {_town.SourceOf(spec.Blueprint)} counts");
                    _rules.Add(rule);
                }
            }
            catch (Exception error)
            {
                Log.Problem("a moment file can't be read, so it and the ones after it are left out: " + error);
            }

            if (_rules.Count > 0) Log.Write($"{_rules.Count} moments: {string.Join(", ", _rules.Select(rule => rule.Id))}");
        }

        /// <summary>Something that has happened, for one beaver that hasn't done anything about it yet.</summary>
        private sealed class Soon
        {
            internal readonly KitBeaver Beaver;
            internal readonly MomentRule Rule;
            internal readonly string Owner;
            internal readonly Motion Motion;
            internal float From;

            internal Soon(KitBeaver beaver, MomentRule rule) : this(beaver, rule, rule.Id, rule.Motion)
            {
            }

            internal Soon(KitBeaver beaver, MomentRule rule, string owner, Motion motion) => (Beaver, Rule, Owner, Motion) = (beaver, rule, owner, motion);
        }

        private sealed class Seen
        {
            internal readonly HashSet<MomentRule> Past = new HashSet<MomentRule>();
            internal readonly Dictionary<MomentRule, double> Next = new Dictionary<MomentRule, double>();
            internal bool Sleeps, Broken;

            // Asked for every beaver again and again, so they are kept.
            internal KitBeaver Beaver { get; private set; }
            internal BehaviorManager Behavior { get; private set; }
            internal NeedManager Needs { get; private set; }
            internal CharacterModel Model { get; private set; }
            private Walker _walker;
            private Enterer _enterer;
            private SwimmingAnimator _swimmer;

            internal bool Walks => !_walker.Stopped() && !_enterer.IsInside && !(_swimmer && _swimmer.IsSwimming);

            internal void Know(KitBeaver beaver)
            {
                if (Beaver) return;
                Behavior = beaver.GetComponent<BehaviorManager>();
                Needs = beaver.GetComponent<NeedManager>();
                Model = beaver.GetComponent<CharacterModel>();
                _walker = beaver.GetComponent<Walker>();
                _enterer = beaver.GetComponent<Enterer>();
                _swimmer = beaver.GetComponent<SwimmingAnimator>();
                Beaver = beaver;
            }
        }

        /// <summary>Those who walked in the picture in one round, and where they were a few frames ago.</summary>
        private sealed class Walkers
        {
            internal readonly List<Seen> Who = new List<Seen>();
            internal readonly Crossings Places = new Crossings();
            private int _frame;
            private float _time;

            internal void Clear()
            {
                Who.Clear();
                Places.Clear();
            }

            internal void Add(Seen seen, Vector3 place)
            {
                if (Who.Count == 0) (_frame, _time) = (Time.frameCount, Time.time);
                Who.Add(seen);
                Places.Add(place.x, place.y, place.z);
            }

            internal void LookAgain()
            {
                if (Time.frameCount - _frame < PlacesLast) return;
                (_frame, _time) = (Time.frameCount, Time.time);
                for (var i = 0; i < Who.Count; i++)
                {
                    if (!Who[i].Beaver) continue;
                    var place = Who[i].Beaver.Transform.position;
                    Places.Move(i, place.x, place.y, place.z);
                }
            }

            internal int Next(int at, Vector3 place, float tiles) => Places.Next(at, place.x, place.y, place.z, tiles, Time.time - _time);
        }

        private static class Fireworks
        {
            [HarmonyPatch("Timberborn.FireworkSystem.FireworkSpawner", "SpawnFirework")]
            private static class Launched
            {
                private static void Postfix(FireworkLauncher fireworkLauncher) => Current?.InTown(MomentRule.Firework, fireworkLauncher.Transform.position);
            }
        }
    }
}
