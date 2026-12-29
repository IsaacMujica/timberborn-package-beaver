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
        private readonly GlbBodies _files;
        private readonly Dictionary<string, Look> _looks = new Dictionary<string, Look>();
        private readonly HashSet<BeaverLooks> _beavers = new HashSet<BeaverLooks>();
        private readonly HashSet<BeaverLooks> _again = new HashSet<BeaverLooks>();
        // The files of the models that look files name. Also those of the other faction: the model belongs to that look file.
        private readonly HashSet<string> _named = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private double _nextEnd = double.MaxValue;

        public LookBook(ISpecService specs, BlueprintSourceService sources, IAssetLoader assets, FactionService factionService, IDayNightCycle clock, ModRepository mods, GlbBodies files)
        {
            _specs = specs;
            _sources = sources;
            _assets = assets;
            _factionService = factionService;
            _clock = clock;
            _mods = mods;
            _files = files;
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

            foreach (var mod in _mods.EnabledMods)
            {
                try
                {
                    ReadModels(mod.ModDirectory.Path, mod.Manifest.Id, mod.DisplayName);
                }
                // Without "when": tools that measure a game change methods while it runs, and one with a "when" stops the next town from loading.
                catch (Exception error)
                {
                    if (!(error is System.IO.IOException or UnauthorizedAccessException)) throw;
                    Log.Problem($"the {GlbBodies.Folder} of {mod.DisplayName} can't be read: {error.Message}");
                }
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

        /// <summary>A model or its text file was saved while the game runs. Beavers that wear it change at once; how many get it by chance counts from the next load on.</summary>
        internal void FileChanged(string file, Action<string> forget)
        {
            foreach (var path in All.SelectMany(look => new[] { look.Body, look.KitBody }).Where(path => IsFile(path, file)).Distinct().ToList())
            {
                foreach (var beaver in _beavers) beaver.Undress(path);
                forget(path);
                foreach (var look in All) if (look.Body == path || look.KitBody == path) look.Broken = false;
            }

            ShowAll();
        }

        /// <summary>All looks with the model in this file, whose name begins with its drive.</summary>
        internal IEnumerable<Look> With(string file) => All.Where(look => IsFile(look.Body, file) || IsFile(look.KitBody, file));

        private bool IsFile(string path, string file) => _files.FileOf(path) is { } own && string.Equals(own, System.IO.Path.GetFullPath(file), StringComparison.OrdinalIgnoreCase);

        internal void ShowAll()
        {
            foreach (var beaver in _beavers.ToList()) beaver.Show();
        }

        private void Read(BeaverLookSpec spec)
        {
            var sources = SourcesOf(spec);
            foreach (var path in new[] { spec.Body, spec.KitBody }) if (_files.FileOf(_files.Of(sources, path)) is { } file) _named.Add(file);
            var look = Look.From(spec, _factionService.Current.Id, Load<Texture2D>, Load<Sprite>, out var problem);
            var source = sources.Count == 0 ? "an unknown mod" : string.Join(" + ", sources);
            if (problem != null) Log.Problem($"look {BotKinds.Of(spec, spec.Id, default).Id} of {source} is left out: {problem}");
            if (look == null) return;
            if (_looks.TryGetValue(look.Id, out var other)) Log.Problem($"look {look.Id} is there twice, from {other.Source} and {source}. The second one counts");
            look.Source = source;
            (look.Body, look.KitBody) = (_files.Of(sources, look.Body), _files.Of(sources, look.KitBody));
            look.Hidden = Looks.IsHidden(look.Id);
            _looks[look.Id] = look;
        }

        /// <summary>
        /// A model that is only put into the folder BeaverModels needs no other file: Otter.glb is worn by one in ten beavers, and by the kits that will be one of them.
        /// Otter.kit.glb is for the kits, when there is one. A model that a look file names itself follows that file.
        /// </summary>
        internal void ReadModels(string folder, string mod, string source, bool again = false)
        {
            if (!System.IO.Directory.Exists(System.IO.Path.Combine(folder, GlbBodies.Folder))) return;
            foreach (var (name, adult, kit) in GlbBodies.In(folder))
            {
                var id = $"{mod}.{name}";
                if (again && _looks.ContainsKey(id)) continue;
                var file = System.IO.Path.GetFullPath(System.IO.Path.Combine(folder, adult));
                if (_named.Contains(file) || With(file).Any())
                {
                    Log.Write($"{adult} of {source} belongs to a look that names it, so it is no look by itself");
                    continue;
                }

                var problem = Look.ProblemWithId(id);
                var chance = .1f;
                try
                {
                    var text = System.IO.Path.Combine(folder, System.IO.Path.ChangeExtension(adult, ".body.json"));
                    if (System.IO.File.Exists(text)) chance = BodyFile.Read(System.IO.File.ReadAllText(text)).Chance;
                }
                catch (GlbException error)
                {
                    problem = error.Message;
                }

                if (_looks.ContainsKey(id)) problem = "there is another look with this name";
                if (problem != null)
                {
                    Log.Problem($"{adult} of {source} is left out: {problem}");
                    continue;
                }

                var look = new Look { Group = "BeaverModels", Body = GlbBodies.Of(mod, adult), KitBody = GlbBodies.Of(mod, kit), Source = source };
                look.Read(id, null, chance, null, null, false, 0f);
                look.Hidden = Looks.IsHidden(id);
                _looks[id] = look;
            }
        }

        private T Load<T>(string path) where T : UnityEngine.Object
        {
            var asset = _assets.LoadSafe<T>(path);
            return asset ? asset : throw new InvalidOperationException($"no {typeof(T).Name} at {path}");
        }

        private IReadOnlyCollection<string> SourcesOf(BeaverLookSpec spec)
        {
            try
            {
                return _sources.Get(spec.Blueprint).Sources.Distinct().ToList();
            }
            catch (KeyNotFoundException)
            {
                return Array.Empty<string>();
            }
        }
    }
}
