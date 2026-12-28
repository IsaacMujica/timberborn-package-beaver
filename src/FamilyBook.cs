using System;
using System.Collections.Generic;
using System.Linq;
using Timberborn.Persistence;
using Timberborn.SingletonSystem;
using Timberborn.WorldPersistence;

namespace BeaverKit
{
    /// <summary>Everybody who has lived in this town. Something is written only when a beaver appears, grows up, gets a new name or dies.</summary>
    public sealed class FamilyBook : ISaveableSingleton, ILoadableSingleton
    {
        /// <summary>About 200 bytes each in the save. The ones who died first go first.</summary>
        internal const int MostDead = 5000;
        /// <summary>The life story of the others who died goes, up to 1 KB each. Their family stays.</summary>
        internal const int MostStories = 500;

        private static readonly SingletonKey SaveKey = new SingletonKey("BeaverKit.Family");
        private static readonly ListKey<string> PeopleKey = new ListKey<string>("People");
        private static readonly IReadOnlyList<Person> Nobody = new Person[0];

        private readonly ISingletonLoader _loader;
        private readonly Dictionary<string, Person> _people = new Dictionary<string, Person>();
        private readonly Dictionary<string, List<Person>> _children = new Dictionary<string, List<Person>>();
        private readonly Dictionary<string, List<Person>> _raised = new Dictionary<string, List<Person>>();
        private readonly Dictionary<string, List<Person>> _pods = new Dictionary<string, List<Person>>();

        public FamilyBook(ISingletonLoader loader) => _loader = loader;

        internal IReadOnlyCollection<Person> People => _people.Values;

        public void Load()
        {
            if (!_loader.TryGetSingleton(SaveKey, out var loader)) return;
            var unreadable = 0;
            foreach (var text in loader.Get(PeopleKey))
            {
                var person = Person.Read(text);
                if (person != null) Add(person);
                else unreadable++;
            }

            if (unreadable > 0) Log.Problem($"family book: {unreadable} of {_people.Count + unreadable} entries can't be read");
        }

        public void Save(ISingletonSaver singletonSaver)
        {
            if (_people.Count == 0) return;
            Shorten(MostDead, MostStories);
            singletonSaver.GetSingleton(SaveKey).Set(PeopleKey, _people.Values.Select(person => person.ToText()).ToList());
        }

        internal void Shorten(int most, int stories)
        {
            var dead = _people.Values.Where(person => person.DiedDay > 0).OrderBy(person => person.DiedDay).ToList();
            foreach (var person in dead.Take(Math.Max(0, dead.Count - stories))) person.Life.Forget();
            foreach (var person in dead.Take(Math.Max(0, dead.Count - most)))
            {
                _people.Remove(person.Id);
                foreach (var id in person.Parents) if (_children.TryGetValue(id, out var children)) children.Remove(person);
                foreach (var id in person.Carers) if (_raised.TryGetValue(id, out var raised)) raised.Remove(person);
                if (_pods.TryGetValue(person.Pod, out var pod)) pod.Remove(person);
            }
        }

        internal void Add(Person person)
        {
            _people[person.Id] = person;
            foreach (var id in person.Parents) Under(_children, id).Add(person);
            foreach (var id in person.Carers) Under(_raised, id).Add(person);
            if (person.Pod != "") Under(_pods, person.Pod).Add(person);
        }

        internal Person Find(string id) => id != null && _people.TryGetValue(id, out var person) ? person : null;

        internal IReadOnlyList<Person> Known(IEnumerable<string> ids) => ids.Select(Find).Where(person => person != null).ToList();

        internal IReadOnlyList<Person> ChildrenOf(string id) => _children.TryGetValue(id, out var children) ? children : Nobody;

        internal IReadOnlyList<Person> RaisedBy(string id) => _raised.TryGetValue(id, out var raised) ? raised : Nobody;

        /// <summary>At least one parent in common, oldest first.</summary>
        internal IReadOnlyList<Person> SiblingsOf(Person person) =>
            person.Parents.SelectMany(ChildrenOf).Where(other => other != person).Distinct().OrderBy(other => other.BornDay).ToList();

        internal IReadOnlyList<Person> PodMatesOf(Person person) =>
            _pods.TryGetValue(person.Pod, out var pod) ? pod.Where(other => other != person).OrderBy(other => other.BornDay).ToList() : Nobody;

        private static List<Person> Under(Dictionary<string, List<Person>> where, string id)
        {
            if (!where.TryGetValue(id, out var people)) where[id] = people = new List<Person>();
            return people;
        }
    }
}
