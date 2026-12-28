using System;
using System.Collections.Generic;
using System.Linq;
using Timberborn.BaseComponentSystem;

namespace BeaverKit
{
    /// <summary>
    /// Who is whose parent, and where everybody came from. The game keeps none of this, so it starts when Package Beaver is first there. Beavers only, no
    /// bots. With Family switched off by the player nobody new is written down, and Of returns null for them.
    /// </summary>
    public static class Family
    {
        // Origins.
        public const string Home = "Home";
        public const string Pod = "Pod";
        public const string Founder = "Founder";
        public const string Newcomer = "Newcomer";
        /// <summary>It was in the town before Package Beaver was.</summary>
        public const string Earlier = "Earlier";

        internal static string NewcomersFrom;

        /// <summary>Everybody in the book, dead ones too.</summary>
        public static IReadOnlyCollection<Person> Everybody => Town.Current?.Book.People ?? new Person[0];

        /// <summary>Works while a newborn is being made too: its parents are known before it has a home.</summary>
        public static Person Of(BaseComponent beaver) => KitBeaver.Of(beaver)?.Person;

        /// <summary>One of the origins above, or the word that a mod gave to Newcomers. Null for a bot. Without the family book it is known for those who came since the town was opened, and null for the others.</summary>
        public static string OriginOf(BaseComponent beaver) => KitBeaver.Of(beaver)?.Origin;

        public static Person Find(string id) => Town.Current?.Book.Find(id);

        /// <summary>The living beaver with this id, or null.</summary>
        public static BaseComponent Living(string id) => Town.Current?.Find(id) is { Alive: true } beaver ? beaver : null;

        /// <summary>None for pods, founders and newcomers.</summary>
        public static IReadOnlyList<Person> Parents(Person of) => Ask(of, book => book.Known(of.Parents));

        /// <summary>Who fed the pod that this beaver came from.</summary>
        public static IReadOnlyList<Person> Carers(Person of) => Ask(of, book => book.Known(of.Carers));

        public static IReadOnlyList<Person> Children(Person of) => Ask(of, book => book.ChildrenOf(of.Id));

        /// <summary>The beavers from pods that this one fed.</summary>
        public static IReadOnlyList<Person> Raised(Person of) => Ask(of, book => book.RaisedBy(of.Id));

        /// <summary>With at least one parent in common.</summary>
        public static IReadOnlyList<Person> Siblings(Person of) => Ask(of, book => book.SiblingsOf(of));

        /// <summary>Those who came out of the same breeding pod, oldest first. They have no parents, so this is the closest that Iron Teeth have to brothers and sisters.</summary>
        public static IReadOnlyList<Person> PodMates(Person of) => Ask(of, book => book.PodMatesOf(of));

        /// <summary>The template name of the building that made this bot, or null for a beaver and for a bot from before Package Beaver.</summary>
        public static string MakerOf(BaseComponent bot) => KitBeaver.Of(bot)?.Maker;

        /// <summary>Parents first, then grandparents, and so on for this many generations.</summary>
        public static IReadOnlyList<Person> Ancestors(Person of, int generations = 3) => Walk(of, generations, Parents);

        public static IReadOnlyList<Person> Descendants(Person of, int generations = 3) => Walk(of, generations, Children);

        /// <summary>1 for founders, newcomers and beavers from pods, and one more than the older parent line for the others.</summary>
        public static int Generation(Person of)
        {
            var generation = 1;
            var line = Parents(of);
            // A book is never deeper than its people, so a damaged one can't keep us here.
            for (; line.Count > 0 && generation <= Everybody.Count; generation++) line = line.SelectMany(Parents).Distinct().ToList();
            return generation;
        }

        /// <summary>
        /// What `other` is to `person`: "Parent", "Child", "Sibling", "Grandparent", "Grandchild", "AuntOrUncle", "NieceOrNephew", "Cousin", "Partner"
        /// (they have a child together), "PodMate", or null.
        /// </summary>
        public static string Relation(Person person, Person other)
        {
            if (person == null || other == null || person == other) return null;
            if (person.Parents.Contains(other.Id)) return "Parent";
            if (other.Parents.Contains(person.Id)) return "Child";
            if (person.Parents.Any(other.Parents.Contains)) return "Sibling";
            if (Children(person).Any(child => child.Parents.Contains(other.Id))) return "Partner";
            if (Parents(person).Any(parent => parent.Parents.Contains(other.Id))) return "Grandparent";
            if (Parents(other).Any(parent => parent.Parents.Contains(person.Id))) return "Grandchild";
            if (Parents(person).Any(parent => parent.Parents.Any(other.Parents.Contains))) return "AuntOrUncle";
            if (Parents(other).Any(parent => parent.Parents.Any(person.Parents.Contains))) return "NieceOrNephew";
            return Parents(person).Any(mine => Parents(other).Any(theirs => mine.Parents.Any(theirs.Parents.Contains))) ? "Cousin"
                : person.Pod != "" && person.Pod == other.Pod ? "PodMate" : null;
        }

        /// <summary>Beavers that you make inside `make` get your word as their origin, such as "MyMod.River".</summary>
        public static void Newcomers(string origin, Action make)
        {
            var before = NewcomersFrom;
            NewcomersFrom = origin;
            try
            {
                make();
            }
            finally
            {
                NewcomersFrom = before;
            }
        }

        internal static void Clear() => NewcomersFrom = null;

        private static IReadOnlyList<Person> Ask(Person of, Func<FamilyBook, IReadOnlyList<Person>> question) =>
            of == null || Town.Current == null ? new Person[0] : question(Town.Current.Book);

        private static IReadOnlyList<Person> Walk(Person of, int generations, Func<Person, IReadOnlyList<Person>> next)
        {
            var found = new List<Person>();
            var seen = new HashSet<Person> { of };
            var line = next(of);
            for (var i = 0; i < generations && line.Count > 0; i++)
            {
                var added = line.Where(seen.Add).ToList();
                found.AddRange(added);
                line = added.SelectMany(next).ToList();
            }

            return found;
        }
    }
}
