using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Timberborn.BaseComponentSystem;
using Timberborn.BlueprintSystem;
using Timberborn.NeedApplication;
using Timberborn.WorkSystem;

namespace BeaverKit
{
    /// <summary>Who works, when, and how dangerous it is. Everything is under a key of yours, for one beaver or bot, and is not saved.</summary>
    public static class Work
    {
        /// <summary>Only those with hours of their own, so that all others cost one look into this list.</summary>
        internal static readonly HourList Hours = new HourList();

        private static readonly Dictionary<string, bool> Injuries = new Dictionary<string, bool>();

        /// <summary>It leaves its job at once and takes no new one until you, and everybody else who refused, allow it.</summary>
        public static bool Refuse(BaseComponent beaver, string key) => Change(beaver, key, true);

        public static bool Allow(BaseComponent beaver, string key) => Change(beaver, key, false);

        /// <summary>The keys of all mods that keep it from working.</summary>
        public static IReadOnlyCollection<string> RefusedBy(BaseComponent beaver) => KitBeaver.Of(beaver)?.Refusals.ToList() ?? new List<string>();

        /// <summary>
        /// Hours of its own: false for free time, true for working time, null for the town's hours again. When mods disagree, free time wins. A task that
        /// has begun is finished first.
        /// </summary>
        public static bool SetHours(BaseComponent beaver, string key, bool? working)
        {
            var kit = KitBeaver.Of(beaver);
            var hours = kit ? kit.GetComponent<WorkerWorkingHours>() : null;
            if (!hours || !Patches.Use(typeof(OwnHours))) return false;
            if (working is { } now) kit.Hours[key] = now;
            else kit.Hours.Remove(key);
            Hours.Set(kit, hours);
            return true;
        }

        /// <summary>
        /// The part of the town's working hours after which it is free: 0.8 is the first 80% of them, 1 takes it off. It follows when the player changes
        /// the hours, and needs no timer. The smallest share of all mods counts. A task that has begun is finished first.
        /// </summary>
        public static bool SetShare(BaseComponent beaver, string key, float share)
        {
            var kit = KitBeaver.Of(beaver);
            var hours = kit ? kit.GetComponent<WorkerWorkingHours>() : null;
            if (!hours || float.IsNaN(share) || share < 0f || !Patches.Use(typeof(OwnHours))) return false;
            if (share < 1f) kit.Shares[key] = share;
            else kit.Shares.Remove(key);
            Hours.Set(kit, hours);
            return true;
        }

        /// <summary>
        /// Scales the chance to get hurt at work, in demolition or while cutting: 0.5 is half, 1 takes it off. Several mods multiply. It changes the
        /// game's needs that count as injuries only, and not what a place does to everybody near it.
        /// </summary>
        public static bool ScaleInjuries(BaseComponent beaver, string key, float factor)
        {
            var kit = KitBeaver.Of(beaver);
            if (!kit || factor < 0f || float.IsNaN(factor) || !Patches.Use(typeof(Injury))) return false;
            if (factor == 1f) kit.InjuryChances.Remove(key);
            else kit.InjuryChances[key] = factor;
            return true;
        }

        internal static void Clear()
        {
            Hours.Clear();
            Injuries.Clear();
            Injury.Clear();
        }

        private static bool Change(BaseComponent beaver, string key, bool refuse)
        {
            var kit = KitBeaver.Of(beaver);
            var refuser = kit ? kit.GetComponent<WorkRefuser>() : null;
            if (!refuser || !Patches.Use(typeof(Refusal))) return false;
            if (refuse ? kit.Refusals.Add(key) : kit.Refusals.Remove(key)) Refusal.Update(refuser);
            return true;
        }

        private static bool IsInjury(NeedApplierEffectSpec effect)
        {
            if (Injuries.TryGetValue(effect.NeedId, out var is_)) return is_;
            // The game's mark for it is internal, so it is known by its name.
            var need = Town.Current.FactionNeeds.GetBeaverOrBotNeedById(effect.NeedId);
            return Injuries[effect.NeedId] = need?.Blueprint.Specs.Any(spec => spec.GetType().Name == "InjurableNeedSpec") == true;
        }

        /// <summary>What all mods together want for the hours of one beaver.</summary>
        internal readonly struct OwnTime
        {
            private readonly bool? _working;
            private readonly float _share;

            internal OwnTime(IReadOnlyCollection<bool> working, IReadOnlyCollection<float> shares)
            {
                _working = working.Count == 0 ? (bool?)null : working.All(one => one);
                _share = shares.Count == 0 ? 1f : shares.Min();
            }

            /// <summary>`town` is whether the town works now, `passed` how much of its working hours is over: 1 and more after them.</summary>
            internal bool Works(bool town, Func<float> passed) => (_working ?? town) && (_share >= 1f || passed() < _share);
        }

        internal sealed class HourList
        {
            private readonly Dictionary<WorkerWorkingHours, OwnTime> _hours = new Dictionary<WorkerWorkingHours, OwnTime>();

            internal int Count => _hours.Count;

            internal bool TryGet(WorkerWorkingHours beaver, out OwnTime own) => _hours.TryGetValue(beaver, out own);

            internal void Set(KitBeaver beaver, WorkerWorkingHours hours)
            {
                if (beaver.Hours.Count == 0 && beaver.Shares.Count == 0) _hours.Remove(hours);
                else _hours[hours] = new OwnTime(beaver.Hours.Values, beaver.Shares.Values);
            }

            internal void Remove(KitBeaver beaver)
            {
                if (beaver.Hours.Count > 0 || beaver.Shares.Count > 0) _hours.Remove(beaver.GetComponent<WorkerWorkingHours>());
            }

            internal void Clear() => _hours.Clear();
        }

        internal static class Refusal
        {
            internal static readonly Action<WorkRefuser> Update = AccessTools.MethodDelegate<Action<WorkRefuser>>(AccessTools.Method(typeof(WorkRefuser), "UpdateRefuseWork"));

            /// <summary>The game asks this only when something changes, not all the time.</summary>
            [HarmonyPatch(typeof(WorkRefuser), "ShouldRefuseWork")]
            private static class Also
            {
                private static void Postfix(WorkRefuser __instance, ref bool __result)
                {
                    if (!__result) __result = KitBeaver.Of(__instance)?.Refusals.Count > 0;
                }
            }
        }

        internal static class OwnHours
        {
            [HarmonyPatch(typeof(WorkerWorkingHours), nameof(WorkerWorkingHours.AreWorkingHours), MethodType.Getter)]
            private static class Instead
            {
                private static void Postfix(WorkerWorkingHours __instance, ref bool __result)
                {
                    if (Hours.Count > 0 && Hours.TryGet(__instance, out var own)) __result = own.Works(__result, Town.Current.ShiftPassed);
                }
            }
        }

        internal static class Injury
        {
            private static KitBeaver _inDanger;

            internal static void Clear() => _inDanger = null;

            /// <summary>In a workshop the game rolls for one worker after the other.</summary>
            [HarmonyPatch(typeof(WorkshopRandomNeedApplier), "TryApplyRandomNeedToWorker")]
            private static class InWorkshop
            {
                private static void Prefix(Worker worker) => _inDanger = KitBeaver.Of(worker);

                private static void Finalizer() => _inDanger = null;
            }

            /// <summary>For cutting and demolition the one who asks is the beaver itself.</summary>
            [HarmonyPatch(typeof(EffectProbabilityService), nameof(EffectProbabilityService.CanApply))]
            private static class Outside
            {
                private static void Prefix(IProbabilityGroupProvider probabilityGroupProvider, out bool __state)
                {
                    __state = !_inDanger;
                    if (__state) _inDanger = KitBeaver.Of(probabilityGroupProvider as BaseComponent);
                }

                private static void Finalizer(bool __state)
                {
                    if (__state) _inDanger = null;
                }
            }

            [HarmonyPatch(typeof(EffectProbabilityService), "GetEffectProbability")]
            private static class Chance
            {
                private static void Postfix(NeedApplierEffectSpec spec, ref float __result)
                {
                    if (!_inDanger || _inDanger.InjuryChances.Count == 0 || !IsInjury(spec)) return;
                    foreach (var factor in _inDanger.InjuryChances.Values) __result *= factor;
                }
            }
        }
    }
}
