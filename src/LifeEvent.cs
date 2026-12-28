using System.Collections.Generic;
using System.Linq;

namespace BeaverKit
{
    /// <summary>One line of a beaver's life story. Birth, growing up and death are in Person itself.</summary>
    public sealed class LifeEvent
    {
        // Kinds.
        public const string Name = "Name";
        public const string Home = "Home";
        public const string Job = "Job";
        public const string District = "District";

        private const int Fields = 4;

        /// <summary>The game's day number. 0 when it was so before Package Beaver came to the town.</summary>
        public int Day { get; internal set; }

        /// <summary>One of the kinds above.</summary>
        public string Kind { get; internal set; }

        /// <summary>From that day on: its name, the template name of its home or workplace, or the name of its district. Empty when it lost it.</summary>
        public string Text { get; internal set; } = "";

        /// <summary>The start of the building's number, so that a move between two homes of the same kind is seen.</summary>
        internal string Place = "";

        internal string ToText() => Lines.Join(Lines.Number(Day), Kind, Text, Place);

        /// <summary>Null when the text can't be read.</summary>
        internal static LifeEvent Read(string text)
        {
            var parts = Lines.Split(text);
            return parts.Count < Fields || parts[1] == "" ? null : new LifeEvent { Day = (int)Lines.Number(parts[0]), Kind = parts[1], Text = parts[2], Place = parts[3] };
        }
    }

    /// <summary>Keeps the lines of one beaver few: one for each kind and day, none that says the same again, and the oldest go first.</summary>
    internal sealed class LifeStory
    {
        internal const int Most = 24;

        private readonly List<LifeEvent> _events = new List<LifeEvent>();

        internal IReadOnlyList<LifeEvent> Events => _events;

        /// <summary>False when nothing new was written down.</summary>
        internal bool Note(string kind, string text, string place, int day)
        {
            var last = _events.FindLastIndex(one => one.Kind == kind);
            // Out of one home and into the next on the same day is one move. Only the name it was born with always stays.
            var isBirthName = kind == LifeEvent.Name && last == _events.FindIndex(one => one.Kind == kind);
            if (last >= 0 && !isBirthName && _events[last].Day == day && _events[last].Text != text)
            {
                _events.RemoveAt(last);
                last = _events.FindLastIndex(one => one.Kind == kind);
            }

            if (last < 0 ? text == "" : _events[last].Text == text && _events[last].Place == place) return false;
            _events.Add(new LifeEvent { Day = day, Kind = kind, Text = text, Place = place });
            // Names are few, and they are what players ask for.
            if (_events.Count > Most) _events.RemoveAt(System.Math.Max(0, _events.FindIndex(one => one.Kind != LifeEvent.Name)));
            return true;
        }

        internal void Forget() => _events.Clear();

        internal string ToText() => Lines.Join(_events.Select(one => one.ToText()).ToArray());

        internal void Read(string text) => _events.AddRange(Lines.Split(text).Select(LifeEvent.Read).Where(one => one != null));
    }
}
