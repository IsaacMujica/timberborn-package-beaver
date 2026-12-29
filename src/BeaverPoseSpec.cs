using System.Collections.Immutable;
using Timberborn.BlueprintSystem;

namespace BeaverKit
{
    /// <summary>A movement of beavers, as a mod writes it in a file. docs/MODDERS.md explains each line.</summary>
    public record BeaverPoseSpec : ComponentSpec
    {
        [Serialize] public string Id { get; init; }

        /// <summary>Adult, Kit or Bot. Adults and kits when it is left out.</summary>
        [Serialize] public string Age { get; init; }

        /// <summary>The game's animation underneath: Standing, Sitting, Floating or Walking.</summary>
        [Serialize] public string From { get; init; }

        [Serialize] public float Seconds { get; init; }

        /// <summary>The end runs into the beginning again. Without it the pose is over after its seconds.</summary>
        [Serialize] public bool Repeats { get; init; }

        /// <summary>How many times everything with a Shake goes to and fro in one round.</summary>
        [Serialize] public int Shakes { get; init; }

        [Serialize] public ImmutableArray<BeaverPoseKey> Keys { get; init; }

        /// <summary>What it holds while the pose plays.</summary>
        [Serialize] public ImmutableArray<BeaverPoseThing> Things { get; init; }
    }

    /// <summary>A model of your own in a hand or in the mouth. Its place and turn are as seen from the beaver, in tiles and degrees, for an adult.</summary>
    public record BeaverPoseThing
    {
        /// <summary>The path of a blueprint file with a model in it, with the ending .blueprint.</summary>
        [Serialize] public string Model { get; init; }

        /// <summary>RightHand, LeftHand or Mouth.</summary>
        [Serialize] public string On { get; init; }
        [Serialize] public float X { get; init; }
        [Serialize] public float Y { get; init; }
        [Serialize] public float Z { get; init; }
        [Serialize] public float Nod { get; init; }
        [Serialize] public float Turn { get; init; }
        [Serialize] public float Tilt { get; init; }
        [Serialize] public float? Scale { get; init; }

        /// <summary>It turns with the hand, like a knife. Without it, it stays upright like a cup.</summary>
        [Serialize] public bool TurnsWithHand { get; init; }
    }

    /// <summary>One position along the way. A part that isn't named passes it by; a key that names nothing lets go of everything.</summary>
    public record BeaverPoseKey
    {
        /// <summary>From 0, the beginning, to 1, the end.</summary>
        [Serialize] public float At { get; init; }
        [Serialize] public BeaverPoseHand RightHand { get; init; }
        [Serialize] public BeaverPoseHand LeftHand { get; init; }
        [Serialize] public BeaverPoseHead Head { get; init; }
        [Serialize] public BeaverPoseBody Body { get; init; }
        [Serialize] public BeaverPoseTail Tail { get; init; }
        [Serialize] public BeaverPoseFoot RightFoot { get; init; }
        [Serialize] public BeaverPoseFoot LeftFoot { get; init; }
        /// <summary>The whole beaver.</summary>
        [Serialize] public BeaverPosePlace Move { get; init; }
    }

    /// <summary>In tiles, for an adult; a kit gets the same movement in its own size. X points away from the middle, for both hands.</summary>
    public record BeaverPoseHand
    {
        /// <summary>Chest, Mouth, Brow, Ground or Free.</summary>
        [Serialize] public string On { get; init; }
        [Serialize] public float X { get; init; }
        [Serialize] public float Y { get; init; }
        [Serialize] public float Z { get; init; }
        [Serialize] public float ShakeX { get; init; }
        [Serialize] public float ShakeY { get; init; }
        [Serialize] public float ShakeZ { get; init; }
    }

    /// <summary>In degrees: nods forwards, turns to the +x side, which is the beaver's right, and tilts to it.</summary>
    public record BeaverPoseHead
    {
        [Serialize] public float Nod { get; init; }
        [Serialize] public float Turn { get; init; }
        [Serialize] public float Tilt { get; init; }
        [Serialize] public float ShakeNod { get; init; }
        [Serialize] public float ShakeTurn { get; init; }
        [Serialize] public float ShakeTilt { get; init; }
    }

    /// <summary>In degrees: leans forwards, turns, tilts, and rolls around the line from tail to head. X, Y and Z move it in tiles and leave the feet where they are.</summary>
    public record BeaverPoseBody
    {
        [Serialize] public float Lean { get; init; }
        [Serialize] public float Turn { get; init; }
        [Serialize] public float Tilt { get; init; }
        [Serialize] public float Roll { get; init; }
        [Serialize] public float ShakeLean { get; init; }
        [Serialize] public float ShakeTurn { get; init; }
        [Serialize] public float ShakeTilt { get; init; }
        [Serialize] public float ShakeRoll { get; init; }
        [Serialize] public float X { get; init; }
        [Serialize] public float Y { get; init; }
        [Serialize] public float Z { get; init; }
    }

    /// <summary>In degrees: up, to the right and tilted.</summary>
    public record BeaverPoseTail
    {
        [Serialize] public float Up { get; init; }
        [Serialize] public float Turn { get; init; }
        [Serialize] public float Tilt { get; init; }
        [Serialize] public float ShakeUp { get; init; }
        [Serialize] public float ShakeTurn { get; init; }
        [Serialize] public float ShakeTilt { get; init; }
    }

    public record BeaverPoseFoot
    {
        [Serialize] public float X { get; init; }
        [Serialize] public float Y { get; init; }
        [Serialize] public float Z { get; init; }
        /// <summary>In degrees: toes down, or up when it is below 0.</summary>
        [Serialize] public float Toes { get; init; }
        /// <summary>How much of the step in the game's animation is left: 1 for all of it, 0 for none.</summary>
        [Serialize] public float? Swing { get; init; }
    }

    public record BeaverPosePlace
    {
        [Serialize] public float X { get; init; }
        [Serialize] public float Y { get; init; }
        [Serialize] public float Z { get; init; }
        [Serialize] public float ShakeX { get; init; }
        [Serialize] public float ShakeY { get; init; }
        [Serialize] public float ShakeZ { get; init; }
    }
}
