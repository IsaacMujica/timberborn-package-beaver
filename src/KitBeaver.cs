using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Timberborn.BaseComponentSystem;
using Timberborn.Beavers;
using Timberborn.BonusSystem;
using Timberborn.Bots;
using Timberborn.Characters;
using Timberborn.DwellingSystem;
using Timberborn.EntityNaming;
using Timberborn.EntitySystem;
using Timberborn.GameDistricts;
using Timberborn.MortalComponents;
using Timberborn.MortalSystem;
using Timberborn.NeedSpecs;
using Timberborn.NeedSystem;
using Timberborn.Persistence;
using Timberborn.TemplateSystem;
using Timberborn.Wellbeing;
using Timberborn.WorkSystem;
using Timberborn.WorldPersistence;

namespace BeaverKit
{
    /// <summary>
    /// What Package Beaver knows about one beaver or bot. Saved: memories, home, and where it is when it is away. Not saved: bonuses, work and needs,
    /// because the mod that set them sets them again when the beaver appears. So nothing stays behind when that mod is gone.
    /// </summary>
    public sealed class KitBeaver : BaseComponent, IAwakableComponent, IPostInitializableEntity, IDeletableEntity, IPersistentEntity, IChildhoodInfluenced, IDeadNeededComponent, IEntityNamer
    {
        private static readonly ComponentKey SaveKey = new ComponentKey("BeaverKit.Beaver");
        private static readonly ListKey<string> MemoriesKey = new ListKey<string>("Memories");
        private static readonly PropertyKey<string> HomeKey = new PropertyKey<string>("Home");
        private static readonly PropertyKey<string> AwayKey = new PropertyKey<string>("Away");
        private static readonly PropertyKey<string> BodyKey = new PropertyKey<string>("Body");
        private static readonly PropertyKey<string> MakerKey = new PropertyKey<string>("Maker");
        private static readonly PropertyKey<string> KindKey = new PropertyKey<string>("Kind");
        private static readonly AccessTools.FieldRef<Mortal, float> BodyGoesOn = AccessTools.FieldRefAccess<Mortal, float>("_bodyDisappearanceDay");
        private static readonly AccessTools.FieldRef<Mortal, string> DeathMessage = AccessTools.FieldRefAccess<Mortal, string>("_deathMessage");
        private static readonly AccessTools.FieldRef<Mortal, bool> DiedTragically = AccessTools.FieldRefAccess<Mortal, bool>("_dieTragically");
        private static readonly Action<WellbeingTracker> CountWellbeing = AccessTools.MethodDelegate<Action<WellbeingTracker>>(AccessTools.Method(typeof(WellbeingTracker), "UpdateWellbeing"));

        private readonly Town _town;
        private readonly Dictionary<(string Key, string Bonus), float> _added = new Dictionary<(string, string), float>();
        private readonly Dictionary<(string Key, string Bonus), float> _scaled = new Dictionary<(string, string), float>();
        private readonly Dictionary<string, float> _applied = new Dictionary<string, float>();
        private readonly Dictionary<string, HashSet<string>> _needsOff = new Dictionary<string, HashSet<string>>();
        private readonly HashSet<Rule> _rules = new HashSet<Rule>();
        private Character _character;
        private Worker _worker;
        private Dweller _dweller;
        private bool _kit;
        private bool _bot;
        private bool _fromSave;
        private bool _ready;
        // Not saved on purpose: a body in a loaded town is told once more, with AlreadyDead, for mods that care for bodies. The game itself reports only the death of the living.
        private bool _deathTold;
        private bool _changingBonus;
        private bool _listensToBonuses;
        private KitBeaver _was;
        private string _origin;
        private bool _grewUp;
        private string _homeId = "";
        private string _toldHome = "";

        public KitBeaver(Town town) => _town = town;

        internal Dictionary<string, string> Memories { get; } = new Dictionary<string, string>();

        internal HashSet<string> Refusals { get; } = new HashSet<string>();

        internal Dictionary<string, bool> Hours { get; } = new Dictionary<string, bool>();

        internal Dictionary<string, float> Shares { get; } = new Dictionary<string, float>();

        internal Dictionary<string, float> InjuryChances { get; } = new Dictionary<string, float>();

        /// <summary>The same for a kit and the adult it becomes.</summary>
        internal string Id { get; private set; }

        internal bool IsKit => _kit;

        internal bool IsBot => _bot;

        internal double HomeSince { get; private set; }

        /// <summary>The building that made this bot.</summary>
        internal string Maker { get; private set; }

        // As it is saved, also while the mod of that kind is missing.
        private string _kind;
        private bool _kindKnown;

        /// <summary>The kind of a bot. Null for the game's own and for one whose mod is missing.</summary>
        internal string Kind
        {
            get
            {
                if (!_bot) return null;
                if (!_kindKnown)
                {
                    // The name and the look of a new bot ask for it before anything else is ready.
                    _kindKnown = true;
                    if (!_fromSave)
                    {
                        FindId();
                        _kind = BotKind.Choose(_town.Kinds.All, Births.BotMaker, Births.BotRecipe, LookRules.Roll(Id, "BeaverKit.Kind"))?.Id;
                    }
                }

                return _town.Kinds.Find(_kind)?.Id;
            }
        }

        internal string AwayOwner { get; private set; }

        internal string AwayPlace { get; private set; }

        internal string BodyHolder { get; private set; }

        internal string PlacedBy { get; set; }

        internal DeathPlace? ChosenDeathPlace { get; set; }

        internal bool Alive => _character.Alive;

        internal Person Person => _bot ? null : _town.Book.Find(Id) ?? WriteDown();

        internal static KitBeaver Of(BaseComponent beaver)
        {
            if (Town.Current == null || !beaver) return null;
            var kit = beaver.GetComponent<KitBeaver>();
            return kit ? kit : null;
        }

        public void Awake()
        {
            _character = GetComponent<Character>();
            _worker = GetComponent<Worker>();
            _dweller = GetComponent<Dweller>();
            _kit = GetComponent<Child>();
            _bot = HasComponent<BotSpec>();
        }

        /// <summary>The game makes a new beaver when a kit grows up, and calls this before anything else runs in it.</summary>
        public void InfluenceByChildhood(Character child)
        {
            var before = child.GetComponent<KitBeaver>();
            if (!before) return;
            _was = before;
            before._grewUp = true;
            Id = before.Id;
            _homeId = before._homeId;
            HomeSince = before.HomeSince;
            foreach (var memory in before.Memories)
            {
                // Another mod may have set something on the new beaver already; that is newer.
                if (!Memories.ContainsKey(memory.Key)) Memories.Add(memory.Key, memory.Value);
            }
        }

        public void PostInitializeEntity()
        {
            try
            {
                Appear();
            }
            catch (Exception error)
            {
                // Nothing here may stop a town from loading.
                Log.Problem($"{Name} is left as the game made it: {error}");
            }
        }

        private void Appear()
        {
            FindId();
            _ready = true;
            _origin = FindOrigin();
            if (_bot && !_fromSave) Maker = Births.BotMaker;
            if (_was)
            {
                foreach (var memory in Memory.GrowUps) memory.Apply(_was, this);
                _town.Leave(_was);
            }

            _town.Join(this);
            if (!_character.Alive)
            {
                // A body whose time is over goes in the next moment, so nobody should start to care for it.
                if (BodyHoursLeft > 0f) TellDeath(true, true);
                return;
            }

            GetComponent<NamedEntity>().EntityNameChanged += (_, _) => OnRenamed();
            if (_worker)
            {
                _worker.GotEmployed += (_, _) => OnJob();
                _worker.GotUnemployed += (_, _) => OnJob();
            }

            if (_dweller)
            {
                // In a town from before Package Beaver nobody knows the day.
                NoteHome(_fromSave ? 0 : _town.Now);
                _toldHome = HasHome ? _homeId : "";
                _dweller.RelationsChanged += (_, _) => OnHome();
            }

            var wellbeing = GetComponent<WellbeingTracker>();
            if (wellbeing) wellbeing.WellbeingChanged += (_, _) => Needs.TellWellbeing(this);
            var person = Person;
            if (person != null)
            {
                // Somebody may have asked for it before the game gave the newborn a name.
                person.Name = _character.FirstName ?? "";
                if (_was) person.GrewUpDay = _town.Clock.DayNumber;
                if (HasHome) NoteStory(LifeEvent.Home, _dweller.Home);
                if (_worker && _worker.Workplace) NoteStory(LifeEvent.Job, _worker.Workplace);
                var citizen = GetComponent<Citizen>();
                if (citizen && citizen.HasAssignedDistrict) NoteStory(LifeEvent.District, citizen.AssignedDistrict);
                if (citizen) citizen.ChangedAssignedDistrict += (_, _) => NoteStory(LifeEvent.District, citizen.AssignedDistrict);
            }

            _town.Habits.Install(this);
            CheckKind();
            CheckRules();
            Life.TellAppeared(this);
            if (_was) Life.TellGrewUp(_was, this);
            else if (!_fromSave) Life.TellBorn(this);
            _was = null;
        }

        private void FindId()
        {
            if (Id != null) return;
            var looks = GetComponent<BeaverLooks>();
            Id = looks ? looks.Seed : GetComponent<EntityComponent>().EntityId.ToString("N");
        }

        /// <summary>From the family book. Without one it is known for those who came since the town was opened.</summary>
        internal string Origin => IsBot ? null : Person?.Origin ?? _origin ?? Births.Current?.Origin;

        private string FindOrigin()
        {
            if (_was) return _was._origin;
            if (_fromSave) return null;
            return Births.Current?.Origin ?? Family.NewcomersFrom ?? (_town.Clock.DayNumber <= 1 ? Family.Founder : Family.Newcomer);
        }

        /// <summary>The first time that somebody asks. While the game makes a newborn, its parents are known here already.</summary>
        private Person WriteDown()
        {
            // Before it is ready, a grown-up may not know yet which kit it was. A newborn is sure.
            if (!KitSettings.Family || !_ready && Births.Current == null) return null;
            FindId();
            var person = new Person
            {
                Id = Id, Name = _character.FirstName ?? "", BornDay = _character.DayOfBirth,
                Origin = _origin ?? Family.Earlier
            };
            Births.Current?.WriteTo(person);
            _town.Book.Add(person);
            return person;
        }

        public void DeleteEntity()
        {
            if (!_ready) return;
            _ready = false;
            _town.Leave(this);
            Work.Hours.Remove(this);
            if (_deathTold) Life.TellBodyGone(this);
        }

        private void OnRenamed()
        {
            var person = Person;
            if (person != null && person.Name != _character.FirstName)
            {
                // The first line is the name it was born with.
                if (person.Story.All(one => one.Kind != LifeEvent.Name)) person.Life.Note(LifeEvent.Name, person.Name, "", person.BornDay);
                person.Life.Note(LifeEvent.Name, _character.FirstName ?? "", "", Today);
                person.Name = _character.FirstName ?? "";
            }

            CheckRules();
        }

        private void OnJob()
        {
            // The dead lose their job and home too, and that is told as a death.
            if (!Alive) return;
            NoteStory(LifeEvent.Job, _worker.Workplace);
            CheckRules();
            Life.TellChangedJob(this);
        }

        // Life story

        /// <summary>0 for what was already so when the town was loaded.</summary>
        private int Today => _fromSave && !_town.Started ? 0 : _town.Clock.DayNumber;

        /// <summary>The start of a building's number. Two that share it are as rare as one in four thousand million.</summary>
        internal static string NumberOf(BaseComponent building) => building.GetComponent<EntityComponent>().EntityId.ToString("N").Substring(0, 8);

        private void NoteStory(string kind, BaseComponent place)
        {
            // A kit that has grown up leaves its home, and so do the dead. The first goes on as the adult.
            if (!Alive || _deathTold || _grewUp || !_ready || !place && !_town.Started) return;
            var person = Person;
            if (person == null) return;
            if (!place) person.Life.Note(kind, "", "", Today);
            else person.Life.Note(kind, place is DistrictCenter district ? district.DistrictName ?? "" : place.GetComponent<TemplateSpec>().TemplateName, NumberOf(place), Today);
        }

        internal void OnSettings()
        {
            foreach (var bonus in _applied.Keys.ToList()) Settle(bonus);
            CheckRules();
        }

        // Memory

        internal bool Remember(string key, string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                if (!Memories.Remove(key)) return false;
            }
            else
            {
                Memories[key] = text;
            }

            if (_ready) _town.Remember(this, key, Memories.ContainsKey(key));
            return true;
        }

        // Home

        private void OnHome()
        {
            if (!Alive) return;
            NoteHome(_town.Now);
            NoteStory(LifeEvent.Home, _dweller.Home);
            var now = _dweller.HasHome ? _homeId : "";
            if (now == _toldHome) return;
            _toldHome = now;
            Life.TellChangedHome(this);
        }

        /// <summary>The day counts on when a kit grows up and stays, or when the game puts it back in the same home.</summary>
        private void NoteHome(double since)
        {
            if (!_dweller.HasHome) return;
            var id = _dweller.Home.GetComponent<EntityComponent>().EntityId.ToString("N");
            if (id == _homeId) return;
            HomeSince = since;
            _homeId = id;
        }

        internal void SetHomeSince(double day) => HomeSince = day;

        internal bool HasHome => _dweller && _dweller.HasHome;

        // Bonuses

        internal bool SetBonus(Dictionary<(string, string), float> where, string key, string bonus, float value, float usual)
        {
            if (!_town.BonusIds.Contains(bonus) || float.IsNaN(value) || float.IsInfinity(value)) return false;
            if (value == usual) where.Remove((key, bonus));
            else where[(key, bonus)] = value;
            if (!_applied.ContainsKey(bonus)) _applied[bonus] = 0;
            Settle(bonus);
            return true;
        }

        internal bool AddBonus(string key, string bonus, float delta) => SetBonus(_added, key, bonus, delta, 0f);

        internal bool ScaleBonus(string key, string bonus, float factor) => factor >= 0f && SetBonus(_scaled, key, bonus, factor, 1f);

        /// <summary>Works out what all mods together want, and changes the game's bonus by the difference only.</summary>
        private void Settle(string bonus)
        {
            var manager = GetComponent<BonusManager>();
            if (_changingBonus || !manager) return;
            var on = KitSettings.Bonuses;
            var added = on ? _added.Where(one => one.Key.Bonus == bonus).Sum(one => one.Value) : 0f;
            var scale = on ? _scaled.Where(one => one.Key.Bonus == bonus).Aggregate(1f, (total, one) => total * one.Value) : 1f;
            if (scale != 1f && !_listensToBonuses)
            {
                _listensToBonuses = true;
                manager.BonusValueChanged += (_, change) =>
                {
                    if (!_changingBonus && _scaled.Keys.Any(one => one.Bonus == change.BonusId)) Settle(change.BonusId);
                };
            }

            // A scale needs the value before the game keeps it between its limits.
            var others = scale == 1f ? 0f : RawBonus.Of(manager, bonus) - _applied[bonus];
            var wanted = BonusMath.Ours(others, added, scale);
            var change = wanted - _applied[bonus];
            if (Math.Abs(change) < 1e-6f) return;
            _changingBonus = true;
            try
            {
                manager.AddBonus(bonus, change);
                _applied[bonus] = wanted;
            }
            finally
            {
                _changingBonus = false;
            }
        }

        // Needs

        internal bool SwitchNeed(string key, string need, bool on)
        {
            var needs = GetComponent<NeedManager>();
            if (!needs || !needs.HasNeed(need)) return false;
            if (!_needsOff.TryGetValue(need, out var keys)) _needsOff[need] = keys = new HashSet<string>();
            var wasOff = keys.Count > 0;
            if (on) keys.Remove(key);
            else keys.Add(key);
            if (wasOff == keys.Count > 0) return true;
            if (keys.Count > 0) needs.DisableNeed(need);
            else needs.EnableNeed(need);
            var wellbeing = GetComponent<WellbeingTracker>();
            if (wellbeing) CountWellbeing(wellbeing);
            return true;
        }

        // Rules from files

        /// <summary>For the lines about who in a file.</summary>
        internal Who Who => new Who(Id, _character.FirstName, _worker && _worker.Workplace ? _worker.Workplace.GetComponent<TemplateSpec>().TemplateName : null, _kit, _bot, Kind);

        /// <summary>Needs that only some kinds of bots have rest in all other bots.</summary>
        private void CheckKind()
        {
            if (!_bot) return;
            var kind = Kind;
            foreach (var need in _town.Kinds.All.SelectMany(one => one.OwnNeeds).Distinct()) SwitchNeed("BeaverKit.Kinds", need, _town.Kinds.Find(kind)?.OwnNeeds.Contains(need) == true);
        }

        internal bool SetKind(string kind)
        {
            if (!_ready || !Alive) return false;
            (_kind, _kindKnown) = (kind, true);
            CheckKind();
            CheckRules();
            GetComponent<BeaverLooks>().Show();
            return true;
        }

        // The game asks for a name only once, when a bot is new. Below zero it asks the next one.
        public int EntityNamerPriority => _bot && _town.Kinds.Find(Kind)?.NameLocKey != null ? 20 : -1;

        /// <summary>With the number that the game would have given, so its own row of numbers has no gap.</summary>
        public string GenerateEntityName()
        {
            var own = GetComponent<NumberedEntityNamer>().GenerateEntityName();
            return _town.Kinds.Find(Kind)?.NameLocKey is { } key ? _town.Text(key, BotKind.NumberIn(own)) : own;
        }

        internal bool Follows(Rule rule) => _rules.Contains(rule);

        private void CheckRules()
        {
            if (_town.Rules.Count == 0 || !_ready) return;
            var who = Who;
            foreach (var rule in _town.Rules)
            {
                var follows = KitSettings.Bonuses && rule.Takes(who);
                if (follows ? !_rules.Add(rule) : !_rules.Remove(rule)) continue;
                rule.Apply(this, follows);
            }
        }

        // Away

        internal bool GoAway(string owner, BaseComponent place)
        {
            if (!Alive || AwayOwner != null && AwayOwner != owner) return false;
            AwayOwner = owner;
            AwayPlace = place ? place.GetComponent<EntityComponent>()?.EntityId.ToString("N") : null;
            return true;
        }

        internal void ComeBack()
        {
            if (AwayOwner == null) return;
            AwayOwner = null;
            AwayPlace = null;
            Life.TellCameBack(this);
        }

        /// <summary>After loading: the mod or the building that it was away with may be gone.</summary>
        internal void CheckAway()
        {
            if (AwayOwner == null) return;
            var gone = AwayPlace != null && (!Guid.TryParse(AwayPlace, out var id) || !_town.Entities.GetEntity(id));
            if (gone || !Life.AwayOwners.Contains(AwayOwner)) ComeBack();
        }

        // Death

        internal void TellDeath(bool hasBody, bool already = false, string sentence = null)
        {
            // A kit that grows up is taken away by the game too, but it doesn't die.
            if (_deathTold || _grewUp || !_ready) return;
            _deathTold = true;
            var mortal = GetComponent<Mortal>();
            var oldAge = mortal && hasBody && !mortal.ShouldDiePublicly;
            var cause = CauseOfDeath(mortal, hasBody, oldAge);
            var person = Person;
            if (person != null && person.DiedDay == 0)
            {
                person.Name = _character.FirstName;
                person.DiedDay = _town.Clock.DayNumber;
                person.DiedAway = AwayOwner != null || !hasBody;
                person.DiedOf = cause;
                foreach (var key in Memory.KeptKeys)
                {
                    if (Memories.TryGetValue(key, out var text)) person.Kept[key] = text;
                }
            }

            Life.TellDied(new Death(this, person, _character, sentence ?? (mortal ? DeathMessage(mortal) : null), oldAge, hasBody, already, cause));
            AwayOwner = null;
            AwayPlace = null;
        }

        /// <summary>The game only writes a sentence. A need that kills is still at its lowest at this moment.</summary>
        private string CauseOfDeath(Mortal mortal, bool hasBody, bool oldAge)
        {
            if (oldAge) return Death.OfAge;
            if (!hasBody || !mortal) return AwayOwner != null ? Death.Away : "";
            var needs = GetComponent<NeedManager>();
            var deadly = needs ? needs.NeedSpecs.Where(one => one.HasSpec<LethalNeedSpec>()).ToList() : new List<NeedSpec>();
            // The game's sentence is the name and the text of the need. In a save from another language it isn't.
            var need = deadly.FirstOrDefault(one => Traverse.Create(one.GetSpec<LethalNeedSpec>()).Property("DeathMessage").Property("Value").GetValue() is string { Length: > 0 } text && DeathMessage(mortal)?.EndsWith(text) == true)
                       ?? deadly.FirstOrDefault(one => needs.GetNeedPoints(one.Id) <= one.MinimumValue);
            if (need != null) return need.Id;
            return _bot && !DiedTragically(mortal) ? Death.WornOut : Death.Accident;
        }

        internal float BodyHoursLeft => Alive ? 0f : Math.Max(0f, (BodyGoesOn(GetComponent<Mortal>()) - _town.Clock.PartialDayNumber) * 24f);

        internal bool KeepBody(string owner, float hours)
        {
            if (Alive || BodyHolder != null && BodyHolder != owner) return false;
            BodyHolder = owner;
            BodyGoesOn(GetComponent<Mortal>()) = _town.Clock.DayNumberHoursFromNow(Math.Max(0f, hours));
            return true;
        }

        internal bool LetBodyGo(string owner, bool now)
        {
            if (BodyHolder != owner || owner == null) return false;
            BodyHolder = null;
            if (now) BodyGoesOn(GetComponent<Mortal>()) = 0f;
            return true;
        }

        internal string Report()
        {
            var person = Person;
            var text = $"{_character.FirstName}, {Id}, {Life.DaysLeft(this):0.0} days left, home since {HomeSince:0.0}";
            if (person != null) text += $"\n{person.Origin} {person.BirthPlace}, born {person.BornDay}, generation {Family.Generation(person)}, {person.Parents.Count} parents, {person.Carers.Count} carers, {Family.Children(person).Count} children";
            if (person?.DiedOf is { Length: > 0 } cause) text += $"\ndied on day {person.DiedDay} of {cause}";
            foreach (var one in person?.Story ?? new LifeEvent[0]) text += $"\nday {one.Day}: {one.Kind} {(one.Text == "" ? "none" : one.Text)}";
            if (Maker != null) text += "\nmade in " + Maker;
            if (_kind != null) text += "\nkind " + _kind + (Kind == null ? ", whose mod is missing" : "");
            foreach (var memory in Memories) text += $"\nmemory {memory.Key}: {memory.Value}";
            foreach (var bonus in _applied.Where(one => one.Value != 0f)) text += $"\nbonus {bonus.Key}: {bonus.Value:+0.00;-0.00}, total {Bonuses.Total(this, bonus.Key):0.00}";
            foreach (var need in _needsOff.Where(one => one.Value.Count > 0)) text += $"\nneed off {need.Key}: {string.Join(", ", need.Value)}";
            if (Refusals.Count > 0) text += "\nrefuses work: " + string.Join(", ", Refusals);
            if (Hours.Count > 0) text += "\nown hours: " + string.Join(", ", Hours);
            if (Shares.Count > 0) text += "\nshare of the shift: " + string.Join(", ", Shares);
            if (AwayOwner != null) text += "\naway with " + AwayOwner;
            return text;
        }

        public void Save(IEntitySaver entitySaver)
        {
            if (Memories.Count == 0 && _homeId == "" && AwayOwner == null && BodyHolder == null && Maker == null && _kind == null) return;
            var saver = entitySaver.GetComponent(SaveKey);
            if (Memories.Count > 0) saver.Set(MemoriesKey, Memories.Select(memory => Lines.Join(memory.Key, memory.Value)).ToList());
            if (_homeId != "") saver.Set(HomeKey, Lines.Join(_homeId, Lines.Number(HomeSince)));
            if (AwayOwner != null) saver.Set(AwayKey, Lines.Join(AwayOwner, AwayPlace));
            if (BodyHolder != null) saver.Set(BodyKey, BodyHolder);
            if (Maker != null) saver.Set(MakerKey, Maker);
            if (_kind != null) saver.Set(KindKey, _kind);
        }

        public void Load(IEntityLoader entityLoader)
        {
            _fromSave = true;
            if (!entityLoader.TryGetComponent(SaveKey, out var loader)) return;
            if (loader.Has(MemoriesKey))
            {
                foreach (var parts in loader.Get(MemoriesKey).Select(Lines.Split).Where(parts => parts.Count > 1)) Memories[parts[0]] = parts[1];
            }

            if (loader.Has(HomeKey))
            {
                var home = Lines.Split(loader.Get(HomeKey));
                _homeId = home[0];
                HomeSince = home.Count > 1 ? Lines.Number(home[1]) : 0;
            }

            if (loader.Has(AwayKey))
            {
                var away = Lines.Split(loader.Get(AwayKey));
                AwayOwner = away[0];
                AwayPlace = away.Count > 1 && away[1] != "" ? away[1] : null;
            }

            if (loader.Has(BodyKey)) BodyHolder = loader.Get(BodyKey);
            if (loader.Has(MakerKey)) Maker = loader.Get(MakerKey);
            if (loader.Has(KindKey)) _kind = loader.Get(KindKey);
        }

        /// <summary>The game keeps the value before its limits to itself.</summary>
        private static class RawBonus
        {
            private static readonly System.Reflection.FieldInfo All = AccessTools.Field(typeof(BonusManager), "_bonuses");
            private static readonly System.Reflection.FieldInfo Value = AccessTools.Field(AccessTools.Inner(typeof(BonusManager), "Bonus"), "_value");

            internal static float Of(BonusManager manager, string bonus) => (float)Value.GetValue(((IDictionary)All.GetValue(manager))[bonus]);
        }
    }

    internal static class BonusMath
    {
        /// <summary>
        /// What we add, so that the total is everybody's bonuses, ours too, times `scale`. `others` is the value without us, with the 1 that the
        /// game starts at. It isn't used without a scale.
        /// </summary>
        internal static float Ours(float others, float added, float scale) => scale == 1f ? added : (others + added) * scale - others;
    }
}
