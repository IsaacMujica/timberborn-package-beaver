using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Timberborn.BaseComponentSystem;
using Timberborn.Carrying;
using Timberborn.DwellingSystem;
using Timberborn.EnterableSystem;
using Timberborn.InventorySystem;
using Timberborn.Persistence;
using Timberborn.Reproduction;
using Timberborn.TemplateSystem;
using Timberborn.Workshops;
using Timberborn.WorldPersistence;

namespace BeaverKit
{
    /// <summary>Where the beaver that the game is making right now comes from.</summary>
    internal sealed class Births
    {
        // The class is internal, so it is looked up beside a public one.
        private static Type House => typeof(NewbornSpawner).Assembly.GetType("Timberborn.Reproduction.ProcreationHouse", true);

        private static Func<BaseComponent, bool> _canProcreate;
        private static Enterer _cameHome;

        internal string Origin { get; private set; }
        private string _place;
        private string _pod = "";
        private IReadOnlyList<string> _parents = new string[0];
        private IReadOnlyList<string> _carers = new string[0];

        internal static Births Current { get; private set; }

        internal static string BotMaker { get; set; }

        /// <summary>The recipe that this bot was made with.</summary>
        internal static string BotRecipe { get; set; }

        internal static void Clear()
        {
            Current = null;
            _cameHome = null;
            BotMaker = BotRecipe = null;
        }

        internal void WriteTo(Person person)
        {
            person.Origin = Origin;
            person.BirthPlace = _place;
            person.Pod = _pod;
            person.Parents = _parents;
            person.Carers = _carers;
        }

        internal static void End() => Current = null;

        internal static void Begin(BaseComponent building)
        {
            Current = null;
            if (Town.Current == null) return;
            try
            {
                var birth = new Births { _place = building.GetComponent<TemplateSpec>()?.TemplateName ?? "" };
                var pod = building.GetComponent<PodFeeders>();
                if (pod)
                {
                    birth.Origin = Family.Pod;
                    birth._pod = KitBeaver.NumberOf(building);
                    birth._carers = pod.TakeAll();
                }
                else
                {
                    birth.Origin = Family.Home;
                    birth._parents = ParentsIn(building.GetComponent<Dwelling>());
                }

                Current = birth;
            }
            catch (Exception error)
            {
                Log.Problem("a birth was not written down: " + error);
            }
        }

        /// <summary>The game only asks whether a second adult is there. This is the same first adult that answers its question.</summary>
        private static string[] ParentsIn(Dwelling home)
        {
            if (!_cameHome || !home) return new string[0];
            _canProcreate ??= AccessTools.MethodDelegate<Func<BaseComponent, bool>>(AccessTools.Method(House, "CanProcreate"));
            var other = home.AdultDwellers.FirstOrDefault(dweller => dweller.GameObject != _cameHome.GameObject && _canProcreate(dweller));
            return new[] { KitBeaver.Of(_cameHome)?.Id, KitBeaver.Of(other)?.Id }.Where(id => id != null).ToArray();
        }

        [HarmonyPatch]
        private static class Homecoming
        {
            private static MethodBase TargetMethod() => AccessTools.DeclaredMethod(House, "ProcreateAmongDwellers");

            private static void Prefix(Enterer enterer) => _cameHome = enterer;

            private static void Finalizer() => _cameHome = null;
        }

        /// <summary>A beaver has brought something. Only pods are looked at.</summary>
        [HarmonyPatch(typeof(CarryRootBehavior), "CompleteDelivery")]
        private static class Feeding
        {
            private static void Prefix(GoodReserver ____goodReserver, out Inventory __state) =>
                __state = ____goodReserver.HasReservedCapacity ? ____goodReserver.CapacityReservation.Inventory : null;

            private static void Postfix(CarryRootBehavior __instance, GoodCarrier ____goodCarrier, Inventory __state)
            {
                if (!__state || ____goodCarrier.IsCarrying) return;
                var pod = __state.GetComponent<PodFeeders>();
                if (!pod) return;
                var beaver = KitBeaver.Of(__instance);
                if (beaver && !beaver.IsBot) pod.Add(beaver.Id);
            }
        }
    }

    /// <summary>Always on, also without the family book: other mods ask where a newborn comes from. It runs only when one is made.</summary>
    internal static class Newborns
    {
        [HarmonyPatch(typeof(NewbornSpawner), nameof(NewbornSpawner.SpawnChild))]
        private static class NewKit
        {
            private static void Prefix(BaseComponent spawner) => Births.Begin(spawner);

            private static void Finalizer() => Births.End();
        }

        [HarmonyPatch(typeof(NewbornSpawner), nameof(NewbornSpawner.SpawnAdult))]
        private static class NewAdult
        {
            private static void Prefix(BaseComponent spawner) => Births.Begin(spawner);

            private static void Finalizer() => Births.End();
        }
    }

    /// <summary>Which building the game is making a bot in. On its own, so that a change in the game can't take the newborns along.</summary>
    internal static class NewBots
    {
        [HarmonyPatch]
        private static class NewBot
        {
            private static MethodBase TargetMethod() => AccessTools.DeclaredMethod(Type.GetType("Timberborn.BotUpkeep.BotManufactory, Timberborn.BotsUpkeep", true), "OnProductionFinished");

            private static void Prefix(BaseComponent __instance)
            {
                Births.BotMaker = __instance.GetComponent<TemplateSpec>()?.TemplateName;
                var works = __instance.GetComponent<Manufactory>();
                Births.BotRecipe = works ? works.CurrentRecipe?.Id : null;
            }

            private static void Finalizer() => Births.BotMaker = Births.BotRecipe = null;
        }
    }

    /// <summary>Who has brought food to a breeding pod since its last newborn.</summary>
    public sealed class PodFeeders : BaseComponent, IPersistentEntity
    {
        private const int Most = 6;
        private static readonly ComponentKey SaveKey = new ComponentKey("BeaverKit.PodFeeders");
        private static readonly ListKey<string> IdsKey = new ListKey<string>("Ids");

        private readonly List<string> _ids = new List<string>();

        internal void Add(string id)
        {
            if (id == null || _ids.Contains(id)) return;
            if (_ids.Count == Most) _ids.RemoveAt(0);
            _ids.Add(id);
        }

        internal string[] TakeAll()
        {
            var ids = _ids.ToArray();
            _ids.Clear();
            return ids;
        }

        public void Save(IEntitySaver entitySaver)
        {
            if (_ids.Count > 0) entitySaver.GetComponent(SaveKey).Set(IdsKey, _ids);
        }

        public void Load(IEntityLoader entityLoader)
        {
            if (entityLoader.TryGetComponent(SaveKey, out var loader)) _ids.AddRange(loader.Get(IdsKey));
        }
    }
}
