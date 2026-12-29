using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace BeaverKit
{
    /// <summary>A body from a modder's file: its corners, the points it turns around, and how much each limb moves each corner.</summary>
    internal sealed class NewBody
    {
        internal readonly Vector3[] Rest, Points;
        /// <summary>The joints that tell how the body stands at rest. They differ from Points only where a skeleton turns the trunk around odd places.</summary>
        internal readonly Vector3[] Stance;
        /// <summary>The direction of the surface at each corner, the way the game writes it.</summary>
        internal readonly Quaternion[] Flat;
        internal readonly float[][] Shares;
        internal readonly int[] LimbOf;
        internal readonly float Height;

        /// <summary>Wings and other parts that the game's beaver doesn't have. In Shares their corners belong to the limb that carries them.</summary>
        internal readonly IReadOnlyList<ExtraPart> Extras;
        /// <summary>Where hats, backpacks and tools go at rest, as far as the model says it.</summary>
        internal IReadOnlyDictionary<string, Vector3> Spots = new Dictionary<string, Vector3>();

        internal NewBody(Vector3[] rest, Quaternion[] flat, Vector3[] points, float[][] shares, Vector3[] stance = null, IReadOnlyList<ExtraPart> extras = null)
        {
            (Rest, Flat, Points, Shares, Stance) = (rest, flat, points, shares, stance ?? points);
            Extras = extras ?? Array.Empty<ExtraPart>();
            LimbOf = Enumerable.Range(0, rest.Length).Select(v => Limbs.Best(shares, v)).ToArray();
            // Wings neither stand on the ground nor count for the height.
            foreach (var part in Extras) foreach (var (corner, held) in part.Held) if (held.Sum(one => one.Share) > .5f) LimbOf[corner] = -1;
            var body = Corners(LimbOf);
            Height = Limbs.HeightOf(body.Length > 0 ? body : rest);

            Vector3[] Corners(int[] limbOf) => rest.Where((_, v) => limbOf[v] >= 0).ToArray();
        }

        internal const float KitSize = .605f;

        /// <summary>The same body, only smaller, so that its own animations still fit it.</summary>
        internal NewBody Smaller()
        {
            Vector3[] All(Vector3[] places) => places.Select(place => place * KitSize).ToArray();
            return new NewBody(All(Rest), Flat, All(Points), Shares, All(Stance), Extras.Select(part => part.Changed(place => place * KitSize)).ToArray()) { Spots = Spots.ToDictionary(one => one.Key, one => one.Value * KitSize) };
        }

        /// <summary>
        /// The same body as a child: smaller, with a head that is big for it and a short tail, by what the game's own child has.
        /// </summary>
        internal NewBody AsKit()
        {
            const float Size = KitSize, Head = 1.2f, Tail = .75f;
            var (neck, root) = (Points[(int)Joint.Neck], Points[(int)Joint.TailRoot]);
            Vector3 Shaped(Vector3 place, float head, float tail) => Size * (place + head * (Head - 1f) * (place - neck) + tail * (Tail - 1f) * (place - root));
            Vector3 OfLimb(Vector3 place, int limb) => Shaped(place, limb == (int)Limb.Head ? 1f : 0f, limb >= (int)Limb.Tail ? 1f : 0f);
            Vector3[] Joints(Vector3[] joints) => joints.Select((place, joint) => OfLimb(place, (Joint)joint is Joint.Nose ? (int)Limb.Head : (Joint)joint is Joint.TailMiddle or Joint.TailEnd ? (int)Limb.Tail : 0)).ToArray();
            return new NewBody(Rest.Select((place, v) => Shaped(place, Shares[(int)Limb.Head][v], Shares[(int)Limb.Tail][v] + Shares[(int)Limb.Paddle][v])).ToArray(), Flat, Joints(Points), Shares, Joints(Stance),
                Extras.Select(part => part.Changed(place => OfLimb(place, (int)part.On))).ToArray());
        }

        /// <summary>The game's pictures hold the turn that takes (-1, 0, 0) to the normal and (0, 0, -1) to the tangent of a corner.</summary>
        internal static Quaternion FlatOf(Vector3 normal, Vector3 tangent)
        {
            normal = Vector3.Normalize(normal);
            tangent -= normal * Vector3.Dot(tangent, normal);
            // A corner without a usable tangent gets any that lies in the surface.
            if (tangent.LengthSquared() < 1e-8f) tangent = Vector3.Cross(normal, Math.Abs(normal.Y) < .9f ? Vector3.UnitY : Vector3.UnitX);
            tangent = Vector3.Normalize(tangent);
            var (x, z) = (-normal, -tangent);
            var y = Vector3.Cross(z, x);
            return Quaternion.Normalize(Quaternion.CreateFromRotationMatrix(new Matrix4x4(x.X, x.Y, x.Z, 0, y.X, y.Y, y.Z, 0, z.X, z.Y, z.Z, 0, 0, 0, 0, 1)));
        }

        /// <summary>
        /// For a model without a skeleton: each corner goes with the nearest limb, and then the limbs run into each other along the skin.
        /// Corners in the same place always go together, because files split them where the picture or the light has an edge.
        /// </summary>
        internal static float[][] SharesOf(Vector3[] rest, IReadOnlyList<int> triangles, Vector3[] points, int rounds = 10)
        {
            var height = Limbs.HeightOf(rest);
            var places = new Dictionary<(int, int, int), int>();
            var spots = new List<Vector3>();
            var spotOf = rest.Select(corner =>
            {
                var key = ((int)MathF.Round(corner.X / height * 5000f), (int)MathF.Round(corner.Y / height * 5000f), (int)MathF.Round(corner.Z / height * 5000f));
                if (places.TryGetValue(key, out var spot)) return spot;
                spots.Add(corner);
                return places[key] = spots.Count - 1;
            }).ToArray();
            var beside = spots.Select(_ => new HashSet<int>()).ToArray();
            for (var t = 0; t + 2 < triangles.Count; t += 3)
            {
                for (var k = 0; k < 3; k++)
                {
                    var (a, b) = (spotOf[triangles[t + k]], spotOf[triangles[t + (k + 1) % 3]]);
                    if (a == b) continue;
                    beside[a].Add(b);
                    beside[b].Add(a);
                }
            }

            var now = spots.Select(spot =>
            {
                var (near, best) = (float.MaxValue, 0);
                for (var limb = 0; limb < Limbs.Count; limb++)
                {
                    if (Limbs.Side(limb) * spot.X < -.01f * height) continue;
                    var distance = Limbs.Distance(spot, points[(int)Limbs.All[limb].From], points[(int)Limbs.All[limb].To]);
                    // The trunk is thick: a corner of it may lie nearer to the bone of an arm.
                    if (limb <= (int)Limb.Head) distance = Math.Max(0f, distance - .16f * height) * 1.6f;
                    if (distance < near) (near, best) = (distance, limb);
                }

                var share = new float[Limbs.Count];
                share[best] = 1f;
                return share;
            }).ToArray();
            for (var round = 0; round < rounds; round++)
            {
                now = now.Select((own, i) => beside[i].Count == 0 ? own : own.Select((share, limb) => .5f * share + .5f * beside[i].Sum(other => now[other][limb]) / beside[i].Count).ToArray()).ToArray();
            }

            var shares = Limbs.NewTable(rest.Length);
            for (var v = 0; v < rest.Length; v++) for (var limb = 0; limb < Limbs.Count; limb++) shares[limb][v] = now[spotOf[v]][limb];
            return shares;
        }
    }

    /// <summary>
    /// One animation of the game, reduced to what other bodies need: how each limb turns, and how low some parts come. A hundred times smaller than its corners.
    /// </summary>
    internal sealed class GameMotion
    {
        internal readonly (Quaternion Turn, Vector3 Shift)[][] Fits;
        internal readonly float[] Lowest, Feet, NotTail;
        /// <summary>For each limb of BodyCopy.Loose and of BodyCopy.Feet.</summary>
        internal readonly float[][] Loose, Foot;

        internal GameMotion(MovedBody game, IReadOnlyList<Vector3[]> frames)
        {
            Fits = frames.Select(frame => Limbs.Fit(game, frame)).ToArray();
            Lowest = Lows(Enumerable.Range(0, game.Rest.Length).ToArray());
            Feet = Lows(Of(BodyCopy.Feet));
            NotTail = Lows(Of(BodyCopy.NotTail));
            Loose = BodyCopy.Loose.Select(limb => Lows(Of(limb))).ToArray();
            Foot = BodyCopy.Feet.Select(foot => Lows(Of(foot))).ToArray();

            int[] Of(params int[] limbs) => BodyCopy.Corners(game.LimbOf, limbs);
            float[] Lows(int[] corners) => frames.Select(frame => BodyCopy.Low(frame, corners)).ToArray();
        }

        internal int Count => Fits.Length;
    }

    /// <summary>One animation of the game on a new body, frame after frame.</summary>
    internal sealed class Copied
    {
        /// <summary>The ground carries it.</summary>
        internal bool Stands;
        /// <summary>The corners, and the direction of the surface at each.</summary>
        internal Vector3[][] Places;
        internal Quaternion[][] Turned;
        /// <summary>For each limb where it begins and how it is turned. The turns count from the new body's rest pose.</summary>
        internal Vector3[][] Joints;
        internal Quaternion[][] Turns;
    }

    /// <summary>One animation of the game on a new body: every limb turns as the game's limb does, but around the new body's own joints.</summary>
    internal sealed class BodyCopy
    {
        internal static readonly int[] Feet = { (int)Limb.FootPlus, (int)Limb.FootMinus }, TailLimbs = { (int)Limb.Tail, (int)Limb.Paddle },
            NotTail = Enumerable.Range(0, Limbs.Count).Except(TailLimbs).ToArray(), Trunk = { (int)Limb.Pelvis, (int)Limb.Chest, (int)Limb.Head };
        internal static readonly int[][] Loose = { TailLimbs, new[] { 3, 4, 5 }, new[] { 9, 10, 11 } };

        private readonly MovedBody _game;
        private readonly NewBody _body;
        private readonly Quaternion[] _align;
        private readonly float _scale;
        private readonly Vector3 _hip, _gameHip;
        private readonly bool _stiff;
        private readonly int[] _feet, _notTail, _trunk;

        internal BodyCopy(MovedBody game, NewBody body)
        {
            (_game, _body) = (game, body);
            // A limb that points another way at rest is turned to the game's first. A sole is flat in both.
            _align = Limbs.All.Select((limb, i) => Feet.Contains(i) ? Quaternion.Identity : Between(At(body.Stance, limb.To) - At(body.Stance, limb.From), At(game.Seen, limb.To) - At(game.Seen, limb.From))).ToArray();
            // Between the hips, which every skeleton has in the same place, whatever its first bone turns around.
            (_gameHip, _hip) = (Between(game.Points), Between(body.Points));
            _scale = _hip.Y / _gameHip.Y;
            // A body in one piece leans as the chest does, so that head and arms stay on it.
            _stiff = !body.LimbOf.Contains((int)Limb.Chest);
            // A model may have legs in one piece, or none.
            _feet = new[] { Feet, new[] { (int)Limb.ShinPlus, (int)Limb.ShinMinus }, new[] { (int)Limb.ThighPlus, (int)Limb.ThighMinus }, NotTail }.Select(limbs => Corners(body.LimbOf, limbs)).First(own => own.Length > 0);
            _notTail = Corners(body.LimbOf, NotTail);
            _trunk = Corners(body.LimbOf, Trunk);
        }

        internal Copied Make(IReadOnlyList<Vector3[]> frames) => Make(new GameMotion(_game, frames));

        internal Copied Make(GameMotion motion) => Make(motion, Repair.None);

        internal Copied Make(GameMotion motion, Repair repair)
        {
            var count = motion.Count;
            var turns = new Quaternion[count][];
            var joints = new Vector3[count][];
            var places = new Vector3[count][];
            for (var f = 0; f < count; f++)
            {
                var fit = motion.Fits[f];
                turns[f] = fit.Select((one, limb) => Quaternion.Normalize(one.Turn * _align[limb])).ToArray();
                if (_stiff) turns[f][(int)Limb.Pelvis] = turns[f][(int)Limb.Chest];
            }

            repair.Swing(turns);
            for (var f = 0; f < count; f++)
            {
                var fit = motion.Fits[f];
                var hip = _hip + _scale * (Vector3.Transform(_gameHip, fit[0].Turn) + fit[0].Shift - _gameHip);
                joints[f] = JointsOf(hip + Vector3.Transform(At(_body.Points, Joint.Hip) - _hip, turns[f][0]), turns[f]);
                if (repair.Hands != 0f)
                {
                    repair.Spread(turns[f], joints[f]);
                    joints[f] = JointsOf(joints[f][0], turns[f]);
                }

                places[f] = Skin(turns[f], joints[f]);
            }

            // In water, on a zipline and in a jump nothing stands on the ground.
            var stands = motion.Lowest.Count(low => Math.Abs(low) < .03f) * 2 > count;
            if (stands) Stand(motion, turns, joints, places);
            if (repair.Height != 0f)
            {
                // After the ground, or it would take it back.
                var up = new Vector3(0f, repair.Height, 0f);
                foreach (var frame in places) for (var v = 0; v < frame.Length; v++) frame[v] += up;
                foreach (var frame in joints) for (var i = 0; i < frame.Length; i++) frame[i] += up;
            }

            return new Copied { Stands = stands, Places = places, Turned = turns.Select(Surfaces).ToArray(), Joints = joints, Turns = turns };
        }

        private void Stand(GameMotion motion, Quaternion[][] turns, Vector3[][] joints, Vector3[][] places)
        {
            var count = motion.Count;
            float Wanted(float low) => low > .03f ? _scale * low : low;
            var (feetLow, restLow) = (motion.Feet, motion.NotTail);
            // Who carries the body in the game: the feet, or else anything but the tail.
            var near = .02f * _game.Height;
            var onFeet = feetLow.Select((low, f) => Slope(low - restLow[f] - near, .25f * near)).ToArray();
            var lift = Smooth(Enumerable.Range(0, count).Select(f =>
            {
                var up = onFeet[f] * (Wanted(feetLow[f]) - Low(places[f], _feet)) + (1f - onFeet[f]) * (Wanted(restLow[f]) - Low(places[f], _notTail));
                // A thick belly lies on the ground, not in it.
                return Math.Max(up, Math.Min(restLow[f], 0f) - .004f * _body.Height - Low(places[f], _trunk));
            }).ToArray());
            for (var f = 0; f < count; f++)
            {
                var up = new Vector3(0f, lift[f], 0f);
                for (var v = 0; v < places[f].Length; v++) places[f][v] += up;
                for (var i = 0; i < joints[f].Length; i++) joints[f][i] += up;
            }

            var changed = false;
            foreach (var foot in Feet)
            {
                var own = Corners(_body.LimbOf, foot);
                if (own.Length == 0) continue;
                var reach = Smooth(Enumerable.Range(0, count).Select(f =>
                {
                    var low = motion.Foot[Array.IndexOf(Feet, foot)][f];
                    return onFeet[f] * Slope(low - .03f * _game.Height, .006f * _game.Height) * (Wanted(low) - Low(places[f], own));
                }).ToArray());
                if (reach.All(way => Math.Abs(way) < .004f * _body.Height)) continue;
                for (var f = 0; f < count; f++) Reach(turns[f], joints[f], foot, reach[f]);
                changed = true;
            }

            if (changed) for (var f = 0; f < count; f++) places[f] = Skin(turns[f], joints[f]);
            for (var i = 0; i < Loose.Length; i++) LieDown(Loose[i], motion.Loose[i], turns, joints, places);
        }

        /// <summary>A foot that stands in the game stands here too: the knee bends or stretches until it does.</summary>
        private static void Reach(Quaternion[] turns, Vector3[] joints, int foot, float up)
        {
            var (shin, thigh) = (foot - 1, foot - 2);
            var (hip, knee, ankle) = (joints[thigh], joints[shin], joints[foot]);
            var (upper, lower) = (Vector3.Distance(knee, hip), Vector3.Distance(ankle, knee));
            var way = ankle + new Vector3(0f, up, 0f) - hip;
            var far = way.Length();
            if (upper < 1e-5f || lower < 1e-5f || far < 1e-5f) return;
            way /= far;
            far = Math.Clamp(far, Math.Abs(upper - lower) * 1.02f + 1e-6f, (upper + lower) * .995f);
            var cos = (upper * upper + far * far - lower * lower) / (2f * upper * far);
            var bend = knee - hip - way * Vector3.Dot(knee - hip, way);
            if (bend.LengthSquared() < 1e-12f) return;
            var newAnkle = hip + way * far;
            var newKnee = hip + (way * cos + Vector3.Normalize(bend) * MathF.Sqrt(Math.Max(0f, 1f - cos * cos))) * upper;
            turns[thigh] = Quaternion.Normalize(Between(knee - hip, newKnee - hip) * turns[thigh]);
            turns[shin] = Quaternion.Normalize(Between(ankle - knee, newAnkle - newKnee) * turns[shin]);
            (joints[shin], joints[foot]) = (newKnee, newAnkle);
        }

        /// <summary>
        /// A tail or an arm that is too long for the pose bends up until it lies on the ground: first its first part, then each next one at its own joint. Each part
        /// keeps its own direction until it must bend itself, so a tail lies along the ground and doesn't stick up behind the bend.
        /// </summary>
        private void LieDown(int[] limb, float[] lows, Quaternion[][] turns, Vector3[][] joints, Vector3[][] places)
        {
            for (var at = 0; at < limb.Length; at++)
            {
                var own = Corners(_body.LimbOf, limb[at]);
                if (own.Length == 0) continue;
                var bends = new (Vector3 Axis, float Angle)[lows.Length];
                for (var f = 0; f < lows.Length; f++)
                {
                    var from = joints[f][limb[at]];
                    bends[f] = Bend(own.Select(v => places[f][v] - from).ToArray(), Math.Min(lows[f], 0f) - .004f * _body.Height - from.Y);
                }

                if (bends.All(bend => bend.Angle == 0f)) continue;
                var angles = Eased(bends);
                for (var f = 0; f < lows.Length; f++)
                {
                    if (angles[f] < 1e-4f) continue;
                    var turn = Quaternion.CreateFromAxisAngle(bends[f].Axis, angles[f]);
                    turns[f][limb[at]] = Quaternion.Normalize(turn * turns[f][limb[at]]);
                    if (at + 1 < limb.Length)
                    {
                        var next = joints[f][limb[at]] + Vector3.Transform(joints[f][limb[at + 1]] - joints[f][limb[at]], turn) - joints[f][limb[at + 1]];
                        for (var after = at + 1; after < limb.Length; after++) joints[f][limb[after]] += next;
                    }

                    places[f] = Skin(turns[f], joints[f]);
                }
            }
        }

        /// <summary>How far something has to turn up around its joint until nothing of it is below the floor. Everything is seen from the joint.</summary>
        internal static (Vector3 Axis, float Angle) Bend(Vector3[] corners, float floor)
        {
            Vector3 middle = default;
            foreach (var corner in corners) middle += corner;
            var axis = Vector3.Cross(middle, Vector3.UnitY);
            axis = axis.LengthSquared() > 1e-12f ? Vector3.Normalize(axis) : Vector3.UnitX;
            if (corners.Min(corner => corner.Y) >= floor) return (axis, 0f);
            var (low, high) = (0f, 1.6f);
            for (var round = 0; round < 12; round++)
            {
                var angle = (low + high) / 2f;
                var turn = Quaternion.CreateFromAxisAngle(axis, angle);
                if (corners.Min(corner => Vector3.Transform(corner, turn).Y) >= floor) high = angle;
                else low = angle;
            }

            return (axis, high);
        }

        /// <summary>No sudden bend from one frame to the next, and never less than is needed.</summary>
        internal static float[] Eased((Vector3 Axis, float Angle)[] bends) => bends.Select((bend, f) =>
            bends.Length <= 4 ? bend.Angle : Math.Max(bend.Angle, Enumerable.Range(-2, 5).Average(k => bends[Math.Clamp(f + k, 0, bends.Length - 1)].Angle))).ToArray();

        // The body

        private Vector3[] JointsOf(Vector3 hip, Quaternion[] turns)
        {
            var joints = new Vector3[Limbs.Count];
            joints[0] = hip;
            for (var limb = 1; limb < Limbs.Count; limb++)
            {
                var parent = Limbs.All[limb].Parent;
                joints[limb] = joints[parent] + Vector3.Transform(At(_body.Points, Limbs.All[limb].From) - At(_body.Points, Limbs.All[parent].From), turns[parent]);
            }

            return joints;
        }

        private Vector3[] Skin(Quaternion[] turns, Vector3[] joints)
        {
            var places = new Vector3[_body.Rest.Length];
            for (var limb = 0; limb < Limbs.Count; limb++)
            {
                var (share, from) = (_body.Shares[limb], At(_body.Points, Limbs.All[limb].From));
                for (var v = 0; v < places.Length; v++) if (share[v] > 0f) places[v] += share[v] * (joints[limb] + Vector3.Transform(_body.Rest[v] - from, turns[limb]));
            }

            return places;
        }

        private Quaternion[] Surfaces(Quaternion[] turns)
        {
            var turned = new Quaternion[_body.Rest.Length];
            for (var v = 0; v < turned.Length; v++)
            {
                var main = turns[_body.LimbOf[v] < 0 ? Limbs.Best(_body.Shares, v) : _body.LimbOf[v]];
                Quaternion sum = default;
                for (var limb = 0; limb < Limbs.Count; limb++)
                {
                    var share = _body.Shares[limb][v];
                    if (share > 0f) sum += turns[limb] * (Quaternion.Dot(turns[limb], main) < 0f ? -share : share);
                }

                turned[v] = Quaternion.Normalize((sum.LengthSquared() > 1e-6f ? Quaternion.Normalize(sum) : main) * _body.Flat[v]);
            }

            return turned;
        }

        // Small things

        private static Vector3 Between(Vector3[] points) => (At(points, Joint.ThighPlus) + At(points, Joint.ThighMinus)) / 2f;

        private static Vector3 At(Vector3[] points, Joint joint) => points[(int)joint];

        internal static int[] Corners(int[] limbOf, params int[] limbs) => Enumerable.Range(0, limbOf.Length).Where(v => limbs.Contains(limbOf[v])).ToArray();

        /// <summary>A body without such a limb touches the ground with nothing of it.</summary>
        internal static float Low(Vector3[] places, int[] corners)
        {
            if (corners.Length == 0) return 0f;
            var low = float.MaxValue;
            foreach (var v in corners) low = Math.Min(low, places[v].Y);
            return low;
        }

        /// <summary>1 far below zero, 0 far above it.</summary>
        private static float Slope(float value, float width) => 1f / (1f + MathF.Exp(Math.Clamp(value / width, -50f, 50f)));

        private static float[] Smooth(float[] line) => line.Length <= 4 ? line : line.Select((one, i) => .25f * line[Math.Max(i - 1, 0)] + .5f * one + .25f * line[Math.Min(i + 1, line.Length - 1)]).ToArray();

        /// <summary>The shortest turn from one direction to another.</summary>
        internal static Quaternion Between(Vector3 from, Vector3 to)
        {
            if (from.LengthSquared() < 1e-12f || to.LengthSquared() < 1e-12f) return Quaternion.Identity;
            (from, to) = (Vector3.Normalize(from), Vector3.Normalize(to));
            var dot = Vector3.Dot(from, to);
            if (dot < -.9999f) return Quaternion.CreateFromAxisAngle(Vector3.Normalize(Vector3.Cross(from, Math.Abs(from.X) < .9f ? Vector3.UnitX : Vector3.UnitY)), MathF.PI);
            return Quaternion.Normalize(new Quaternion(Vector3.Cross(from, to), 1f + dot));
        }
    }
}
