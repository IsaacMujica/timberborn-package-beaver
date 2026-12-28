using System;
using System.Collections.Generic;
using System.Linq;
using Timberborn.AssetSystem;
using Timberborn.BlueprintSystem;
using Timberborn.GameFactionSystem;
using Timberborn.Modding;
using Timberborn.SingletonSystem;
using Timberborn.TickSystem;
using Timberborn.TimeSystem;
using UnityEngine;

namespace BeaverKit
{
    /// <summary>All looks of this game and all beavers that can wear them. It reads the files, and ends looks that have a last day.</summary>
    public sealed class LookBook : ILoadableSingleton, IUnloadableSingleton, ITickableSingleton, IUpdatableSingleton
    {
        private readonly ISpecService _specs;
        private readonly BlueprintSourceService _sources;
        private readonly IAssetLoader _assets;
        private readonly FactionService _factionService;
        private readonly IDayNightCycle _clock;
        private readonly ModRepository _mods;
        private readonly Dictionary<string, Look> _looks = new Dictionary<string, Look>();
        private readonly HashSet<BeaverLooks> _beavers = new HashSet<BeaverLooks>();
        private readonly HashSet<BeaverLooks> _again = new HashSet<BeaverLooks>();
        private double _nextEnd = double.MaxValue;

        public LookBook(ISpecService specs, BlueprintSourceService sources, IAssetLoader assets, FactionService factionService, IDayNightCycle clock, ModRepository mods)
        {
            _specs = specs;
            _sources = sources;
            _assets = assets;
            _factionService = factionService;
            _clock = clock;
            _mods = mods;
            // From here on, so that another mod's Load() can add looks whichever of us comes first.
            Looks.Book = this;
        }

        /// <summary>Other mods carry these scripts of Bobingabout's under their own name, so the name of the mod isn't enough.</summary>
        internal static bool HasScripts(IEnumerable<System.Reflection.Assembly> assemblies) => assemblies.Any(one => one.GetType("Bobingabout.CharacterCustomizer.CharacterTextureSetter", false) != null);

        internal IReadOnlyCollection<Look> All => _looks.Values;

        internal IReadOnlyCollection<BeaverLooks> Beavers => _beavers;

        /// <summary>Without any look the kit leaves every beaver as the game made it.</summary>
        internal bool InUse => _looks.Count > 0;

        /// <summary>Another mod that keeps furs by itself is in charge of the plain fur.</summary>
        internal bool FurIsKeptByOther { get; private set; }

        /// <summary>In double, because the game's own day with fraction is a float and gets coarse in an old town.</summary>
        internal double Now => _clock.DayNumber + _clock.HoursPassedToday / 24.0;

        public void Load()
        {
            FurIsKeptByOther = _mods.EnabledMods.Any(mod => mod.DisplayName.IndexOf("Bobingabout Script Pack", StringComparison.OrdinalIgnoreCase) >= 0) || HasScripts(AppDomain.CurrentDomain.GetAssemblies());
            KitSettings.Changed += ShowAll;
            try
            {
                foreach (var spec in _specs.GetSpecs<BeaverLookSpec>()) Read(spec);
            }
            catch (Exception error)
            {
                // The game reads a file only here. A wrong one ends the row, so those after it are missing too.
                Log.Problem("a look file can't be read, so it and the ones after it are left out: " + error);
            }

            if (InUse) Log.Write($"{_looks.Count} looks: {string.Join(", ", _looks.Keys)}");
        }

        public void Unload()
        {
            KitSettings.Changed -= ShowAll;
            if (Looks.Book == this) Looks.Clear();
        }

        public void Tick()
        {
            if (_nextEnd == double.MaxValue) return;
            var now = Now;
            if (now < _nextEnd) return;
            _nextEnd = double.MaxValue;
            foreach (var beaver in _beavers.ToList()) beaver.EndOld(now);
        }

        /// <summary>Only does something in the frame after a beaver came or got a new name. A paused game has frames too, but no ticks.</summary>
        public void UpdateSingleton()
        {
            if (_again.Count == 0) return;
            foreach (var beaver in _again) if (beaver) beaver.Show();
            _again.Clear();
        }

        internal void ShowAgain(BeaverLooks beaver) => _again.Add(beaver);

        internal void Add(Look look)
        {
            var problem = Look.ProblemWithId(look.Id);
            if (problem != null) throw new ArgumentException("Package Beaver can't add this look: " + problem);
            look.Hidden = Looks.IsHidden(look.Id);
            _looks[look.Id] = look;
            ShowAll();
        }

        /// <summary>After a mod changed what it hides.</summary>
        internal void Hide()
        {
            var changed = false;
            foreach (var look in All)
            {
                var hidden = Looks.IsHidden(look.Id);
                changed |= hidden != look.Hidden;
                look.Hidden = hidden;
            }

            if (changed) ShowAll();
        }

        internal void Remove(string id)
        {
            if (_looks.Remove(id)) ShowAll();
        }

        internal Look Find(string id) => id != null && _looks.TryGetValue(id, out var look) ? look : null;

        /// <summary>The same look, or another one of its group.</summary>
        internal bool Replaces(string newer, string older) => newer == older || Find(newer)?.Group is { } group && Find(older)?.Group == group;

        internal void Join(BeaverLooks beaver) => _beavers.Add(beaver);

        internal void Leave(BeaverLooks beaver) => _beavers.Remove(beaver);

        internal void WillEnd(double day) => _nextEnd = Math.Min(_nextEnd, day);

        /// <summary>One look failed. It rests until the next load, and the others go on.</summary>
        internal void Fail(Look look, string part, Exception error)
        {
            if (look.Broken) return;
            look.Broken = true;
            Log.Problem($"look {look.Id}{(look.Source == "" ? "" : " of " + look.Source)} is off until the next load, its {part} failed: {error}");
        }

        internal void ShowAll()
        {
            foreach (var beaver in _beavers.ToList()) beaver.Show();
        }

        private void Read(BeaverLookSpec spec)
        {
            var look = Look.From(spec, _factionService.Current.Id, Load<Texture2D>, Load<Sprite>, out var problem);
            var source = Source(spec);
            if (problem != null) Log.Problem($"look {spec.Id} of {source} is left out: {problem}");
            if (look == null) return;
            if (_looks.TryGetValue(look.Id, out var other)) Log.Problem($"look {look.Id} is there twice, from {other.Source} and {source}. The second one counts");
            look.Source = source;
            look.Hidden = Looks.IsHidden(look.Id);
            _looks[look.Id] = look;
        }

        private T Load<T>(string path) where T : UnityEngine.Object
        {
            var asset = _assets.LoadSafe<T>(path);
            return asset ? asset : throw new InvalidOperationException($"no {typeof(T).Name} at {path}");
        }

        private string Source(BeaverLookSpec spec)
        {
            try
            {
                return string.Join(" + ", _sources.Get(spec.Blueprint).Sources.Distinct());
            }
            catch (KeyNotFoundException)
            {
                return "an unknown mod";
            }
        }
    }
}
