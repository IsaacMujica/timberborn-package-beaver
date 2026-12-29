using System.Collections.Immutable;
using Timberborn.BlueprintSystem;
using UnityEngine;

namespace BeaverKit
{
    /// <summary>A look as a mod writes it in a file. Every line but Id may be left out. docs/MODDERS.md explains each one.</summary>
    public record BeaverLookSpec : ComponentSpec
    {
        [Serialize] public string Id { get; init; }
        [Serialize] public ImmutableArray<string> Factions { get; init; }
        [Serialize] public string Age { get; init; }
        [Serialize] public ImmutableArray<string> Kinds { get; init; }

        // Who gets it.
        [Serialize] public float? Chance { get; init; }
        [Serialize] public ImmutableArray<string> Names { get; init; }
        [Serialize] public ImmutableArray<string> Workplaces { get; init; }
        [Serialize] public bool NoJob { get; init; }
        [Serialize] public string Group { get; init; }
        [Serialize] public int Priority { get; init; }

        // What it shows. Pictures are paths without the ending, like everywhere in the game.
        [Serialize] public string Fur { get; init; }
        [Serialize] public string KitFur { get; init; }
        [Serialize] public string Mark { get; init; }
        [Serialize] public string KitMark { get; init; }
        [Serialize] public int MarkOrder { get; init; }
        [Serialize] public string Dye { get; init; }
        [Serialize] public float? DyeStrength { get; init; }
        [Serialize] public string Shade { get; init; }
        [Serialize] public float? Size { get; init; }
        [Serialize] public int? PictureSize { get; init; }
        [Serialize] public string Hat { get; init; }
        [Serialize] public string HatModel { get; init; }
        [Serialize] public Vector3 HatPosition { get; init; }
        [Serialize] public Vector3 HatRotation { get; init; }
        [Serialize] public float? HatScale { get; init; }
        [Serialize] public string Back { get; init; }
        [Serialize] public string BackModel { get; init; }
        [Serialize] public Vector3 BackPosition { get; init; }
        [Serialize] public Vector3 BackRotation { get; init; }
        [Serialize] public float? BackScale { get; init; }
        [Serialize] public string Body { get; init; }
        [Serialize] public string KitBody { get; init; }
        [Serialize] public string BodyPicture { get; init; }
        [Serialize] public string Portrait { get; init; }
        [Serialize] public string KitPortrait { get; init; }
    }
}
