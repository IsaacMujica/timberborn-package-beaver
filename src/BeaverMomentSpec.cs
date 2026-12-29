using System.Collections.Immutable;
using Timberborn.BlueprintSystem;

namespace BeaverKit
{
    /// <summary>When beavers play a pose by themselves, as a mod writes it in a file. docs/MODDERS.md explains each line.</summary>
    public record BeaverMomentSpec : ComponentSpec
    {
        [Serialize] public string Id { get; init; }

        /// <summary>The Id of a pose file (BeaverPoseSpec) of any mod.</summary>
        [Serialize] public string Pose { get; init; }

        /// <summary>Instead of Pose: the switch of an animation that the game's model has, such as BeaverAdult_idle_tapping_tail (docs/ANIMATIONS.md), for so many Seconds.</summary>
        [Serialize] public string Animation { get; init; }
        [Serialize] public float? Seconds { get; init; }

        /// <summary>One of the names in <see cref="MomentRule.Whens"/>.</summary>
        [Serialize] public string When { get; init; }

        /// <summary>For NeedIsLow and NeedIsFine: the Id of the need, such as Thirst.</summary>
        [Serialize] public string Need { get; init; }

        /// <summary>For NearBuilding and BuildingFinished: template names, with the faction or without it for both.</summary>
        [Serialize] public ImmutableArray<string> Buildings { get; init; }

        /// <summary>How near they must be, in tiles.</summary>
        [Serialize] public float? Within { get; init; }

        /// <summary>For each time the moment comes, from 0 to 1. Always when it is left out.</summary>
        [Serialize] public float? Chance { get; init; }

        /// <summary>The same beaver does it at most this often.</summary>
        [Serialize] public float EveryHours { get; init; }

        [Serialize] public ImmutableArray<string> Factions { get; init; }
        [Serialize] public string Age { get; init; }
        [Serialize] public ImmutableArray<string> Kinds { get; init; }
        [Serialize] public ImmutableArray<string> Names { get; init; }
        [Serialize] public ImmutableArray<string> Workplaces { get; init; }
        [Serialize] public bool NoJob { get; init; }
    }
}
