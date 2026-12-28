using System.Collections.Generic;
using System.Linq;

namespace BeaverKit
{
    /// <summary>What stays written about one beaver, also after its death. Days are the game's day numbers, and 0 means not yet, or unknown.</summary>
    public sealed class Person
    {
        private const int Fields = 10;
        // Written like a memory that is kept, so that an older Package Beaver carries them along unread.
        private const string PodKey = "BeaverKit.Pod", DeathKey = "BeaverKit.DiedOf", StoryKey = "BeaverKit.Story";

        /// <summary>The same from kit to adult. Family and Memory use it.</summary>
        public string Id { get; internal set; }

        public string Name { get; internal set; } = "";

        /// <summary>One of the words in Family, or the word of the mod that brought it.</summary>
        public string Origin { get; internal set; } = "";

        /// <summary>The template name of the home or pod it was born in, such as "Lodge.Folktails", or empty.</summary>
        public string BirthPlace { get; internal set; } = "";

        public int BornDay { get; internal set; }

        public int GrewUpDay { get; internal set; }

        public int DiedDay { get; internal set; }

        public bool DiedAway { get; internal set; }

        /// <summary>One of the words in Death, or the id of the need that it died of, such as "Hunger". Empty while it lives, and when nobody knows.</summary>
        public string DiedOf { get; internal set; } = "";

        /// <summary>Two ids for a beaver born in a home. Empty for pods, founders and newcomers.</summary>
        public IReadOnlyList<string> Parents { get; internal set; } = new string[0];

        /// <summary>For a beaver from a pod: who brought its food.</summary>
        public IReadOnlyList<string> Carers { get; internal set; } = new string[0];

        /// <summary>
        /// Names, homes, jobs and districts, oldest first, at most 24. Of each kind at most one a day, and its first name. Who died long ago has none any more.
        /// </summary>
        public IReadOnlyList<LifeEvent> Story => Life.Events;

        internal LifeStory Life { get; } = new LifeStory();

        /// <summary>The number of the pod it came from, or empty.</summary>
        internal string Pod { get; set; } = "";

        internal Dictionary<string, string> Kept { get; } = new Dictionary<string, string>();

        internal string ToText()
        {
            var parts = new List<string>
            {
                Id, Name, Origin, BirthPlace, Lines.Number(BornDay), Lines.Number(GrewUpDay), Lines.Number(DiedDay), DiedAway ? "1" : "0",
                string.Join(",", Parents), string.Join(",", Carers)
            };
            Add(PodKey, Pod);
            Add(DeathKey, DiedOf);
            Add(StoryKey, Life.Events.Count == 0 ? "" : Life.ToText());
            foreach (var kept in Kept) Add(kept.Key, kept.Value);

            return Lines.Join(parts.ToArray());

            void Add(string key, string text)
            {
                if (text == "") return;
                parts.Add(key);
                parts.Add(text);
            }
        }

        /// <summary>Null when the text can't be read.</summary>
        internal static Person Read(string text)
        {
            var parts = Lines.Split(text);
            if (parts.Count < Fields || parts[0] == "") return null;
            var person = new Person
            {
                Id = parts[0], Name = parts[1], Origin = parts[2], BirthPlace = parts[3], BornDay = (int)Lines.Number(parts[4]), GrewUpDay = (int)Lines.Number(parts[5]),
                DiedDay = (int)Lines.Number(parts[6]), DiedAway = parts[7] == "1", Parents = Ids(parts[8]), Carers = Ids(parts[9])
            };
            for (var i = Fields; i + 1 < parts.Count; i += 2)
            {
                switch (parts[i])
                {
                    case PodKey: person.Pod = parts[i + 1]; break;
                    case DeathKey: person.DiedOf = parts[i + 1]; break;
                    case StoryKey: person.Life.Read(parts[i + 1]); break;
                    default: person.Kept[parts[i]] = parts[i + 1]; break;
                }
            }

            return person;
        }

        private static string[] Ids(string text) => text.Split(',').Where(id => id != "").ToArray();
    }
}
