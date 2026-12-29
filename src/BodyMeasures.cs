using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace BeaverKit
{
    /// <summary>
    /// Guesses where a body turns, for a model without a skeleton. The game's own body and the new one are measured in the same way, and the joints of the
    /// first are carried over by those measures: the trunk height by height, arms from the shoulder to the hand, legs from the hip to the heel.
    /// </summary>
    internal sealed class BodyMeasures
    {
        private const int Levels = 21;
        private static readonly Vector3 Middle = new Vector3(0f, 1f, 1f), Other = new Vector3(-1f, 1f, 1f);

        private readonly float _ground, _height, _middle, _depth, _crotch, _width;
        private readonly float[] _centers = new float[Levels], _depths = new float[Levels];
        private readonly Vector3 _nose, _tail, _hand, _toe, _heel;

        internal BodyMeasures(Vector3[] rest, IReadOnlyList<int> triangles)
        {
            var top = rest.Max(corner => corner.Y);
            var bottom = rest.Min(corner => corner.Y);
            var side = Cut(rest, triangles, corner => corner.X - 1e-4f * (top - bottom));
            var half = Depths(side, bottom + .5f * (top - bottom));
            if (half.Count < 2) throw new GlbException("the body can't be measured: at half its height there is nothing in the middle. It has to stand upright with its middle at x = 0");
            (_middle, _depth) = ((half.Min() + half.Max()) / 2f, (half.Max() - half.Min()) / 2f);
            // A long tail may hang below the feet.
            _ground = rest.Where(corner => corner.Z > _middle - 1.3f * _depth).Min(corner => corner.Y);
            _height = top - _ground;
            _crotch = side.Where(line => Math.Abs((line.From.Z + line.To.Z) / 2f - _middle) < .45f * _depth).SelectMany(line => new[] { line.From.Y, line.To.Y }).DefaultIfEmpty(_ground + .1f * _height).Min();

            var known = new List<int>();
            for (var i = 0; i < Levels; i++)
            {
                var places = Depths(side, Math.Min(HeightAt(i / (Levels - 1f)), _ground + .985f * _height) + 1e-5f);
                if (places.Count < 2) continue;
                (_centers[i], _depths[i]) = ((places.Min() + places.Max()) / 2f, (places.Max() - places.Min()) / 2f);
                // Where the tail begins the body looks far too deep.
                if (_depths[i] < 2.2f * _depth && _depths[i] > 0f) known.Add(i);
            }

            if (known.Count == 0) throw new GlbException("the body can't be measured: its trunk isn't a closed shape");
            Fill(_centers, known);
            Fill(_depths, known);

            // Hands may hang beside the hips, so the narrowest of some heights counts.
            _width = new[] { .06f, .12f, .18f, .24f, .3f }.Select(level => Cut(rest, triangles, corner => corner.Y - HeightAt(level) - 1e-5f).SelectMany(line => new[] { line.From, line.To })
                .Where(place => Math.Abs(place.Z - _middle) < 1.2f * _depth).Select(place => Math.Abs(place.X)).DefaultIfEmpty(float.MaxValue).Max()).Min();
            if (_width <= 0f || _width == float.MaxValue) throw new GlbException("the body can't be measured: its trunk isn't a closed shape");

            _tail = rest.Aggregate((one, other) => other.Z < one.Z ? other : one) * Middle;
            var upper = rest.Where(corner => corner.Y > HeightAt(.55f) && Math.Abs(corner.X) < .12f * _height).ToArray();
            _nose = (upper.Length > 0 ? upper : rest).Aggregate((one, other) => other.Z > one.Z ? other : one) * Middle;

            var right = rest.Select(corner => new Vector3(Math.Abs(corner.X), corner.Y, corner.Z)).ToArray();
            var feet = right.Where(corner => corner.Y < _ground + .05f * _height && corner.X > .25f * _width && corner.Z > _middle - 1.1f * _depth - .05f * _height).ToArray();
            if (feet.Length < 3) feet = right.Where(corner => corner.Y < _ground + .12f * _height).ToArray();
            var beside = feet.Average(corner => corner.X);
            _toe = new Vector3(beside, _ground + .012f * _height, feet.Max(corner => corner.Z));
            _heel = new Vector3(beside, _ground + .012f * _height, feet.Min(corner => corner.Z));

            var hands = right.Where(corner => corner.Y > _crotch + .05f * _height && corner.Y < _ground + .93f * _height && corner.Z > _middle - 1.6f * _depth).ToArray();
            if (hands.Length == 0) hands = right;
            float Out(Vector3 corner) => corner.X - .35f * (corner.Y - _ground) + .25f * (corner.Z - _middle);
            var hand = hands.Aggregate((one, other) => Out(other) > Out(one) ? other : one);
            _hand = Average(hands.Where(corner => Vector3.Distance(corner, hand) < .05f * _height));
        }

        /// <summary>The joints of this body. `game` measures the game's body, and `joints` are where that one turns.</summary>
        internal Vector3[] Guess(BodyMeasures game, Vector3[] joints)
        {
            var made = new Vector3[Limbs.Joints];
            var size = _height / game._height;
            Vector3 From(Joint joint) => joints[(int)joint];
            void Put(Joint joint, Vector3 at) => made[(int)joint] = at;
            foreach (var joint in new[] { Joint.Hip, Joint.Waist, Joint.Neck, Joint.ShoulderPlus, Joint.ThighPlus, Joint.TailRoot }) Put(joint, Inside(game.Trunk(From(joint))));
            Put(Joint.Nose, _nose + (From(Joint.Nose) - game._nose) * size);
            Put(Joint.TailEnd, _tail + (From(Joint.TailEnd) - game._tail) * size);
            Put(Joint.AnklePlus, _heel + (From(Joint.AnklePlus) - game._heel) * size);
            Put(Joint.ToesPlus, _toe + (From(Joint.ToesPlus) - game._toe) * size);
            Chain(From(Joint.ShoulderPlus), game._hand, made[(int)Joint.ShoulderPlus], _hand, Joint.ElbowPlus, Joint.WristPlus, Joint.FingersPlus);
            Chain(From(Joint.ThighPlus), From(Joint.AnklePlus), made[(int)Joint.ThighPlus], made[(int)Joint.AnklePlus], Joint.KneePlus);
            Chain(From(Joint.TailRoot), From(Joint.TailEnd), made[(int)Joint.TailRoot], made[(int)Joint.TailEnd], Joint.TailMiddle);
            for (var joint = (int)Joint.ShoulderPlus; joint <= (int)Joint.ToesPlus; joint++) made[joint + 8] = made[joint] * Other;
            return made;

            // Each keeps its place along the line from the root to the end of its limb, and beside it.
            void Chain(Vector3 root, Vector3 end, Vector3 newRoot, Vector3 newEnd, params Joint[] between)
            {
                var (way, newWay) = (end - root, newEnd - newRoot);
                var turn = BodyCopy.Between(way, newWay);
                var longer = Math.Min(newWay.Length() / way.Length(), 1.2f * size);
                foreach (var joint in between)
                {
                    var part = Vector3.Dot(From(joint) - root, way) / way.LengthSquared();
                    Put(joint, newRoot + part * newWay + Vector3.Transform(From(joint) - root - part * way, turn) * longer);
                }
            }
        }

        private float HeightAt(float level) => _crotch + level * (_ground + _height - _crotch);

        /// <summary>Where a place lies in the trunk: beside, how high, and how far to the front.</summary>
        private Vector3 Trunk(Vector3 at)
        {
            var level = (at.Y - _crotch) / (_ground + _height - _crotch);
            return new Vector3(at.X / _width, level, (at.Z - Along(_centers, level)) / Along(_depths, level));
        }

        private Vector3 Inside(Vector3 trunk) => new Vector3(trunk.X * _width, HeightAt(trunk.Y), Along(_centers, trunk.Y) + trunk.Z * Along(_depths, trunk.Y));

        private static float Along(float[] line, float level)
        {
            var at = Math.Clamp(level, 0f, 1f) * (Levels - 1);
            var first = Math.Min((int)at, Levels - 2);
            return line[first] + (line[first + 1] - line[first]) * (at - first);
        }

        private static void Fill(float[] line, List<int> known)
        {
            var given = line.ToArray();
            for (var i = 0; i < line.Length; i++)
            {
                if (known.Contains(i)) continue;
                var before = known.Where(one => one < i).DefaultIfEmpty(-1).Max();
                var after = known.Where(one => one > i).DefaultIfEmpty(-1).Min();
                line[i] = before < 0 ? given[after] : after < 0 ? given[before] : given[before] + (given[after] - given[before]) * (i - before) / (after - before);
            }
        }

        private static Vector3 Average(IEnumerable<Vector3> places)
        {
            var all = places.ToList();
            return all.Aggregate(Vector3.Zero, (sum, one) => sum + one) / all.Count;
        }

        /// <summary>The lines where a plane cuts the skin.</summary>
        private static List<(Vector3 From, Vector3 To)> Cut(Vector3[] rest, IReadOnlyList<int> triangles, Func<Vector3, float> above)
        {
            var lines = new List<(Vector3, Vector3)>();
            var far = rest.Select(above).ToArray();
            for (var t = 0; t + 2 < triangles.Count; t += 3)
            {
                Vector3? first = null;
                for (var k = 0; k < 3; k++)
                {
                    var (a, b) = (triangles[t + k], triangles[t + (k + 1) % 3]);
                    if (far[a] > 0f == far[b] > 0f) continue;
                    var place = Vector3.Lerp(rest[a], rest[b], far[a] / (far[a] - far[b]));
                    if (first is { } start) lines.Add((start, place));
                    else first = place;
                }
            }

            return lines;
        }

        private static List<float> Depths(List<(Vector3 From, Vector3 To)> side, float height) => side.Where(line => line.From.Y > height != line.To.Y > height)
            .Select(line => line.From.Z + (line.To.Z - line.From.Z) * (height - line.From.Y) / (line.To.Y - line.From.Y)).ToList();
    }
}
