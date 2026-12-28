using System;
using System.Linq;
using System.Numerics;

namespace BeaverKit
{
    /// <summary>
    /// The pose of an adult beaver that pulls something: the legs and tail of the game's own walk, the body leaning into it, and both arms stretched
    /// back at the sides. Only numbers, so it can be checked without the game. The model looks to +z, +y is up, and its feet are at 0.
    /// </summary>
    internal static class PullPose
    {
        /// <summary>Where the hands are, from the feet of the beaver: x for the one on the +x side, the other one mirrored. Shafts and ropes begin here.</summary>
        internal static readonly Vector3 Hand = new Vector3(.14f, .21f, -.08f);

        private const float Lean = 17f * Degree;
        private const float Sway = 4f * Degree;
        private const float Degree = MathF.PI / 180f;
        private static readonly Vector3 Hip = new Vector3(0f, .15f, -.04f);
        private static readonly Quaternion Unlean = Turn(-Lean);

        // Joints of the +x arm in the rest pose.
        private static readonly Vector3 Shoulder = new Vector3(.1f, .355f, .02f), Elbow = new Vector3(.168f, .285f, -.035f), Fingers = new Vector3(.222f, .21f, .085f);

        /// <summary>
        /// Bends every frame in place. `moved` holds how far each corner is from its rest place and `turned` how its surface is turned, frame after frame;
        /// `flat` is the turn in the rest pose. False, and nothing is changed, when this isn't the body that the numbers here were made for.
        /// </summary>
        internal static bool Bend(Vector3[] rest, Quaternion[] flat, Vector3[] moved, Quaternion[] turned)
        {
            var count = rest.Length;
            if (count == 0 || flat.Length != count || moved.Length != turned.Length || moved.Length < count || moved.Length % count != 0) return false;
            var arm = rest.Select(ArmPart).ToArray();
            var torso = Enumerable.Range(0, count).Where(k => rest[k].Y > .3f && rest[k].Y < .4f && Math.Abs(rest[k].X) < .08f).ToArray();
            if (torso.Length < 10 || !LooksRight(rest, arm)) return false;
            var frames = moved.Length / count;
            var middle = Middle(torso, k => rest[k]);
            for (var frame = 0; frame < frames; frame++)
            {
                var start = frame * count;
                var place = Middle(torso, k => rest[k] + moved[start + k]);
                var turn = Quaternion.Normalize(torso.Select(k => Forward(turned[start + k] * Quaternion.Conjugate(flat[k]))).Aggregate((a, b) => a + b));
                var phase = 2f * MathF.PI * frame / frames;
                var right = new Arm(1f, turn, Sway * MathF.Sin(phase));
                var left = new Arm(-1f, turn, -Sway * MathF.Sin(phase));
                for (var k = 0; k < count; k++)
                {
                    var at = rest[k] + moved[start + k];
                    var way = turned[start + k];
                    if (arm[k] > 0f)
                    {
                        var (held, bent) = (rest[k].X > 0f ? right : left).Move(rest[k]);
                        at = Vector3.Lerp(at, Vector3.Transform(held - middle, turn) + place, arm[k]);
                        way = Quaternion.Lerp(way, turn * bent * flat[k], arm[k]);
                    }

                    var share = Math.Max(arm[k], Smooth(rest[k].Y, .1f, .32f) * Smooth(rest[k].Z, -.2f, -.1f));
                    var lean = Turn(Lean * share);
                    moved[start + k] = Vector3.Transform(at - Hip, lean) + Hip - rest[k];
                    turned[start + k] = lean * way;
                }
            }

            return true;
        }

        /// <summary>What hangs on the upper body leans with it: the head with its hat, the backpack.</summary>
        internal static (Vector3 Place, Quaternion Turn) LeanWhole(Vector3 place, Quaternion turn) => (Vector3.Transform(place - Hip, Turn(Lean)) + Hip, Turn(Lean) * turn);

        /// <summary>1 for a corner of an arm, 0 for the rest of the body, between them at the shoulder. Below the arm come the thighs, so the limit falls outwards.</summary>
        private static float ArmPart(Vector3 rest)
        {
            var side = Math.Abs(rest.X);
            var limit = side < .15f ? Between(side, .09f, .15f, .33f, .235f) : Between(side, .15f, .19f, .235f, .165f);
            return Smooth(side, .085f, .125f) * Smooth(rest.Y, limit - .01f, limit + .01f);
        }

        private static bool LooksRight(Vector3[] rest, float[] arm)
        {
            var height = rest.Max(corner => corner.Y);
            var right = rest.Where((corner, k) => corner.X > 0f && arm[k] > .5f).ToArray();
            var left = rest.Where((corner, k) => corner.X < 0f && arm[k] > .5f).ToArray();
            return height > .48f && height < .58f && right.Length > 20 && left.Length > 20 && Near(right, 1f) && Near(left, -1f);
        }

        /// <summary>The outermost corners are the hand.</summary>
        private static bool Near(Vector3[] arm, float side)
        {
            var reach = arm.Max(corner => corner.X * side);
            var hand = arm.Where(corner => corner.X * side > reach - .03f).ToArray();
            var middle = Middle(Enumerable.Range(0, hand.Length).ToArray(), k => hand[k]);
            return Vector3.Distance(middle, Mirror(Fingers, side)) < .05f;
        }

        private static Vector3 Middle(int[] which, Func<int, Vector3> at) => which.Aggregate(Vector3.Zero, (sum, k) => sum + at(k)) / which.Length;

        private static Vector3 Mirror(Vector3 point, float side) => new Vector3(point.X * side, point.Y, point.Z);

        private static float Between(float at, float from, float to, float first, float last) => first + (last - first) * Math.Clamp((at - from) / (to - from), 0f, 1f);

        private static float Smooth(float at, float from, float to)
        {
            var part = Math.Clamp((at - from) / (to - from), 0f, 1f);
            return part * part * (3f - 2f * part);
        }

        /// <summary>Forwards for a positive angle.</summary>
        private static Quaternion Turn(float angle) => new Quaternion(MathF.Sin(angle / 2f), 0f, 0f, MathF.Cos(angle / 2f));

        /// <summary>The same turn, written with a positive last number, so that turns can be added up.</summary>
        private static Quaternion Forward(Quaternion turn) => turn.W < 0f ? Quaternion.Negate(turn) : turn;

        private static Quaternion FromTo(Vector3 from, Vector3 to)
        {
            from = Vector3.Normalize(from);
            to = Vector3.Normalize(to);
            return Quaternion.Normalize(new Quaternion(Vector3.Cross(from, to), 1f + Vector3.Dot(from, to)));
        }

        /// <summary>One arm in one frame: the upper part turns at the shoulder, the lower part at the elbow.</summary>
        private readonly struct Arm
        {
            private readonly Vector3 _shoulder, _elbow, _bentElbow;
            private readonly Quaternion _upper, _lower;

            internal Arm(float side, Quaternion body, float sway)
            {
                _shoulder = Mirror(Shoulder, side);
                _elbow = Mirror(Elbow, side);
                // The wanted directions are those of the finished picture, so the lean and the turn of the body are taken out first.
                var undo = Quaternion.Conjugate(body) * Unlean * Turn(sway);
                _upper = FromTo(_elbow - _shoulder, Vector3.Transform(new Vector3(.4f * side, -.75f, -.5f), undo));
                _lower = FromTo(Mirror(Fingers, side) - _elbow, Vector3.Transform(new Vector3(-.05f * side, -.5f, -.85f), undo));
                _bentElbow = Vector3.Transform(_elbow - _shoulder, _upper) + _shoulder;
            }

            internal (Vector3 Place, Quaternion Turn) Move(Vector3 rest)
            {
                var lower = Smooth(Math.Abs(rest.X), .16f, .19f);
                var upperPlace = Vector3.Transform(rest - _shoulder, _upper) + _shoulder;
                var lowerPlace = Vector3.Transform(rest - _elbow, _lower) + _bentElbow;
                return (Vector3.Lerp(upperPlace, lowerPlace, lower), Quaternion.Lerp(_upper, _lower, lower));
            }
        }
    }
}
