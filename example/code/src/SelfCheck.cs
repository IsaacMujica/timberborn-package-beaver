using System;
using System.Collections.Generic;
using System.Linq;
using BeaverKit;
using Timberborn.BaseComponentSystem;
using Timberborn.Characters;
using Timberborn.Debugging;
using Timberborn.QuickNotificationSystem;
using Timberborn.SelectionSystem;
using Timberborn.WorkSystem;
using UnityEngine;

namespace BeaverKitSampleCode
{
    /// <summary>
    /// Buttons in the developer panel. The first tries most calls of Package Beaver on the selected adult, puts everything back and writes to Player.log
    /// what worked; the beaver may get another job afterwards. The second shows what happens when a mod has a fault.
    /// </summary>
    public sealed class SelfCheck : IDevModule
    {
        private const string Key = "BeaverKitSampleCode.Check";

        private readonly EntitySelectionService _selection;
        private readonly QuickNotificationService _notifications;
        private readonly Sleds _sleds;
        private readonly List<string> _failed = new List<string>();
        private int _done;

        public SelfCheck(EntitySelectionService selection, QuickNotificationService notifications, Sleds sleds)
        {
            _sleds = sleds;
            _selection = selection;
            _notifications = notifications;
        }

        public DevModuleDefinition GetDefinition() => new DevModuleDefinition.Builder()
            .AddMethod(DevMethod.Create("Package Beaver sample: check all calls on the selected adult", Run))
            .AddMethod(DevMethod.Create("Package Beaver sample: break the habit of looking around", () => LookingAround.BreakNext = true))
            .AddMethod(DevMethod.Create("Package Beaver sample: give the selected beaver or bot a sled to pull, or take it away", ToggleSled))
            .Build();

        private void ToggleSled()
        {
            var selected = _selection.SelectedObject;
            var beaver = selected ? selected.GetComponent<Character>() : null;
            if (!beaver || !_sleds.Toggle(beaver)) _notifications.SendWarningNotification("Select a living beaver or bot that pulls nothing else.");
        }

        private void Run()
        {
            var selected = _selection.SelectedObject;
            var worker = selected ? selected.GetComponent<Worker>() : null;
            if (!worker || Life.IsBot(worker))
            {
                _notifications.SendWarningNotification("Select an adult beaver first.");
                return;
            }

            _failed.Clear();
            _done = 0;
            CheckMemory(worker);
            CheckBonuses(worker);
            CheckWork(worker);
            CheckNeeds(worker);
            CheckLifeAndMoves(worker);
            var text = $"{_done - _failed.Count} of {_done} checks passed{(_failed.Count > 0 ? ", failed: " + string.Join("; ", _failed) : "")}";
            Debug.Log("[BeaverKitSampleCode] " + text);
            _notifications.SendNotification(text);
        }

        private void Check(string what, Func<bool> works)
        {
            _done++;
            try
            {
                if (!works()) _failed.Add(what);
            }
            catch (Exception error)
            {
                _failed.Add(what);
                Debug.LogWarning($"[BeaverKitSampleCode] {what}: {error}");
            }
        }

        private void CheckMemory(BaseComponent beaver)
        {
            Check("memory is kept", () => Memory.Set(beaver, Key, "a\tb") && Memory.Get(beaver, Key) == "a\tb" && Memory.With(Key).Count == 1);
            Check("set only if empty", () => !Memory.SetIfEmpty(beaver, Key, "c") && Memory.Get(beaver, Key) == "a\tb");
            Check("memory is forgotten", () => Memory.Set(beaver, Key, null) && Memory.Get(beaver, Key) == null && Memory.With(Key).Count == 0);
        }

        private void CheckBonuses(BaseComponent beaver)
        {
            const string bonus = "CarryingCapacity";
            var before = Bonuses.Total(beaver, bonus);
            Check("a bonus counts once", () => Bonuses.Set(beaver, Key, bonus, .5f) && Bonuses.Set(beaver, Key, bonus, .5f) && Near(Bonuses.Total(beaver, bonus), before + .5f));
            Check("a scale counts for all", () => Bonuses.Scale(beaver, Key, bonus, 2f) && Near(Bonuses.Total(beaver, bonus), (before + .5f) * 2f));
            Check("bonuses go away", () => Bonuses.Set(beaver, Key, bonus, 0f) && Bonuses.Scale(beaver, Key, bonus, 1f) && Near(Bonuses.Total(beaver, bonus), before));
            Check("an unknown bonus is refused", () => !Bonuses.Set(beaver, Key, "Nonsense", 1f));
        }

        private void CheckWork(Worker worker)
        {
            var hours = worker.GetComponent<WorkerWorkingHours>();
            var refuser = worker.GetComponent<WorkRefuser>();
            var usual = hours.AreWorkingHours;
            Check("free time", () => Work.SetHours(worker, Key, false) && !hours.AreWorkingHours);
            Check("working time", () => Work.SetHours(worker, Key, true) && hours.AreWorkingHours);
            Check("the town's hours again", () => Work.SetHours(worker, Key, null) && hours.AreWorkingHours == usual);
            Check("free for the whole shift", () => Work.SetShare(worker, Key, 0f) && !hours.AreWorkingHours);
            Check("the whole shift again", () => Work.SetShare(worker, Key, 1f) && hours.AreWorkingHours == usual);
            Check("refuses work", () => Work.Refuse(worker, Key) && refuser.RefusesWork && !worker.Employed);
            Check("may work again", () => Work.Allow(worker, Key) && !refuser.RefusesWork);
            Check("injuries", () => Work.ScaleInjuries(worker, Key, .5f) && Work.ScaleInjuries(worker, Key, 1f));
        }

        private void CheckNeeds(BaseComponent beaver)
        {
            const string need = "Hunger";
            var before = Needs.Points(beaver, need);
            var wellbeing = Needs.Wellbeing(beaver);
            Check("a need is lowered and filled", () =>
            {
                Needs.Fill(beaver, need, -.1f);
                var lower = Needs.Points(beaver, need);
                Needs.Fill(beaver, need, .1f);
                return lower < before && Needs.Points(beaver, need) > lower;
            });
            Check("a need is switched off and on", () => Needs.Switch(beaver, Key, need, false) && !Needs.Fill(beaver, need, .1f)
                && Needs.Switch(beaver, Key, need, true) && Needs.Fill(beaver, need, .01f) && Math.Abs(Needs.Wellbeing(beaver) - wellbeing) <= 1);
        }

        private void CheckLifeAndMoves(BaseComponent beaver)
        {
            Check("its origin", () => !string.IsNullOrEmpty(Family.OriginOf(beaver)));
            Check("days left", () => Life.DaysLeft(beaver) is > 0f and < 1000f && !string.IsNullOrEmpty(Life.IdOf(beaver)));
            Check("away and back", () => Life.SendAway(beaver, Key) && Life.AwayWith(beaver) == Key && !Life.BringBack(beaver, "Somebody") && Life.BringBack(beaver, Key)
                && Life.AwayWith(beaver) == null);
            Check("a missing animation is only said", () => Moves.Has(beaver, "Sitting") && !Moves.Has(beaver, "BeaverKitSampleCode.Nonsense"));
            Check("placed and free again", () => Moves.Place(beaver, Key, beaver.Transform, "Sitting") && !Moves.Free(beaver, "Somebody") && Moves.Free(beaver, Key));
            var cart = new GameObject("BeaverKitSampleCode.Cart");
            Check("pulls a cart for one mod only", () => Moves.Pull(beaver, Key, cart.transform) && Moves.PullsFor(beaver) == Key && !Moves.Pull(beaver, "Somebody", beaver.Transform)
                && !Moves.Place(beaver, "Somebody", beaver.Transform) && !Moves.StopPulling(beaver, "Somebody") && Moves.StopPulling(beaver, Key) && Moves.PullsFor(beaver) == null);
            UnityEngine.Object.Destroy(cart);
            Check("a living body can't be kept", () => !Life.KeepBody(beaver, Key, 1f));
        }

        private static bool Near(float one, float other) => Math.Abs(one - other) < .001f;
    }
}
