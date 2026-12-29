using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace BeaverKit
{
    internal sealed partial class ActionPose
    {
        internal sealed partial class Body
        {
            /// <summary>Only for a bot, whose legs and tail are parts of their own. Null for beavers.</summary>
            internal float[] Leg { get; private set; }

            internal float[] TailShare { get; private set; }

            internal float[] Paddle { get; private set; }

            /// <summary>
            /// The bots of both factions are put together from about forty stiff parts that sit at the same places. So every part belongs whole to the head,
            /// an arm, a leg or the tail, and nothing stretches. Null when it isn't such a body.
            /// </summary>
            private static Body BotOf(Vector3[] rest, int[] triangles)
            {
                if (triangles == null || triangles.Length == 0) return null;
                var parts = Limbs.Pieces(rest, triangles);
                if (parts.Count(part => part.Length >= 8) < 25) return null;
                var count = rest.Length;
                var body = new Body
                {
                    Scale = 1f, Hip = new Vector3(0f, .29f, .02f), Neck = new Vector3(0f, .455f, .13f), Middle = new Vector3(0f, .28f, .03f),
                    Shoulder = new Vector3(.12f, .37f, .072f), Elbow = new Vector3(.193f, .317f, .073f), Fingers = new Vector3(.298f, .198f, .083f),
                    Mouth = new Vector3(0f, .442f, .275f), Brow = new Vector3(0f, .555f, .24f), Chest = new Vector3(0f, .34f, .225f),
                    Arm = new float[count], Lower = new float[count], Head = new float[count], Upper = new float[count], Leg = new float[count], TailShare = new float[count], Paddle = new float[count]
                };
                var kinds = new Dictionary<string, int>();
                foreach (var part in parts)
                {
                    var middle = part.Aggregate(Vector3.Zero, (sum, k) => sum + rest[k]) / part.Length;
                    var side = Math.Abs(middle.X);
                    var (kind, shares) = middle.Y > .42f ? ("head", new[] { body.Head, body.Upper })
                        : middle.Z < -.14f ? middle.Z < -.28f ? ("tail", new[] { body.TailShare, body.Paddle }) : ("tail", new[] { body.TailShare })
                        : side > .19f && middle.Y > .15f ? ("hand", new[] { body.Arm, body.Lower, body.Upper })
                        : side > .12f && middle.Y > .3f ? ("arm", new[] { body.Arm, body.Upper })
                        : side > .1f ? ("leg", new[] { body.Leg })
                        : middle.Y > .3f ? ("torso", new[] { body.Upper }) : ("hip", Array.Empty<float[]>());
                    kinds[kind] = kinds.TryGetValue(kind, out var before) ? before + 1 : 1;
                    foreach (var share in shares) foreach (var k in part) share[k] = 1f;
                }

                if (new[] { "head", "tail", "hand", "arm", "leg", "torso", "hip" }.Any(kind => !kinds.ContainsKey(kind)) || kinds["arm"] % 2 != 0 || kinds["leg"] % 2 != 0) return null;
                body.Torso = Of(k => body.Upper[k] > 0f && body.Head[k] == 0f && body.Arm[k] == 0f);
                body.Skull = Of(k => body.Head[k] > 0f);
                body.RightHand = Of(k => body.Lower[k] > 0f && rest[k].X > .28f);
                body.LeftHand = Of(k => body.Lower[k] > 0f && rest[k].X < -.28f);
                return body.Torso.Count > 40 && body.Skull.Count > 100 && body.RightHand.Count > 20 && body.LeftHand.Count > 20 ? body : null;

                Corners Of(Func<int, bool> which) => new Corners(rest, Enumerable.Range(0, count).Where(which).ToArray());
            }
        }
    }
}
