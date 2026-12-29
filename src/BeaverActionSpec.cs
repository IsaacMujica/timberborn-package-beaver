using System.Collections.Immutable;
using Timberborn.BlueprintSystem;

namespace BeaverKit
{
    /// <summary>What beavers do at certain places of certain buildings, as a mod writes it in a file. docs/MODDERS.md explains each line.</summary>
    public record BeaverActionSpec : ComponentSpec
    {
        [Serialize] public string Id { get; init; }

        /// <summary>Template names, with the faction (Gym.Folktails) or without it for both (Gym).</summary>
        [Serialize] public ImmutableArray<string> Buildings { get; init; }

        /// <summary>The SlotKeyword of the places in the building. All places when it is left out.</summary>
        [Serialize] public string Slot { get; init; }

        /// <summary>Claw, Bathe, Wallow, Sweat or Eat, or the Id of a pose file (BeaverPoseSpec) of any mod.</summary>
        [Serialize] public string Action { get; init; }

        /// <summary>For a building with a store that beavers eat or drink from: how many hours they stay at their place after each portion, up to 0.5.</summary>
        [Serialize] public float? Stay { get; init; }

        /// <summary>For each visit, above 0 and up to 1. All visits when it is left out. The others do what an earlier file says, or the game's own animation.</summary>
        [Serialize] public float? Chance { get; init; }

        /// <summary>Every second beaver starts half a round later, so that two who sit together take turns.</summary>
        [Serialize] public bool InTurns { get; init; }
    }
}
