using System;

namespace BeaverKit
{
    /// <summary>
    /// Where walkers were a moment ago, as plain numbers, to find the few that may be near without asking the game for the place of each. Whoever is found
    /// has to be looked at again: this only leaves out those who are too far away for sure.
    /// </summary>
    internal sealed class Crossings
    {
        /// <summary>In tiles for each second of the game. Nobody on foot is as fast, also with every bonus.</summary>
        internal const float Fastest = 8f;

        private float[] _x = new float[64], _y = new float[64], _z = new float[64];

        internal int Count { get; private set; }

        internal void Clear() => Count = 0;

        internal void Add(float x, float y, float z)
        {
            if (Count == _x.Length)
            {
                Array.Resize(ref _x, 2 * Count);
                Array.Resize(ref _y, 2 * Count);
                Array.Resize(ref _z, 2 * Count);
            }

            Count++;
            Move(Count - 1, x, y, z);
        }

        internal void Move(int at, float x, float y, float z) => (_x[at], _y[at], _z[at]) = (x, y, z);

        /// <summary>The next one from `at` on that may be within `tiles`, when all places are at most `age` seconds old. -1 when there is none.</summary>
        internal int Next(int at, float x, float y, float z, float tiles, float age)
        {
            var reach = tiles + age * Fastest;
            var most = reach * reach;
            var (xs, ys, zs) = (_x, _y, _z);
            for (; at < Count; at++)
            {
                float a = xs[at] - x, b = ys[at] - y, c = zs[at] - z;
                if (a * a + b * b + c * c <= most) return at;
            }

            return -1;
        }
    }
}
