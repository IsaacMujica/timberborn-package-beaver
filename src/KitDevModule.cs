using System;
using System.Linq;
using Timberborn.Debugging;
using Timberborn.QuickNotificationSystem;
using Timberborn.SelectionSystem;

namespace BeaverKit
{
    /// <summary>Buttons in the game's developer panel, for modders.</summary>
    public sealed class KitDevModule : IDevModule
    {
        private readonly EntitySelectionService _selection;
        private readonly QuickNotificationService _notifications;
        private readonly LookBook _book;
        private readonly LookPainter _painter;
        private readonly FarHats _farHats;
        private readonly Actions _actions;
        private readonly Poser _poser;
        private readonly Moments _moments;
        private readonly WorkshopWindow _workshop;

        public KitDevModule(EntitySelectionService selection, QuickNotificationService notifications, LookBook book, LookPainter painter, FarHats farHats, Actions actions, Poser poser, Moments moments, WorkshopWindow workshop)
        {
            _selection = selection;
            _notifications = notifications;
            _book = book;
            _painter = painter;
            _farHats = farHats;
            _actions = actions;
            _poser = poser;
            _moments = moments;
            _workshop = workshop;
        }

        public DevModuleDefinition GetDefinition() => new DevModuleDefinition.Builder()
            .AddMethod(DevMethod.Create("Package Beaver: open the beaver workshop", _workshop.Toggle))
            .AddMethod(DevMethod.Create("Package Beaver: give the selected beaver the next look", NextLook))
            .AddMethod(DevMethod.Create("Package Beaver: take all given looks from the selected beaver", TakeAll))
            .AddMethod(DevMethod.Create("Package Beaver: looks of the selected beaver", OfSelected))
            .AddMethod(DevMethod.Create("Package Beaver: life of the selected beaver or bot", LifeOfSelected))
            .AddMethod(DevMethod.Create("Package Beaver: report to Player.log", Report))
            .Build();

        private void NextLook()
        {
            var beaver = Selected();
            var ids = _book.All.Select(look => look.Id).OrderBy(id => id, StringComparer.Ordinal).ToList();
            if (!beaver || ids.Count == 0) return;
            var last = beaver.Given.LastOrDefault(given => given.Picked)?.Id;
            if (last != null) beaver.Take(last);
            var next = ids[(ids.IndexOf(last) + 1) % ids.Count];
            Looks.Pick(beaver, next);
            _notifications.SendNotification("Look " + next);
        }

        private void TakeAll()
        {
            var beaver = Selected();
            if (!beaver) return;
            foreach (var id in beaver.Given.Select(given => given.Id).ToList()) beaver.Take(id);
        }

        private void OfSelected()
        {
            var beaver = Selected();
            if (!beaver) return;
            var given = beaver.Given.Select(one => one.Id + (one.Until > 0 ? $" for {one.Until - _book.Now:0.00} days" : "")).ToList();
            Say($"looks: {string.Join(", ", Looks.All(beaver))}; given: {string.Join(", ", given)}");
        }

        private void LifeOfSelected()
        {
            var selected = _selection.SelectedObject;
            var beaver = selected ? KitBeaver.Of(selected) : null;
            if (!beaver)
            {
                _notifications.SendWarningNotification("Select a beaver or bot first.");
                return;
            }

            Say(beaver.Report());
        }

        private void Report() => Say(Looks.Report() + "\n" + _painter.Report + "\n" + _farHats.Report + "\n" + _actions.Report + "\n" + _poser.Report + "\n" + _moments.Report + "\n" + Town.Current?.Report());

        private void Say(string text)
        {
            Log.Write(text);
            _notifications.SendNotification(text);
        }

        private BeaverLooks Selected()
        {
            var selected = _selection.SelectedObject;
            var looks = selected ? selected.GetComponent<BeaverLooks>() : null;
            if (!looks) _notifications.SendWarningNotification("Select a beaver first.");
            return looks;
        }
    }
}
