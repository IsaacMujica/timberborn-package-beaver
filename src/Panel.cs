using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Timberborn.BaseComponentSystem;
using Timberborn.Characters;
using Timberborn.CoreUI;
using Timberborn.EntityPanelSystem;
using Timberborn.EntitySystem;
using Timberborn.Localization;
using Timberborn.SelectionSystem;
using Timberborn.TemplateSystem;
using UnityEngine;
using UnityEngine.UIElements;

namespace BeaverKit
{
    /// <summary>Lines for the panel of the selected beaver or bot, all mods together in one box instead of one box for each.</summary>
    public static class Panel
    {
        internal static readonly List<Line> Lines = new List<Line>();
        private static readonly List<Line> AllTitles = new List<Line>();

        /// <summary>
        /// `text` is asked twice a second while the panel is open. Return a finished line in the player's language, or null for no line. Call it in Load().
        /// </summary>
        public static void Add(string id, Func<BaseComponent, string> text, int order = 0)
        {
            _ = Town.Needed;
            Lines.RemoveAll(one => one.Id == id);
            Lines.Add(new Line(id, text, order));
            Lines.Sort(Compare);
        }

        /// <summary>
        /// A short title behind the age, under the name: "Age: 12 · Keystone". Titles of several mods stand side by side. `text` is asked every frame while the
        /// panel is open, so keep it cheap; null for no title. Call it in Load().
        /// </summary>
        public static void AddTitle(string id, Func<BaseComponent, string> text, int order = 0)
        {
            _ = Town.Needed;
            if (!Patches.Use(typeof(Titles))) return;
            AllTitles.RemoveAll(one => one.Id == id);
            AllTitles.Add(new Line(id, text, order));
            AllTitles.Sort(Compare);
        }

        internal static void Clear()
        {
            Lines.Clear();
            AllTitles.Clear();
        }

        internal static string WithTitles(string subtitle, BaseComponent beaver)
        {
            foreach (var title in AllTitles)
            {
                var text = title.For(beaver);
                if (!string.IsNullOrEmpty(text)) subtitle += " · " + text;
            }

            return subtitle;
        }

        private static int Compare(Line one, Line other) => one.Priority != other.Priority ? one.Priority.CompareTo(other.Priority) : string.CompareOrdinal(one.Id, other.Id);

        internal static class Titles
        {
            [HarmonyPatch]
            private static class Subtitle
            {
                // Both classes are internal, so they are looked up by name.
                private static IEnumerable<MethodBase> TargetMethods() => new[] { "BeaversUI.BeaverEntityBadge, Timberborn.BeaversUI", "BotsUI.BotEntityBadge, Timberborn.BotsUI" }
                    .Select(name => (MethodBase)AccessTools.DeclaredMethod(Type.GetType("Timberborn." + name, true), "GetEntitySubtitle"));

                private static void Postfix(BaseComponent __instance, ref string __result)
                {
                    if (AllTitles.Count > 0) __result = WithTitles(__result, __instance);
                }
            }
        }

        internal sealed class Line : Entry
        {
            private readonly Func<BaseComponent, string> _text;

            internal Line(string id, Func<BaseComponent, string> text, int order) : base(id, order) => _text = text;

            internal string For(BaseComponent beaver) => Run(() => _text(beaver), null);
        }
    }

    /// <summary>The family of the selected beaver, and the lines of other mods. A click on a living relative goes there.</summary>
    public sealed class FamilyFragment : IEntityPanelFragment
    {
        private const float Seconds = .5f;
        private const int MostNames = 8;

        private readonly ILoc _loc;
        private readonly EntitySelectionService _selection;
        private readonly Town _town;
        private readonly TemplateNameMapper _templates;
        private VisualElement _root;
        private KitBeaver _beaver;
        private string _shown;
        private float _next;

        public FamilyFragment(ILoc loc, EntitySelectionService selection, Town town, TemplateNameMapper templates)
        {
            _loc = loc;
            _selection = selection;
            _town = town;
            _templates = templates;
        }

        public VisualElement InitializeFragment()
        {
            _root = new NineSliceVisualElement();
            _root.AddToClassList("entity-sub-panel");
            _root.AddToClassList("bg-sub-box--green");
            _root.ToggleDisplayStyle(false);
            return _root;
        }

        public void ShowFragment(BaseComponent entity)
        {
            _beaver = KitBeaver.Of(entity);
            _shown = null;
            Refresh();
        }

        public void ClearFragment()
        {
            _beaver = null;
            _root.ToggleDisplayStyle(false);
        }

        public void UpdateFragment()
        {
            if (_beaver && Time.unscaledTime >= _next) Refresh();
        }

        private void Refresh()
        {
            _next = Time.unscaledTime + Seconds;
            if (!_beaver)
            {
                _root.ToggleDisplayStyle(false);
                return;
            }

            var rows = new List<Row>();
            if (KitSettings.Family && KitSettings.FamilyPanel && _beaver.Person is { } person) AddFamily(rows, person);
            if (KitSettings.Family && KitSettings.FamilyPanel && NameOf(_beaver.Maker) is { } maker) rows.Add(new Row(_loc.T("BeaverKit.Maker", maker, _beaver.GetComponent<Character>().DayOfBirth.ToString())));
            foreach (var line in Panel.Lines)
            {
                var text = line.For(_beaver);
                if (!string.IsNullOrEmpty(text)) rows.Add(new Row(text));
            }

            _root.ToggleDisplayStyle(rows.Count > 0);
            // New labels only when something is different, so that a click isn't lost between two of them.
            var now = string.Join("\n", rows.Select(row => row.ToString()));
            if (now == _shown) return;
            _shown = now;
            _root.Clear();
            foreach (var row in rows) _root.Add(Draw(row));
        }

        private void AddFamily(List<Row> rows, Person person)
        {
            var known = new[] { Family.Home, Family.Pod, Family.Founder, Family.Newcomer, Family.Earlier }.Contains(person.Origin);
            // The day of birth of somebody from before is worked out by the game from its age.
            rows.Add(new Row(_loc.T("BeaverKit.Origin." + (known ? person.Origin : Family.Newcomer), person.BornDay.ToString())));
            var earlier = person.Story.Where(one => one.Kind == LifeEvent.Name && one.Text != person.Name).Select(one => Plain(one.Text)).Distinct().ToList();
            if (earlier.Count > 0) rows.Add(new Row(_loc.T("BeaverKit.EarlierNames", string.Join(", ", earlier))));
            Add("Parents", Family.Parents(person));
            Add("Carers", Family.Carers(person));
            Add("Siblings", Family.Siblings(person));
            Add("PodMates", Family.PodMates(person));
            Add("Children", Family.Children(person));
            Add("Raised", Family.Raised(person));

            void Add(string key, IReadOnlyList<Person> people)
            {
                if (people.Count == 0) return;
                rows.Add(new Row(_loc.T("BeaverKit." + key), people.OrderBy(one => one.DiedDay > 0).ThenByDescending(one => one.BornDay).Take(MostNames).ToList(), Math.Max(0, people.Count - MostNames)));
            }
        }

        /// <summary>The building's name in the player's language. Null when its mod is gone.</summary>
        private string NameOf(string template) =>
            template != null && _templates.TryGetTemplate(template, out var found) && found.GetSpec<LabeledEntitySpec>() is { } label ? _loc.T(label.DisplayNameLocKey) : null;

        private VisualElement Draw(Row row)
        {
            var line = new VisualElement { style = { flexDirection = FlexDirection.Row, flexWrap = Wrap.Wrap } };
            line.Add(Text(row.Text));
            for (var i = 0; i < row.People.Count; i++)
            {
                var person = row.People[i];
                var comma = i + 1 < row.People.Count || row.More > 0 ? "," : "";
                if (person.DiedDay > 0)
                {
                    line.Add(Text(_loc.T("BeaverKit.Dead", Plain(person.Name), person.DiedDay.ToString()) + comma));
                    continue;
                }

                var name = Text($"<u>{Plain(person.Name)}</u>{comma}");
                name.RegisterCallback<ClickEvent>(_ =>
                {
                    if (_town.Find(person.Id) is { } beaver) _selection.SelectAndFocusOn(beaver);
                });
                line.Add(name);
            }

            if (row.More > 0) line.Add(Text(_loc.T("BeaverKit.More", row.More.ToString())));
            return line;
        }

        /// <summary>The player can give any name, also one with signs that the text would take as an order.</summary>
        private static string Plain(string name) => name.Replace("<", "‹").Replace(">", "›");

        private static Label Text(string text)
        {
            var label = new Label(text) { style = { whiteSpace = WhiteSpace.Normal, marginRight = 4 } };
            label.AddToClassList("entity-panel__text");
            return label;
        }

        private sealed class Row
        {
            internal readonly string Text;
            internal readonly IReadOnlyList<Person> People;
            internal readonly int More;

            internal Row(string text, IReadOnlyList<Person> people = null, int more = 0)
            {
                Text = text;
                People = people ?? new Person[0];
                More = more;
            }

            public override string ToString() => Text + string.Join(",", People.Select(person => person.Name + person.DiedDay)) + More;
        }
    }
}
