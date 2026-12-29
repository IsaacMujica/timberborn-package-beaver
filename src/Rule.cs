using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Timberborn.BlueprintSystem;
using Timberborn.BonusSystem;

namespace BeaverKit
{
    /// <summary>What some beavers are like or do, written in a file. docs/MODDERS.md explains each line.</summary>
    public record BeaverRuleSpec : ComponentSpec
    {
        [Serialize] public string Id { get; init; }
        [Serialize] public ImmutableArray<string> Factions { get; init; }
        [Serialize] public string Age { get; init; }
        [Serialize] public ImmutableArray<string> Kinds { get; init; }
        [Serialize] public float? Chance { get; init; }
        [Serialize] public ImmutableArray<string> Names { get; init; }
        [Serialize] public ImmutableArray<string> Workplaces { get; init; }
        [Serialize] public bool NoJob { get; init; }
        [Serialize] public ImmutableArray<BonusSpec> Bonuses { get; init; }
        [Serialize] public ImmutableArray<string> NeedsOff { get; init; }
        [Serialize] public float? WorkShare { get; init; }
        [Serialize] public float? InjuryFactor { get; init; }
        [Serialize] public string TitleLocKey { get; init; }
        [Serialize] public BeaverHabitSpec Habit { get; init; }
    }

    public record BeaverHabitSpec
    {
        [Serialize] public string Place { get; init; }
        [Serialize] public string Animation { get; init; }
        [Serialize] public float Hours { get; init; }
        [Serialize] public float EveryHours { get; init; }
        [Serialize] public int Priority { get; init; }
    }

    internal sealed class Rule : Audience
    {
        private IReadOnlyList<BonusSpec> _bonuses;
        private IReadOnlyList<string> _needsOff;
        private float _workShare, _injuryFactor;

        /// <summary>Null, with the reason, when the file asks for something that can't be. A rule for another faction gives null without a reason.</summary>
        internal static Rule From(BeaverRuleSpec spec, string faction, out string problem)
        {
            problem = null;
            var factions = BotKinds.FactionsOf(spec, spec.Factions);
            if (factions.Count > 0 && !factions.Contains(faction)) return null;
            var (id, kinds) = BotKinds.Of(spec, spec.Id, spec.Kinds);
            problem = string.IsNullOrWhiteSpace(id) ? "it has no Id" : null;
            if (problem != null) return null;
            var rule = new Rule
            {
                _bonuses = spec.Bonuses.IsDefault ? new List<BonusSpec>() : spec.Bonuses.ToList(),
                _needsOff = spec.NeedsOff.IsDefault ? new List<string>() : spec.NeedsOff.ToList(),
                _workShare = spec.WorkShare ?? 1f,
                _injuryFactor = spec.InjuryFactor ?? 1f
            };
            // Unlike a look, a rule can't be given by code. So without any line about who, it is for everybody.
            problem = rule.Read(id, spec.Age, spec.Chance, spec.Names.IsDefault ? null : spec.Names, spec.Workplaces.IsDefault ? null : spec.Workplaces, spec.NoJob, 1f, kinds);
            if (problem == null && rule._bonuses.Count == 0 && rule._needsOff.Count == 0 && rule._workShare == 1f && rule._injuryFactor == 1f && string.IsNullOrEmpty(spec.TitleLocKey) && spec.Habit == null)
            {
                problem = "it does nothing: no Bonuses, NeedsOff, WorkShare, InjuryFactor, TitleLocKey or Habit";
            }

            if (problem == null && (rule._workShare < 0f || rule._workShare > 1f)) problem = "WorkShare is not between 0 and 1";
            if (problem == null && rule._injuryFactor < 0f) problem = "InjuryFactor is below 0";
            if (problem == null && spec.Habit != null) problem = ProblemWith(spec.Habit);
            return problem == null ? rule : null;
        }

        private static string ProblemWith(BeaverHabitSpec habit) =>
            !BeaverKit.Habits.Places.Contains(habit.Place) ? $"Place \"{habit.Place}\" is not {string.Join(", ", BeaverKit.Habits.Places)}"
            : string.IsNullOrEmpty(habit.Animation) ? "its Habit has no Animation"
            : habit.Hours <= 0f || habit.Hours > 6f ? "Hours of its Habit is not between 0 and 6"
            : habit.EveryHours < habit.Hours ? "EveryHours of its Habit is less than Hours, so it would do nothing else"
            : null;

        internal void AddHabit(BeaverHabitSpec habit) =>
            BeaverKit.Habits.Add(Id, habit.Place, beaver => ((KitBeaver)beaver).Follows(this), agent => BeaverKit.Habits.Play(agent, habit.Animation, habit.Hours), habit.Priority, habit.EveryHours);

        internal void AddTitle(string title) => Panel.AddTitle(Id, beaver => KitBeaver.Of(beaver)?.Follows(this) == true ? title : null);

        internal void Apply(KitBeaver beaver, bool on)
        {
            foreach (var bonus in _bonuses.GroupBy(bonus => bonus.Id))
            {
                if (!beaver.AddBonus(Id, bonus.Key, on ? bonus.Sum(one => one.MultiplierDelta) : 0f)) Log.Once($"rule {Id}: there is no bonus \"{bonus.Key}\"");
            }

            foreach (var need in _needsOff) beaver.SwitchNeed(Id, need, !on);
            if (_workShare != 1f) Work.SetShare(beaver, Id, on ? _workShare : 1f);
            if (_injuryFactor != 1f) Work.ScaleInjuries(beaver, Id, on ? _injuryFactor : 1f);
        }
    }
}
