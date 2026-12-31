using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Timberborn.BlockSystem;
using Timberborn.EnterableSystem;
using UnityEngine;

namespace BeaverKit
{
    /// <summary>One file about a moment, read and checked.</summary>
    internal sealed class MomentRule : Audience
    {
        // As long as it is so. The pose goes on, or is played once each time it begins.
        internal const string Walks = "Walks", Wanders = "Wanders", GoesToBed = "GoesToBed", NeedIsLow = "NeedIsLow", NearBuilding = "NearBuilding";

        // It happens to one beaver.
        internal const string WakesUp = "WakesUp", GetsJob = "GetsJob", NeedIsFine = "NeedIsFine", LeavesWater = "LeavesWater", MeetsSomebody = "MeetsSomebody";

        // It happens in the town.
        internal const string BuildingFinished = "BuildingFinished", SomebodyDied = "SomebodyDied", Firework = "Firework", WonderStarts = "WonderStarts",
            BadtideStarts = "BadtideStarts", DroughtStarts = "DroughtStarts", WorkBegins = "WorkBegins", WorkEnds = "WorkEnds";

        private static readonly string[] States = { Walks, Wanders, GoesToBed, NeedIsLow, NearBuilding };

        internal static readonly string[] Whens = States.Concat(new[]
        {
            WakesUp, GetsJob, NeedIsFine, LeavesWater, MeetsSomebody, BuildingFinished, SomebodyDied, Firework, WonderStarts, BadtideStarts, DroughtStarts, WorkBegins, WorkEnds
        }).ToArray();

        /// <summary>Beavers that stand still for it lose time, so not for longer than this.</summary>
        internal const float LongestStand = 3f;

        private string[] _buildings;
        private float _chance;

        internal string When { get; private set; }

        internal Motion Motion { get; private set; }

        internal string Need { get; private set; }

        internal float Within { get; private set; }

        internal float EveryHours { get; private set; }

        /// <summary>After an error it is off until the next load.</summary>
        internal bool Broken { get; private set; }

        /// <summary>Only this one is switched off. An error here must never reach the game, or the game stops.</summary>
        internal void Break(Exception error)
        {
            if (Broken) return;
            Broken = true;
            Log.Problem($"the moment {Id} is off until the next load, after an error: {error}");
        }

        /// <summary>A mod has hidden it. Asked once after each change, because it is needed for every beaver.</summary>
        internal bool Hidden { get; private set; }

        internal void SeeIfHidden() => Hidden = Looks.IsHidden(Id);

        /// <summary>For NearBuilding: the finished ones that it names.</summary>
        internal List<Place> Places { get; } = new List<Place>();

        /// <summary>It lasts for a while, so it is looked for and not announced.</summary>
        internal bool IsState => States.Contains(When);

        /// <summary>The beaver is between two things then, and waits before the next one, also before work.</summary>
        internal bool MayWaitBeforeWork => When == WakesUp || When == GetsJob || When == NeedIsFine;

        /// <summary>These come when the beaver is thirsty, hurt or tired.</summary>
        internal bool AlsoInNeed => When == NeedIsLow || When == GoesToBed;

        internal bool IsForBuilding(string template) => _buildings.Length == 0 || ActionRule.Names(_buildings, template);

        internal bool NamesBuildings => _buildings.Length > 0;

        /// <summary>`luck` is from 0 to 1, new for each time.</summary>
        internal bool IsLucky(float luck) => luck < _chance;

        internal bool IsForNow(Who who) => !Broken && Takes(who) && Motion.IsFor(who.Kit, who.Bot) && !Hidden;

        /// <summary>Null, with the reason, when it can't be. One for another faction gives null without a reason.</summary>
        internal static MomentRule From(BeaverMomentSpec spec, string faction, Func<string, Motion> poses, out string problem)
        {
            problem = null;
            if (!spec.Factions.IsDefaultOrEmpty && !spec.Factions.Contains(faction)) return null;
            var buildings = spec.Buildings.IsDefault ? Array.Empty<string>() : spec.Buildings.ToArray();
            var stock = !string.IsNullOrEmpty(spec.Animation);
            var motion = stock ? spec.Seconds > 0f ? new StockMotion(spec.Animation, spec.Seconds.Value) : null : string.IsNullOrEmpty(spec.Pose) ? null : poses(spec.Pose);
            var walks = motion?.Walking == true;
            problem = string.IsNullOrWhiteSpace(spec.Id) ? "it has no Id"
                : spec.When == null || !Whens.Contains(spec.When) ? $"When \"{spec.When}\" is not one of {string.Join(", ", Whens)}"
                : stock && !string.IsNullOrEmpty(spec.Pose) ? "Pose and Animation can't both be there"
                : stock && motion == null ? "Animation needs Seconds above 0"
                : motion == null ? $"there is no pose \"{spec.Pose}\""
                : !walks && motion.Seconds > LongestStand ? $"its pose takes {motion.Seconds:0.#} seconds. One that isn't for walking may take {LongestStand:0} in a moment"
                : !walks && (spec.When == Walks || spec.When == GoesToBed || spec.When == MeetsSomebody) ? $"When {spec.When} needs a pose from Walking"
                : walks && (spec.When == WakesUp || spec.When == NearBuilding) ? $"When {spec.When} can't have a pose from Walking"
                : (spec.When == NeedIsLow || spec.When == NeedIsFine) != !string.IsNullOrEmpty(spec.Need) ? spec.Need == null ? $"When {spec.When} needs a Need" : $"When {spec.When} has nothing to do with a Need"
                : spec.When == NearBuilding && buildings.Length == 0 ? "When NearBuilding needs Buildings"
                : buildings.Length > 0 && spec.When != NearBuilding && spec.When != BuildingFinished ? $"When {spec.When} has nothing to do with Buildings"
                : buildings.Any(string.IsNullOrWhiteSpace) ? "one of its Buildings has no name"
                : spec.Within is { } within && !(within > 0f && within <= Sight.Farthest) ? $"Within must be above 0 and at most {Sight.Farthest:0}"
                : spec.Chance is { } chance && !(chance >= 0f && chance <= 1f) ? "Chance must be from 0 to 1"
                : !(spec.EveryHours >= 0f) ? "EveryHours is below 0"
                : null;
            if (problem != null) return null;
            var rule = new MomentRule
            {
                When = spec.When, Motion = motion, Need = spec.Need, _buildings = buildings, _chance = spec.Chance ?? 1f, EveryHours = spec.EveryHours,
                Within = spec.Within ?? spec.When switch { NearBuilding => 5f, BuildingFinished => 8f, SomebodyDied => 5f, Firework => 20f, _ => Sight.Farthest * 2f }
            };
            // The chance is for each time here, so for this beaver it is always a yes.
            problem = rule.Read(spec.Id, spec.Age, 1f, spec.Names.IsDefault ? null : spec.Names, spec.Workplaces.IsDefault ? null : spec.Workplaces, spec.NoJob, 1f, spec.Kinds.IsDefault ? null : spec.Kinds);
            if (problem != null) return null;
            rule.SeeIfHidden();
            return rule;
        }
    }

    /// <summary>A finished building that a moment names. What is asked of it for every beaver is kept.</summary>
    internal sealed class Place
    {
        internal readonly BlockObject Building;
        private Vector3? _center;
        private Enterable _room;

        internal Place(BlockObject building) => Building = building;

        /// <summary>First asked when a beaver looks for it: while a town loads the building may not stand at its place yet.</summary>
        internal Vector3 Center
        {
            get
            {
                if (_center is { } known) return known;
                _room = Building.GetComponent<Enterable>();
                _center = CenterOf(Building);
                return _center.Value;
            }
        }

        /// <summary>After Center.</summary>
        internal bool HasSomebody => _room && _room.NumberOfEnterersInside > 0;

        internal static Vector3 CenterOf(BlockObject building) => building.GetComponent<BlockObjectCenter>() is { } center && center ? center.WorldCenterGrounded : building.Transform.position;
    }
}
