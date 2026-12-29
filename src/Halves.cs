using System;
using System.Collections.Generic;
using System.Numerics;

namespace BeaverKit
{
    /// <summary>The numbers of 16 bits in the pictures of a clip. Unity's own way isn't promised to work on other threads.</summary>
    internal static class Halves
    {
        internal static float ToFloat(ushort half)
        {
            var (sign, power, rest) = ((half & 0x8000) << 16, half >> 10 & 31, half & 1023);
            if (power == 0) return (sign == 0 ? 1f : -1f) * rest / 16777216f;
            return BitConverter.Int32BitsToSingle(sign | (power == 31 ? 255 : power + 112) << 23 | rest << 13);
        }

        internal static ushort FromFloat(float number)
        {
            var bits = BitConverter.SingleToInt32Bits(number);
            var sign = bits >> 16 & 0x8000;
            var size = Math.Abs(number);
            if (float.IsNaN(number)) return (ushort)(sign | 0x7e00);
            // The largest that fits, rather than no number at all.
            if (size >= 65504f) return (ushort)(sign | 0x7bff);
            if (size < 6.103515625e-5f) return (ushort)(sign | (int)MathF.Round(size * 16777216f));
            var rounded = (bits & 0x7fffffff) + 0xfff + (bits >> 13 & 1);
            return (ushort)(sign | (rounded >> 13) - (112 << 10));
        }

        internal static Vector3[][] Places(ushort[] halves, Vector3[] rest)
        {
            var frames = new Vector3[halves.Length / 4 / rest.Length][];
            var i = 0;
            for (var f = 0; f < frames.Length; f++)
            {
                frames[f] = new Vector3[rest.Length];
                for (var v = 0; v < rest.Length; v++, i += 4) frames[f][v] = rest[v] + new Vector3(ToFloat(halves[i]), ToFloat(halves[i + 1]), ToFloat(halves[i + 2]));
            }

            return frames;
        }

        /// <summary>What the graphics card needs to draw a clip: how far each corner goes, and how it is turned.</summary>
        internal static (ushort[] Offsets, ushort[] Rotations) Pictures(Vector3[] rest, IReadOnlyList<Vector3[]> places, IReadOnlyList<Quaternion[]> turned)
        {
            var (offsets, rotations) = (new ushort[places.Count * rest.Length * 4], new ushort[places.Count * rest.Length * 4]);
            var i = 0;
            for (var f = 0; f < places.Count; f++)
            {
                for (var v = 0; v < rest.Length; v++, i += 4)
                {
                    var (way, turn) = (places[f][v] - rest[v], turned[f][v]);
                    // Between two frames the card mixes the numbers, so a turn and its opposite, which mean the same, mustn't follow each other.
                    if (f > 0 && Quaternion.Dot(turn, turned[f - 1][v]) < 0f) turned[f][v] = turn = -turn;
                    (offsets[i], offsets[i + 1], offsets[i + 2]) = (FromFloat(way.X), FromFloat(way.Y), FromFloat(way.Z));
                    (rotations[i], rotations[i + 1], rotations[i + 2], rotations[i + 3]) = (FromFloat(turn.X), FromFloat(turn.Y), FromFloat(turn.Z), FromFloat(turn.W));
                }
            }

            return (offsets, rotations);
        }
    }
}
