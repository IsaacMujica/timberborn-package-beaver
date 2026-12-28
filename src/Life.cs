using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Timberborn.BaseComponentSystem;
using Timberborn.BehaviorSystem;
using Timberborn.BonusSystem;
using Timberborn.Characters;
using Timberborn.DeathSystem;
using Timberborn.GameDistricts;
using Timberborn.LifeSystem;
using Timberborn.MortalSystem;
using Timberborn.WalkingSystem;
using UnityEngine;

namespace BeaverKit
{
    /// <summary>
    /// What happens to beavers and bots, from birth to the end, and a few things that only one mod at a time can decide. Listeners are forgotten when the
    /// town closes, so add yours again in each Load().
    /// </summary>
    public static class Life
    {
        internal static readonly HashSet<string> AwayOwners = new HashSet<string>();
        private static readonly List<LastPlace> Places = new List<LastPlace>();

        /// <summary>Once for everybody in each game: while a town loads, for newborns and newcomers, and again when a kit has become an adult. Set what is not saved here.</summary>
        public static event Action<BaseComponent> Appeared;

        /// <summary>A new beaver or bot, founders and those from pods too. Not at loading. Its parents, home and district are known.</summary>
        public static event Action<BaseComponent> Born;

        /// <summary>The kit is still there. The adult has its memories and looks already.</summary>
        public static event Action<BaseComponent, BaseComponent> GrewUp;

        /// <summary>Exactly once for each death, while the district is still known. Bodies in a loaded town are told again, with AlreadyDead, unless their time is over.</summary>
        public static event Action<Death> Died;

        /// <summary>A body, or somebody who died away, is being taken out of the game.</summary>
        public static event Action<BaseComponent> BodyGone;

        public static event Action<BaseComponent> ChangedJob;

        public static event Action<BaseComponent> ChangedHome;

        /// <summary>It was away, and is not any more, for whatever reason.</summary>
        public static event Action<BaseComponent> CameBack;

        /// <summary>Everybody alive, bots too.</summary>
        public static IReadOnlyList<BaseComponent> Everybody => Town.Current?.Beavers.Where(beaver => beaver && beaver.Alive).Cast<BaseComponent>().ToList() ?? new List<BaseComponent>();

        /// <summary>Its number in Family and Memory, the same for a kit and the adult it becomes. Null when it is no beaver or bot.</summary>
        public static string IdOf(BaseComponent beaver) => KitBeaver.Of(beaver)?.Id;

        public static bool IsKit(BaseComponent beaver) => KitBeaver.Of(beaver)?.IsKit == true;

        public static bool IsBot(BaseComponent beaver) => KitBeaver.Of(beaver)?.IsBot == true;

        /// <summary>Days until old age, with the bonus for a longer life counted in. It can still die of something else. 0 when the day has come.</summary>
        public static float DaysLeft(BaseComponent beaver)
        {
            var kit = KitBeaver.Of(beaver);
            var life = kit ? kit.GetComponent<LifeProgressor>() : null;
            if (!life) return 0f;
            var town = Town.Current;
            var perDay = town.Lives.LifeProgressIncreasePerTick * 24f / town.Clock.FixedDeltaTimeInHours;
            return Math.Max(0f, (kit.GetComponent<ILongevity>().ExpectedLongevity - life.LifeProgress) / perDay * kit.GetComponent<BonusManager>().Multiplier("LifeExpectancy"));
        }

        /// <summary>The day, with fraction, on which it moved into its present home. 0 when it has none, or lived there before Package Beaver came.</summary>
        public static double HomeSince(BaseComponent beaver) => KitBeaver.Of(beaver) is { HasHome: true } kit ? kit.HomeSince : 0;

        /// <summary>For a mod that counted these days itself before: only when the day is unknown so far.</summary>
        public static bool SetHomeSinceIfUnknown(BaseComponent beaver, double day)
        {
            if (!(KitBeaver.Of(beaver) is { HasHome: true, HomeSince: 0 } kit) || day <= 0) return false;
            kit.SetHomeSince(day);
            return true;
        }

        // Away

        /// <summary>Call this in Load() with the name that you use for beavers that are away. Without it they come back when a town is loaded, because your mod is gone.</summary>
        public static void AddAwayOwner(string owner)
        {
            _ = Town.Needed;
            AwayOwners.Add(owner);
        }

        /// <summary>
        /// Marks a beaver as away with you. It is only a mark: you decide where it is and what it does. Other mods' habits leave it alone. It is saved, and
        /// ends when `place`, a building of yours, is gone. False when another mod has it.
        /// </summary>
        public static bool SendAway(BaseComponent beaver, string owner, BaseComponent place = null)
        {
            if (!AwayOwners.Contains(owner)) throw new InvalidOperationException($"Package Beaver: call Life.AddAwayOwner(\"{owner}\") in Load() first.");
            return KitBeaver.Of(beaver)?.GoAway(owner, place) == true;
        }

        public static bool BringBack(BaseComponent beaver, string owner)
        {
            if (!(KitBeaver.Of(beaver) is { } kit) || kit.AwayOwner == null || kit.AwayOwner != owner) return false;
            kit.ComeBack();
            return true;
        }

        /// <summary>With whom it is away, or null. Ask this before you do something with a beaver.</summary>
        public static string AwayWith(BaseComponent beaver) => KitBeaver.Of(beaver)?.AwayOwner;

        // Death

        /// <summary>
        /// Where somebody goes on the day of old age, instead of a random spot; those at home would stay there. Return null to pass. The highest priority
        /// that answers decides. Not asked for hunger, thirst or accidents.
        /// </summary>
        public static void AddLastPlace(string id, Func<BaseComponent, DeathPlace?> choose, int priority = 0)
        {
            _ = Town.Needed;
            if (!Patches.Use(typeof(LastWalk))) return;
            Places.RemoveAll(one => one.Id == id);
            Places.Add(new LastPlace(id, choose, priority));
            Places.Sort((one, other) => other.Priority.CompareTo(one.Priority));
        }

        /// <summary>
        /// Lets a body lie for exactly so many hours from now, also when it had more; ask again to make it longer. One mod at a time. It is saved, and if your mod is gone the body goes at
        /// the end of that time. False when another mod has it.
        /// </summary>
        public static bool KeepBody(BaseComponent body, string owner, float hours) => KitBeaver.Of(body)?.KeepBody(owner, hours) == true;

        /// <summary>Another mod may have it now. With `now` it is taken away at once, and otherwise when its time is over.</summary>
        public static bool LetBodyGo(BaseComponent body, string owner, bool now = false) => KitBeaver.Of(body)?.LetBodyGo(owner, now) == true;

        /// <summary>0 for the living, and for a body that goes now.</summary>
        public static float BodyHoursLeft(BaseComponent body) => KitBeaver.Of(body)?.BodyHoursLeft ?? 0f;

        public static string BodyKeptBy(BaseComponent body) => KitBeaver.Of(body)?.BodyHolder;

        /// <summary>It dies far from here: no body, and the player reads your sentence. Died tells everybody, once, with HasBody false.</summary>
        public static bool DieAway(BaseComponent beaver, string sentence)
        {
            var kit = KitBeaver.Of(beaver);
            if (!kit || !kit.Alive) return false;
            var character = kit.GetComponent<Character>();
            kit.TellDeath(false, sentence: sentence);
            if (!string.IsNullOrEmpty(sentence)) Town.Current.Notifications.Post(sentence, character);
            kit.GameObject.SetActive(false);
            character.DestroyCharacter();
            return true;
        }

        internal static DeathPlace? LastPlaceOf(KitBeaver beaver)
        {
            foreach (var place in Places)
            {
                if (place.Choose(beaver) is { } chosen) return chosen;
            }

            return null;
        }

        internal static void TellAppeared(KitBeaver beaver) => Entry.Tell(Appeared, beaver, "Life.Appeared");

        internal static void TellBorn(KitBeaver beaver) => Entry.Tell(Born, beaver, "Life.Born");

        internal static void TellDied(Death death) => Entry.Tell(Died, death, "Life.Died");

        internal static void TellBodyGone(KitBeaver beaver) => Entry.Tell(BodyGone, beaver, "Life.BodyGone");

        internal static void TellChangedJob(KitBeaver beaver) => Entry.Tell(ChangedJob, beaver, "Life.ChangedJob");

        internal static void TellChangedHome(KitBeaver beaver) => Entry.Tell(ChangedHome, beaver, "Life.ChangedHome");

        internal static void TellCameBack(KitBeaver beaver) => Entry.Tell(CameBack, beaver, "Life.CameBack");

        internal static void TellGrewUp(KitBeaver kit, KitBeaver adult)
        {
            if (GrewUp == null) return;
            foreach (Action<BaseComponent, BaseComponent> listener in GrewUp.GetInvocationList())
            {
                Entry.Tell<KitBeaver>(_ => listener(kit, adult), adult, "Life.GrewUp");
            }
        }

        internal static void Clear()
        {
            AwayOwners.Clear();
            Places.Clear();
            Appeared = Born = BodyGone = ChangedJob = ChangedHome = CameBack = null;
            GrewUp = null;
            Died = null;
        }

        private sealed class LastPlace : Entry
        {
            private readonly Func<BaseComponent, DeathPlace?> _choose;

            internal LastPlace(string id, Func<BaseComponent, DeathPlace?> choose, int priority) : base(id, priority) => _choose = choose;

            internal DeathPlace? Choose(BaseComponent beaver) => Run(() => _choose(beaver), null);
        }

        private static class LastWalk
        {
            /// <summary>The first question on the last day. The answer is kept, so that it doesn't change on the way.</summary>
            [HarmonyPatch(typeof(DieRootBehavior), "WalkToDeathPositionBeforeDying", MethodType.Getter)]
            private static class Leave
            {
                private static void Postfix(DieRootBehavior __instance, ref bool __result)
                {
                    if (Places.Count == 0 || __instance.GetComponent<Mortal>().ShouldDiePublicly) return;
                    var kit = KitBeaver.Of(__instance);
                    if (!kit) return;
                    kit.ChosenDeathPlace ??= LastPlaceOf(kit);
                    if (kit.ChosenDeathPlace is { } place) __result = place.Position != null;
                }
            }

            [HarmonyPatch(typeof(DieRootBehavior), "GoToRandomDeathPosition")]
            private static class Walk
            {
                private static bool Prefix(DieRootBehavior __instance, ref Decision __result)
                {
                    if (!(KitBeaver.Of(__instance)?.ChosenDeathPlace?.Position is { } position)) return true;
                    var walk = __instance.GetComponent<WalkToPositionExecutor>();
                    var status = walk.Launch(position);
                    if (status == ExecutorStatus.Failure) return true;
                    __result = status == ExecutorStatus.Running ? Decision.ReturnWhenFinished(walk) : Decision.ReturnNextTick();
                    return false;
                }
            }
        }
    }

    /// <summary>Where a beaver dies of old age.</summary>
    public readonly struct DeathPlace
    {
        internal readonly Vector3? Position;

        private DeathPlace(Vector3? position) => Position = position;

        /// <summary>It stays where it is, for example on its seat.</summary>
        public static DeathPlace Here => new DeathPlace(null);

        /// <summary>It walks there first. Without a way it goes to a random spot, as in the game.</summary>
        public static DeathPlace At(Vector3 position) => new DeathPlace(position);
    }

    public sealed class Death
    {
        internal Death(KitBeaver beaver, Person person, Character character, string sentence, bool oldAge, bool hasBody, bool alreadyDead, string cause)
        {
            Beaver = beaver;
            Person = person;
            Name = character.FirstName;
            Age = character.Age;
            var citizen = beaver.GetComponent<Citizen>();
            District = citizen ? citizen.AssignedDistrict : null;
            Sentence = sentence;
            OldAge = oldAge;
            HasBody = hasBody;
            AlreadyDead = alreadyDead;
            Cause = cause;
        }

        // Causes. Any other is the id of a need, such as "Hunger".
        public const string OfAge = "OldAge";
        /// <summary>An explosion, or anything else that kills at once.</summary>
        public const string Accident = "Accident";
        /// <summary>A bot at the end of its days.</summary>
        public const string WornOut = "WornOut";
        /// <summary>While it was away with a mod.</summary>
        public const string Away = "Away";

        /// <summary>One of the causes above or the id of a need. Empty when nobody knows.</summary>
        public string Cause { get; }

        public BaseComponent Beaver { get; }

        /// <summary>Null for bots, and while Family is off.</summary>
        public Person Person { get; }

        public string Name { get; }

        public int Age { get; }

        /// <summary>Null for somebody without one, and for bodies in a loaded town.</summary>
        public DistrictCenter District { get; }

        /// <summary>What the player reads, or null.</summary>
        public string Sentence { get; }

        public bool OldAge { get; }

        public bool HasBody { get; }

        /// <summary>It died before this town was loaded.</summary>
        public bool AlreadyDead { get; }
    }
}
