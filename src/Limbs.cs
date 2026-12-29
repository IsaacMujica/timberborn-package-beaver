using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace BeaverKit
{
    /// <summary>The points that a body turns around. Left and right are the picture's: "Plus" is at positive x.</summary>
    internal enum Joint
    {
        Hip, Waist, Neck, Nose, TailRoot, TailMiddle, TailEnd,
        ShoulderPlus, ElbowPlus, WristPlus, FingersPlus, ThighPlus, KneePlus, AnklePlus, ToesPlus,
        ShoulderMinus, ElbowMinus, WristMinus, FingersMinus, ThighMinus, KneeMinus, AnkleMinus, ToesMinus
    }

    internal enum Limb
    {
        Pelvis, Chest, Head, ArmPlus, ForearmPlus, HandPlus, ThighPlus, ShinPlus, FootPlus, ArmMinus, ForearmMinus, HandMinus, ThighMinus, ShinMinus, FootMinus, Tail, Paddle
    }

    /// <summary>
    /// The 17 limbs of a beaver and the points between them. The game's animations are only moved corners, so the limbs are found again from the way the corners
    /// move together. All plain numbers: it runs on another thread and can be tried without the game.
    /// </summary>
    internal static class Limbs
    {
        internal const int Count = 17, Joints = 23;

        /// <summary>The limb that each one hangs on, and the points where it begins and ends. A limb comes after the one it hangs on.</summary>
        internal static readonly (int Parent, Joint From, Joint To)[] All =
        {
            (-1, Joint.Hip, Joint.Waist), (0, Joint.Waist, Joint.Neck), (1, Joint.Neck, Joint.Nose),
            (1, Joint.ShoulderPlus, Joint.ElbowPlus), (3, Joint.ElbowPlus, Joint.WristPlus), (4, Joint.WristPlus, Joint.FingersPlus),
            (0, Joint.ThighPlus, Joint.KneePlus), (6, Joint.KneePlus, Joint.AnklePlus), (7, Joint.AnklePlus, Joint.ToesPlus),
            (1, Joint.ShoulderMinus, Joint.ElbowMinus), (9, Joint.ElbowMinus, Joint.WristMinus), (10, Joint.WristMinus, Joint.FingersMinus),
            (0, Joint.ThighMinus, Joint.KneeMinus), (12, Joint.KneeMinus, Joint.AnkleMinus), (13, Joint.AnkleMinus, Joint.ToesMinus),
            (0, Joint.TailRoot, Joint.TailMiddle), (15, Joint.TailMiddle, Joint.TailEnd)
        };

        /// <summary>1 for a limb at positive x, -1 for one at negative x, 0 for the middle.</summary>
        internal static int Side(int limb) => limb is >= 3 and <= 8 ? 1 : limb is >= 9 and <= 14 ? -1 : 0;

        private static bool Linked(int one, int other) => one == other || All[one].Parent == other || All[other].Parent == one;

        internal static float Distance(Vector3 at, Vector3 a, Vector3 b)
        {
            var way = b - a;
            return Vector3.Distance(at, a + way * Math.Clamp(Vector3.Dot(at - a, way) / Math.Max(way.LengthSquared(), 1e-12f), 0f, 1f));
        }

        internal static float HeightOf(Vector3[] corners) => corners.Max(corner => corner.Y) - corners.Min(corner => corner.Y);

        /// <summary>The way every limb went from its rest place: x' = turn(x) + shift. `core` holds the corners that belong to one limb alone.</summary>
        internal static (Quaternion Turn, Vector3 Shift)[] Fit(Vector3[] rest, Vector3[] moved, float[][] core)
        {
            var fits = new (Quaternion, Vector3)[core.Length];
            for (var limb = 0; limb < core.Length; limb++) fits[limb] = FitOne(rest, core[limb], v => moved[v]);
            return fits;
        }

        /// <summary>
        /// The same, more exact. A soft skin has few corners that follow one limb alone, and by those each turn looks too small. So each limb is asked again for
        /// what the others leave over of every corner that it moves.
        /// </summary>
        internal static (Quaternion Turn, Vector3 Shift)[] Fit(Vector3[] rest, Vector3[] moved, float[][] core, float[][] shares, int rounds = 6)
        {
            var fits = Fit(rest, moved, core);
            var made = new Vector3[rest.Length];
            for (var limb = 0; limb < Count; limb++) Add(limb, 1f);
            for (var round = 0; round < rounds; round++)
            {
                for (var limb = 0; limb < Count; limb++)
                {
                    if (!Array.Exists(shares[limb], one => one >= .1f)) continue;
                    Add(limb, -1f);
                    var share = shares[limb];
                    fits[limb] = FitOne(rest, share.Select(one => one < .1f ? 0f : one * one).ToArray(), v => (moved[v] - made[v]) / share[v]);
                    Add(limb, 1f);
                }
            }

            return fits;

            void Add(int limb, float sign)
            {
                var (share, (turn, shift)) = (shares[limb], fits[limb]);
                for (var v = 0; v < rest.Length; v++) if (share[v] > 0f) made[v] += sign * share[v] * (Vector3.Transform(rest[v], turn) + shift);
            }
        }

        private static (Quaternion Turn, Vector3 Shift) FitOne(Vector3[] rest, float[] share, Func<int, Vector3> moved)
        {
            Vector3 from = default, to = default;
            var sum = 0f;
            for (var v = 0; v < rest.Length; v++)
            {
                if (share[v] == 0f) continue;
                from += share[v] * rest[v];
                to += share[v] * moved(v);
                sum += share[v];
            }

            from /= sum;
            to /= sum;
            double xx = 0, xy = 0, xz = 0, yx = 0, yy = 0, yz = 0, zx = 0, zy = 0, zz = 0;
            for (var v = 0; v < rest.Length; v++)
            {
                if (share[v] == 0f) continue;
                var (a, b) = ((rest[v] - from) * share[v], moved(v) - to);
                xx += a.X * b.X; xy += a.X * b.Y; xz += a.X * b.Z;
                yx += a.Y * b.X; yy += a.Y * b.Y; yz += a.Y * b.Z;
                zx += a.Z * b.X; zy += a.Z * b.Y; zz += a.Z * b.Z;
            }

            var turn = Largest(new[,]
            {
                { xx + yy + zz, yz - zy, zx - xz, xy - yx },
                { yz - zy, xx - yy - zz, xy + yx, zx + xz },
                { zx - xz, xy + yx, yy - xx - zz, yz + zy },
                { xy - yx, zx + xz, yz + zy, zz - xx - yy }
            });
            return (turn, to - Vector3.Transform(from, turn));
        }

        /// <summary>Horn's way to the best turn between two clouds of points: the direction of the largest value of this table, found by Jacobi's turns.</summary>
        private static Quaternion Largest(double[,] m)
        {
            var way = new double[4, 4];
            for (var i = 0; i < 4; i++) way[i, i] = 1;
            for (var round = 0; round < 12; round++)
            {
                double off = 0, on = 0;
                for (var i = 0; i < 4; i++) for (var j = 0; j < 4; j++) if (i == j) on += m[i, j] * m[i, j]; else off += m[i, j] * m[i, j];
                if (off <= 1e-22 * on) break;
                for (var p = 0; p < 3; p++)
                {
                    for (var q = p + 1; q < 4; q++)
                    {
                        if (m[p, q] == 0) continue;
                        var theta = (m[q, q] - m[p, p]) / (2 * m[p, q]);
                        var t = (theta < 0 ? -1 : 1) / (Math.Abs(theta) + Math.Sqrt(theta * theta + 1));
                        var c = 1 / Math.Sqrt(t * t + 1);
                        var s = t * c;
                        for (var k = 0; k < 4; k++) (m[k, p], m[k, q]) = (c * m[k, p] - s * m[k, q], s * m[k, p] + c * m[k, q]);
                        for (var k = 0; k < 4; k++) (m[p, k], m[q, k]) = (c * m[p, k] - s * m[q, k], s * m[p, k] + c * m[q, k]);
                        for (var k = 0; k < 4; k++) (way[k, p], way[k, q]) = (c * way[k, p] - s * way[k, q], s * way[k, p] + c * way[k, q]);
                    }
                }
            }

            var best = 0;
            for (var i = 1; i < 4; i++) if (m[i, i] > m[best, best]) best = i;
            return Quaternion.Normalize(new Quaternion((float)way[1, best], (float)way[2, best], (float)way[3, best], (float)way[0, best]));
        }

        /// <summary>
        /// Finds which corners of the game's body belong to which limb, from many frames of it, and the points that its limbs turn around.
        /// `seen` is where those points look to be; it only has to be near.
        /// </summary>
        internal static MovedBody Search(Vector3[] rest, IReadOnlyList<Vector3[]> frames, Vector3[] seen, IReadOnlyList<int[]> pieces = null)
        {
            if (pieces != null) return OfPieces(rest, frames, seen, pieces);
            var height = HeightOf(rest);
            var step = Math.Max(1, frames.Count / 260);
            var some = frames.Where((_, i) => i % step == 0).ToArray();
            var far = new bool[Count, rest.Length];
            var shares = NewTable(rest.Length);
            var largest = new int[rest.Length];
            for (var v = 0; v < rest.Length; v++)
            {
                var near = float.MaxValue;
                for (var limb = 0; limb < Count; limb++)
                {
                    var distance = Distance(rest[v], seen[(int)All[limb].From], seen[(int)All[limb].To]);
                    far[limb, v] = Side(limb) * rest[v].X < -.004f || distance > .32f * height;
                    if (Side(limb) * rest[v].X < -.004f || distance >= near) continue;
                    (near, largest[v]) = (distance, limb);
                }

                far[largest[v], v] = false;
                shares[largest[v]][v] = 1f;
            }

            for (var round = 0; round < 12; round++)
            {
                var core = CoreOf(shares);
                var fits = some.AsParallel().AsOrdered().Select(frame => round < 4 ? Fit(rest, frame, core) : Fit(rest, frame, core, shares, 3)).ToArray();
                // Each corner as each limb would carry it: the best limb, and how much of the best one beside it.
                System.Threading.Tasks.Parallel.For(0, rest.Length, v =>
                {
                    var carried = new Vector3[Count][];
                    var best = -1;
                    var least = double.MaxValue;
                    for (var limb = 0; limb < Count; limb++)
                    {
                        shares[limb][v] = 0f;
                        if (far[limb, v]) continue;
                        carried[limb] = new Vector3[some.Length];
                        double miss = 0;
                        for (var f = 0; f < some.Length; f++)
                        {
                            carried[limb][f] = Vector3.Transform(rest[v], fits[f][limb].Turn) + fits[f][limb].Shift;
                            miss += Vector3.DistanceSquared(carried[limb][f], some[f][v]);
                        }

                        if (miss < least) (least, best) = (miss, limb);
                    }

                    var (other, share) = (best, 0f);
                    for (var limb = 0; limb < Count; limb++)
                    {
                        if (limb == best || far[limb, v] || !Linked(best, limb)) continue;
                        double xy = 0, xx = 0, miss = 0;
                        for (var f = 0; f < some.Length; f++)
                        {
                            var way = carried[limb][f] - carried[best][f];
                            xy += Vector3.Dot(way, some[f][v] - carried[best][f]);
                            xx += way.LengthSquared();
                        }

                        var part = (float)Math.Clamp(xy / Math.Max(xx, 1e-12), 0, 1);
                        for (var f = 0; f < some.Length; f++) miss += Vector3.DistanceSquared(some[f][v], Vector3.Lerp(carried[best][f], carried[limb][f], part));
                        if (miss < least) (least, other, share) = (miss, limb, part);
                    }

                    shares[best][v] += 1f - share;
                    shares[other][v] += share;
                });
            }

            var last = CoreOf(shares);
            return new MovedBody(rest, last, shares, PointsOf(rest, some, last, shares, seen), seen, Enumerable.Range(0, rest.Length).Select(v => Best(shares, v)).ToArray());
        }

        /// <summary>
        /// The same for a body that is put together from stiff pieces, as a bot is. Each piece goes whole to one limb, so nothing is blended. A limb that the body
        /// doesn't have goes with the one it hangs on.
        /// </summary>
        private static MovedBody OfPieces(Vector3[] rest, IReadOnlyList<Vector3[]> frames, Vector3[] seen, IReadOnlyList<int[]> pieces)
        {
            var height = HeightOf(rest);
            var step = Math.Max(1, frames.Count / 260);
            var some = frames.Where((_, i) => i % step == 0).ToArray();
            var middles = pieces.Select(piece => piece.Aggregate(Vector3.Zero, (sum, v) => sum + rest[v]) / piece.Length).ToArray();
            // The trunk is thick: a piece of its side may be nearer to the middle of an arm.
            var owner = middles.Select(middle => Enumerable.Range(0, Count).Where(limb => MayHave(limb, middle)).OrderBy(limb => limb <= (int)Limb.Head ? 1.6f * Math.Max(0f, Away(limb, middle) - .16f * height) : Away(limb, middle)).First()).ToArray();
            for (var round = 0; round < 12; round++)
            {
                var core = CoreOfPieces(rest.Length, pieces, owner);
                var fits = some.AsParallel().AsOrdered().Select(frame => Fit(rest, frame, core)).ToArray();
                var next = pieces.Select((piece, p) =>
                {
                    var (best, least) = (owner[p], double.MaxValue);
                    foreach (var limb in Enumerable.Range(0, Count).Where(limb => limb == owner[p] || MayHave(limb, middles[p]) && Away(limb, middles[p]) < .3f * height && Array.IndexOf(owner, limb) >= 0))
                    {
                        double miss = 0;
                        for (var f = 0; f < some.Length; f++) foreach (var v in piece) miss += Vector3.DistanceSquared(Vector3.Transform(rest[v], fits[f][limb].Turn) + fits[f][limb].Shift, some[f][v]);
                        // It changes hands only when the difference can be seen: a thousandth of the height.
                        var room = Math.Pow(.001 * height, 2) * piece.Length * some.Length;
                        if (limb == owner[p]) miss -= room;
                        if (miss < least) (least, best) = (miss, limb);
                    }

                    return best;
                }).ToArray();
                if (next.SequenceEqual(owner)) break;
                owner = next;
            }

            var shares = NewTable(rest.Length);
            for (var p = 0; p < pieces.Count; p++) foreach (var v in pieces[p]) shares[owner[p]][v] = 1f;
            var last = CoreOfPieces(rest.Length, pieces, owner);
            return new MovedBody(rest, last, shares, PointsOf(rest, some, last, shares, seen), seen, Enumerable.Range(0, rest.Length).Select(v => Best(shares, v)).ToArray());

            bool MayHave(int limb, Vector3 middle) => Side(limb) == 0 || Side(limb) * middle.X > .02f * height;

            float Away(int limb, Vector3 middle) => Distance(middle, seen[(int)All[limb].From], seen[(int)All[limb].To]);
        }

        private static float[][] CoreOfPieces(int corners, IReadOnlyList<int[]> pieces, int[] owner)
        {
            var core = NewTable(corners);
            for (var p = 0; p < pieces.Count; p++) foreach (var v in pieces[p]) core[owner[p]][v] = 1f;
            for (var limb = 0; limb < Count; limb++)
            {
                if (core[limb].Count(share => share > 0f) >= 4) continue;
                core[limb] = limb == 0 ? Enumerable.Repeat(1f, corners).ToArray() : core[All[limb].Parent];
            }

            return core;
        }

        /// <summary>The corners that hang together, over edges or at the same place.</summary>
        internal static List<int[]> Pieces(Vector3[] rest, int[] triangles)
        {
            var next = Enumerable.Range(0, rest.Length).ToArray();
            var first = new Dictionary<(int, int, int), int>();
            for (var k = 0; k < rest.Length; k++)
            {
                var place = ((int)MathF.Round(rest[k].X * 10000f), (int)MathF.Round(rest[k].Y * 10000f), (int)MathF.Round(rest[k].Z * 10000f));
                if (first.TryGetValue(place, out var other)) Join(k, other);
                else first[place] = k;
            }

            for (var i = 0; i + 2 < triangles.Length; i += 3)
            {
                Join(triangles[i], triangles[i + 1]);
                Join(triangles[i], triangles[i + 2]);
            }

            return Enumerable.Range(0, rest.Length).GroupBy(Root).Select(part => part.ToArray()).ToList();

            int Root(int k)
            {
                while (next[k] != k) k = next[k] = next[next[k]];
                return k;
            }

            void Join(int one, int other) => next[Root(one)] = Root(other);
        }

        internal static (Quaternion Turn, Vector3 Shift)[] Fit(MovedBody body, Vector3[] moved) => Fit(body.Rest, moved, body.Core, body.Shares);

        internal static float[][] NewTable(int corners) => Enumerable.Range(0, Count).Select(_ => new float[corners]).ToArray();

        internal static int Best(float[][] shares, int corner)
        {
            var best = 0;
            for (var limb = 1; limb < Count; limb++) if (shares[limb][corner] > shares[best][corner]) best = limb;
            return best;
        }

        /// <summary>Only corners that belong to one limb tell how it turns.</summary>
        private static float[][] CoreOf(float[][] shares) => shares.Select(limb =>
        {
            var core = limb.Select(share => share >= .6f ? share : 0f).ToArray();
            if (core.Count(share => share > 0f) >= 4) return core;
            if (limb.Count(share => share > 0f) < 4) throw new InvalidOperationException("the game's body moves in a way that isn't known");
            return limb.ToArray();
        }).ToArray();

        /// <summary>A joint is the point that both of its limbs carry to the same place. Left and right are made alike.</summary>
        private static Vector3[] PointsOf(Vector3[] rest, Vector3[][] frames, float[][] core, float[][] shares, Vector3[] seen)
        {
            var points = seen.ToArray();
            var fits = frames.AsParallel().AsOrdered().Select(frame => Fit(rest, frame, core, shares)).ToArray();
            for (var limb = 1; limb < Count; limb++)
            {
                var guess = seen[(int)All[limb].From];
                // Least squares for (A - B) x = b - a, pulled a little towards the guess where the limbs hardly turn.
                double xx = 0, xy = 0, xz = 0, yy = 0, yz = 0, zz = 0;
                Vector3 right = default;
                foreach (var fit in fits)
                {
                    var (own, parent) = (fit[limb], fit[All[limb].Parent]);
                    var x = Vector3.Transform(Vector3.UnitX, own.Turn) - Vector3.Transform(Vector3.UnitX, parent.Turn);
                    var y = Vector3.Transform(Vector3.UnitY, own.Turn) - Vector3.Transform(Vector3.UnitY, parent.Turn);
                    var z = Vector3.Transform(Vector3.UnitZ, own.Turn) - Vector3.Transform(Vector3.UnitZ, parent.Turn);
                    var miss = parent.Shift - own.Shift - (guess.X * x + guess.Y * y + guess.Z * z);
                    xx += Vector3.Dot(x, x); xy += Vector3.Dot(x, y); xz += Vector3.Dot(x, z);
                    yy += Vector3.Dot(y, y); yz += Vector3.Dot(y, z); zz += Vector3.Dot(z, z);
                    right += new Vector3(Vector3.Dot(x, miss), Vector3.Dot(y, miss), Vector3.Dot(z, miss));
                }

                var pull = .001 * frames.Length;
                points[(int)All[limb].From] = guess + Solve(xx + pull, xy, xz, yy + pull, yz, zz + pull, right);
            }

            for (var joint = (int)Joint.Hip; joint <= (int)Joint.TailEnd; joint++) points[joint].X = 0f;
            for (var joint = (int)Joint.ShoulderPlus; joint <= (int)Joint.ToesPlus; joint++)
            {
                var other = joint + 8;
                points[joint] = (points[joint] + points[other] * new Vector3(-1f, 1f, 1f)) / 2f;
                points[other] = points[joint] * new Vector3(-1f, 1f, 1f);
            }

            return points;
        }

        private static Vector3 Solve(double xx, double xy, double xz, double yy, double yz, double zz, Vector3 b)
        {
            var (a, d, e) = (yy * zz - yz * yz, xz * yz - xy * zz, xy * yz - xz * yy);
            var whole = xx * a + xy * d + xz * e;
            return new Vector3((float)((a * b.X + d * b.Y + e * b.Z) / whole),
                (float)((d * b.X + (xx * zz - xz * xz) * b.Y + (xy * xz - xx * yz) * b.Z) / whole),
                (float)((e * b.X + (xy * xz - xx * yz) * b.Y + (xx * yy - xy * xy) * b.Z) / whole));
        }
    }

    /// <summary>A body of the game whose limbs are known.</summary>
    internal sealed class MovedBody
    {
        internal readonly Vector3[] Rest, Points, Seen;
        /// <summary>For each limb the corners that tell how it turns.</summary>
        internal readonly float[][] Core;
        /// <summary>For each limb how much it moves each corner.</summary>
        internal readonly float[][] Shares;
        internal readonly int[] LimbOf;
        internal readonly float Height;

        internal MovedBody(Vector3[] rest, float[][] core, float[][] shares, Vector3[] points, Vector3[] seen, int[] limbOf)
        {
            (Rest, Core, Shares, Points, Seen, LimbOf) = (rest, core, shares, points, seen, limbOf);
            Height = Limbs.HeightOf(rest);
        }
    }
}
