using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Timberborn.BlueprintSystem;
using Timberborn.GameFactionSystem;

namespace BeaverKit
{
    /// <summary>
    /// A kind of bot. The game has one bot for each faction, and a second BotSpec file stops it, so a kind is a mark on that same bot. What the kind looks like and what
    /// it can do stand beside it in the same file, as a BeaverLookSpec and a BeaverRuleSpec. docs/BOTS.md explains each line.
    /// </summary>
    public record BotKindSpec : ComponentSpec
    {
        [Serialize] public string Id { get; init; }
        [Serialize] public ImmutableArray<string> Factions { get; init; }
        [Serialize] public ImmutableArray<string> Makers { get; init; }
        [Serialize] public string Recipe { get; init; }
        [Serialize] public float? Chance { get; init; }
        [Serialize] public string NameLocKey { get; init; }
        [Serialize] public ImmutableArray<string> OwnNeeds { get; init; }
    }

    internal sealed class BotKind
    {
        internal string Id { get; private set; }

        internal string NameLocKey { get; private set; }

        internal IReadOnlyList<string> OwnNeeds { get; private set; }

        private string[] _makers;
        private string _recipe;
        private float _chance;

        /// <summary>Null, with the reason, when it can't be. One for another faction gives null without a reason.</summary>
        internal static BotKind From(BotKindSpec spec, string faction, out string problem)
        {
            problem = null;
            if (!spec.Factions.IsDefaultOrEmpty && !spec.Factions.Contains(faction)) return null;
            problem = Look.ProblemWithId(spec.Id) ?? (spec.Chance is { } chance && !(chance >= 0f && chance <= 1f) ? "Chance is not between 0 and 1" : null);
            return problem != null ? null : new BotKind
            {
                Id = spec.Id, NameLocKey = string.IsNullOrEmpty(spec.NameLocKey) ? null : spec.NameLocKey, OwnNeeds = spec.OwnNeeds.IsDefault ? Array.Empty<string>() : spec.OwnNeeds.ToArray(),
                _makers = spec.Makers.IsDefault ? Array.Empty<string>() : spec.Makers.ToArray(), _recipe = string.IsNullOrEmpty(spec.Recipe) ? null : spec.Recipe, _chance = spec.Chance ?? 1f
            };
        }

        /// <summary>"12" out of "Timberbot 12", or the whole name when another mod gives names without numbers.</summary>
        internal static string NumberIn(string name) => System.Text.RegularExpressions.Regex.Match(name, "[0-9]+") is { Success: true } number ? number.Value : name;

        /// <summary>
        /// The kind of a bot that `maker` has just built with `recipe`, or null for the game's own. A kind that names the recipe comes before those that don't, because
        /// the player has chosen it. Among the rest each one gets its share, and what is left over stays as the game made it.
        /// </summary>
        internal static BotKind Choose(IEnumerable<BotKind> kinds, string maker, string recipe, double luck)
        {
            // Made by a developer's button or by another mod.
            if (maker == null) return null;
            var fit = kinds.Where(kind => (kind._makers.Length == 0 || ActionRule.Names(kind._makers, maker)) && (kind._recipe == null || kind._recipe == recipe)).ToList();
            if (fit.Any(kind => kind._recipe != null)) fit.RemoveAll(kind => kind._recipe == null);
            // Two mods that both want every bot share them.
            var scale = Math.Max(1f, fit.Sum(kind => kind._chance));
            foreach (var kind in fit.OrderBy(kind => kind.Id, StringComparer.Ordinal))
            {
                luck -= kind._chance / scale;
                if (luck < 0) return kind;
            }

            return null;
        }
    }

    /// <summary>All kinds of bots of this game. Read when somebody first asks, because the looks, the rules and the bots of a save all need them.</summary>
    public sealed class BotKinds
    {
        private readonly ISpecService _specs;
        private readonly BlueprintSourceService _sources;
        private readonly FactionService _factionService;
        private Dictionary<string, BotKind> _kinds;

        public BotKinds(ISpecService specs, BlueprintSourceService sources, FactionService factionService) => (_specs, _sources, _factionService) = (specs, sources, factionService);

        internal IReadOnlyCollection<BotKind> All => Read().Values;

        internal BotKind Find(string id) => id != null && Read().TryGetValue(id, out var kind) ? kind : null;

        private Dictionary<string, BotKind> Read()
        {
            if (_kinds != null) return _kinds;
            _kinds = new Dictionary<string, BotKind>();
            try
            {
                foreach (var spec in _specs.GetSpecs<BotKindSpec>())
                {
                    var kind = BotKind.From(spec, _factionService.Current.Id, out var problem);
                    if (problem != null) Log.Problem($"kind of bot {spec.Id} of {Source(spec)} is left out: {problem}");
                    if (kind == null) continue;
                    if (_kinds.ContainsKey(kind.Id)) Log.Problem($"kind of bot {kind.Id} is there twice. The one of {Source(spec)} counts");
                    _kinds[kind.Id] = kind;
                }
            }
            catch (Exception error)
            {
                Log.Problem("a file with a kind of bot can't be read, so it and the ones after it are left out: " + error);
            }

            if (_kinds.Count > 0) Log.Write($"{_kinds.Count} kinds of bots: {string.Join(", ", _kinds.Keys)}");
            return _kinds;
        }

        private string Source(ComponentSpec spec)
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

        /// <summary>A look or a rule that stands in the file of a kind is for that kind, and may leave its own Id out.</summary>
        internal static (string Id, IReadOnlyCollection<string> Kinds) Of(ComponentSpec spec, string id, ImmutableArray<string> kinds)
        {
            var own = spec.Blueprint?.GetSpec<BotKindSpec>()?.Id;
            return (string.IsNullOrEmpty(id) ? own : id, !kinds.IsDefaultOrEmpty ? kinds : own != null ? new[] { own } : (IReadOnlyCollection<string>)null);
        }

        internal static IReadOnlyCollection<string> FactionsOf(ComponentSpec spec, ImmutableArray<string> factions) =>
            !factions.IsDefaultOrEmpty ? factions : spec.Blueprint?.GetSpec<BotKindSpec>() is { Factions: { IsDefaultOrEmpty: false } own } ? own : (IReadOnlyCollection<string>)Array.Empty<string>();
    }
}
