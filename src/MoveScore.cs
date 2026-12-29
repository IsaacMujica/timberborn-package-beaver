using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace BeaverKit
{
    internal enum Fits { Good, Look, Bad }

    /// <summary>How well an animation looks on a new body, told by numbers alone: how far the skin is stretched, and how far the body is above or in the ground.</summary>
    internal readonly struct MoveScore
    {
        /// <summary>The game's own animations stretch its own beaver up to 2.6 times.</summary>
        internal const float GoodStretch = 2.6f, BadStretch = 3.4f;

        /// <summary>In parts of the height of the body.</summary>
        internal const float GoodGap = .05f, BadGap = .1f;

        internal readonly float Stretch, Gap;

        internal MoveScore(float stretch, float gap) => (Stretch, Gap) = (stretch, gap);

        internal Fits Fits => Stretch > BadStretch || Gap > BadGap ? Fits.Bad : Stretch > GoodStretch || Gap > GoodGap ? Fits.Look : Fits.Good;

        internal string Why => Fits == Fits.Good ? "fits"
            : string.Join(" and ", new[]
            {
                Stretch > GoodStretch ? FormattableString.Invariant($"the skin stretches {Stretch:0.0} times") : null, Gap > GoodGap ? FormattableString.Invariant($"it is {Gap * 100f:0}% of its height off the ground") : null
            }.Where(one => one != null));

        /// <summary>`lowest` is how low the game's beaver is in each frame, and `size` how much bigger the new body is.</summary>
        internal static MoveScore Of(NewBody body, IReadOnlyList<int> triangles, Copied made, float[] lowest, float size)
        {
            var gap = 0f;
            // Wings and scarves may hang where they like.
            var own = Enumerable.Range(0, body.Rest.Length).Where(v => body.LimbOf[v] >= 0).ToArray();
            if (made.Stands)
            {
                for (var f = 0; f < made.Places.Length; f++) gap = Math.Max(gap, Math.Abs(BodyCopy.Low(made.Places[f], own) - (lowest[f] > .03f ? size * lowest[f] : lowest[f])) / body.Height);
            }

            return new MoveScore(StretchOf(body.Rest, made.Places, triangles), gap);
        }

        /// <summary>How much longer the edges get, without the half percent that stretches most: single small edges say nothing about how it looks.</summary>
        internal static float StretchOf(Vector3[] rest, IReadOnlyList<Vector3[]> frames, IReadOnlyList<int> triangles)
        {
            var edges = new List<(int From, int To, float Long)>();
            for (var i = 0; i < triangles.Count; i++)
            {
                var (from, to) = (triangles[i], triangles[i % 3 == 2 ? i - 2 : i + 1]);
                if (Vector3.Distance(rest[from], rest[to]) is var far && far > .012f) edges.Add((from, to, far));
            }

            if (edges.Count == 0) return 1f;
            var worst = 0f;
            var now = new float[edges.Count];
            foreach (var frame in frames)
            {
                for (var i = 0; i < now.Length; i++) now[i] = Vector3.Distance(frame[edges[i].From], frame[edges[i].To]) / edges[i].Long;
                Array.Sort(now);
                worst = Math.Max(worst, now[(int)(now.Length * .995f)]);
            }

            return worst;
        }
    }
}
