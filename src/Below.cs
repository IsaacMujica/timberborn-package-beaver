using System;
using System.Linq;
using System.Numerics;

namespace BeaverKit
{
    internal sealed partial class ActionPose
    {
        /// <summary>One foot: moved by `By`, toes down by `Toes` degrees, and how much of the step in the game's clip is left.</summary>
        internal struct Step
        {
            internal Vector3 By;
            internal float Toes, Swing;
        }

        internal sealed class BelowWish
        {
            internal Step Right, Left;
            /// <summary>In degrees: up, to the +x side, and tilted.</summary>
            internal Vector3 Tail;
            /// <summary>Moves all but the legs.</summary>
            internal Vector3 Body;
        }

        /// <summary>Legs and tail of one body. They are bent before the rest, so that the arms and the head follow.</summary>
        private sealed class Below
        {
            private readonly float _size;
            private readonly float[] _right, _left, _tail, _paddle;
            private readonly int[] _rightFoot, _leftFoot, _joint;
            private readonly Vector3 _rightUsual, _leftUsual;

            internal Below(Body body, Vector3[] rest, Vector3[] moved)
            {
                var size = _size = body.Scale;
                var leg = body.Leg ?? rest.Select(at => Smooth(-at.Y, -.15f * size, -.085f * size) * Smooth(Math.Abs(at.X), .03f * size, .055f * size) * Smooth(at.Z, -.17f * size, -.13f * size)).ToArray();
                _right = leg.Select((share, k) => rest[k].X > 0f ? share : 0f).ToArray();
                _left = leg.Select((share, k) => rest[k].X < 0f ? share : 0f).ToArray();
                _tail = body.TailShare ?? rest.Select(at => Smooth(-at.Z, .17f * size, .24f * size)).ToArray();
                _paddle = body.Paddle ?? rest.Select(at => Smooth(-at.Z, .28f * size, .42f * size)).ToArray();
                _rightFoot = Which(_right, .95f);
                _leftFoot = Which(_left, .95f);
                _joint = Enumerable.Range(0, rest.Length).Where(k => _tail[k] > .5f && Math.Abs(rest[k].Z + (body.Paddle == null ? .33f : .28f) * size) < .03f * size).ToArray();
                if (_rightFoot.Length < 5 || _leftFoot.Length < 5 || _joint.Length < 3) throw new InvalidOperationException("the legs or the tail are not where they were");
                _rightUsual = Usual(_rightFoot);
                _leftUsual = Usual(_leftFoot);

                Vector3 Usual(int[] foot)
                {
                    var frames = moved.Length / rest.Length;
                    var sum = Vector3.Zero;
                    for (var frame = 0; frame < frames; frame++) foreach (var k in foot) sum += rest[k] + moved[frame * rest.Length + k];
                    return sum / (frames * foot.Length);
                }
            }

            internal void Bend(BelowWish wish, Vector3[] places, Quaternion[] turns)
            {
                Leg(wish.Right, _right, _rightFoot, _rightUsual, places, turns);
                Leg(wish.Left, _left, _leftFoot, _leftUsual, places, turns);
                if (wish.Body != Vector3.Zero) for (var k = 0; k < places.Length; k++) places[k] += wish.Body * _size * (1f - _right[k] - _left[k]);
                if (wish.Tail == Vector3.Zero) return;
                // The flat end bends more than the root.
                Around(new Vector3(0f, .1f, -.2f) * _size + wish.Body * _size, Turned(.6f), _tail, places, turns);
                Around(Middle(_joint, places), Turned(.4f), _paddle, places, turns);

                Quaternion Turned(float share) => Turn(wish.Tail.X * share, -wish.Tail.Y * share, wish.Tail.Z * share);
            }

            private void Leg(Step step, float[] leg, int[] foot, Vector3 usual, Vector3[] places, Quaternion[] turns)
            {
                var by = step.By * _size;
                if (step.Swing != 1f)
                {
                    var off = Middle(foot, places) - usual;
                    by += new Vector3(off.X, 0f, off.Z) * (step.Swing - 1f);
                }

                if (by != Vector3.Zero) for (var k = 0; k < places.Length; k++) places[k] += by * leg[k];
                if (step.Toes == 0f) return;
                // On the toes or on the heel, whichever stays on the ground.
                var tip = foot.Select(k => places[k]).Aggregate((one, other) => one.Z * step.Toes > other.Z * step.Toes ? one : other);
                Around(tip, Turn(step.Toes, 0f, 0f), leg, places, turns);
            }

            private static void Around(Vector3 point, Quaternion turn, float[] share, Vector3[] places, Quaternion[] turns)
            {
                for (var k = 0; k < places.Length; k++)
                {
                    if (share[k] <= 0f) continue;
                    places[k] = Vector3.Lerp(places[k], Vector3.Transform(places[k] - point, turn) + point, share[k]);
                    turns[k] = Quaternion.Lerp(turns[k], turn * turns[k], share[k]);
                }
            }

            private static int[] Which(float[] share, float least) => Enumerable.Range(0, share.Length).Where(k => share[k] > least).ToArray();

            private static Vector3 Middle(int[] which, Vector3[] places) => which.Aggregate(Vector3.Zero, (sum, k) => sum + places[k]) / which.Length;
        }
    }
}
