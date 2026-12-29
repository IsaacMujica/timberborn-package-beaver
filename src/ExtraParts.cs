using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace BeaverKit
{
    /// <summary>One chain or tree of bones that the game's beaver doesn't have: a wing, a second tail, one more leg.</summary>
    internal sealed class ExtraPart
    {
        internal string Name;
        internal PartMove Move;
        /// <summary>The limb that carries it.</summary>
        internal Limb On;
        /// <summary>For each bone the one before it, or -1. A bone comes after the one it hangs on.</summary>
        internal int[] Parents;
        internal Vector3[] Heads, Tips;
        /// <summary>Only for Step: the limb that each bone copies.</summary>
        internal Limb[] Like;
        /// <summary>For each corner the bones of this part that move it.</summary>
        internal readonly Dictionary<int, List<(int Bone, float Share)>> Held = new Dictionary<int, List<(int, float)>>();

        internal ExtraPart Changed(Func<Vector3, Vector3> shape) => Copy(Heads.Select(shape).ToArray(), Tips.Select(shape).ToArray());

        private ExtraPart Copy(Vector3[] heads, Vector3[] tips)
        {
            var part = new ExtraPart { Name = Name, Move = Move, On = On, Parents = Parents, Heads = heads, Tips = tips, Like = Like };
            foreach (var (corner, held) in Held) part.Held[corner] = held;
            return part;
        }
    }

    /// <summary>Moves the extra parts of a body in one animation. All plain numbers.</summary>
    internal static class ExtraParts
    {
        private const float Second = 24f;

        /// <summary>The moves in which nothing but the air or the water carries the beaver.</summary>
        private static readonly string[] Free = { "jump", "fall", "fly", "zipline", "swim", "float", "dive" }, Lively = { "danc", "exerc", "run", "play", "cheer" }, Quiet = { "sleep", "death", "dead", "dying", "A-pose" };

        internal static void Move(NewBody body, string clip, bool looped, Copied made)
        {
            foreach (var part in body.Extras) Move(body, part, clip, looped, made);
        }

        private static void Move(NewBody body, ExtraPart part, string clip, bool looped, Copied made)
        {
            var (count, on) = (made.Places.Length, (int)part.On);
            var root = body.Points[(int)Limbs.All[on].From];
            var swing = part.Move is PartMove.Hang or PartMove.Sway ? Swing(part, looped, made, root) : null;
            var spread = Spread(clip);
            var allTurns = new Quaternion[count][];
            for (var f = 0; f < count; f++)
            {
                var turns = allTurns[f] = new Quaternion[part.Heads.Length];
                for (var b = 0; b < turns.Length; b++)
                {
                    var before = part.Parents[b] < 0 ? made.Turns[f][on] : turns[part.Parents[b]];
                    turns[b] = part.Move switch
                    {
                        PartMove.Step => made.Turns[f][(int)part.Like[b]],
                        PartMove.Flap or PartMove.Fold => before * Wing(part, b, part.Move == PartMove.Fold ? (0f, 0f, 1f) : spread, f, count, looped),
                        PartMove.Still => before,
                        _ => swing[f][b]
                    };
                }
            }

            // A leg goes where the others go. Anything else lies on the ground when it would reach through it.
            if (part.Move != PartMove.Step && (made.Stands || !Is(clip, Free))) LieDown(body, part, made, root, allTurns);
            for (var f = 0; f < count; f++)
            {
                var (carrier, joint, turns) = (made.Turns[f][on], made.Joints[f][on], allTurns[f]);
                var heads = HeadsOf(part, joint, carrier, root, turns);
                foreach (var (corner, held) in part.Held)
                {
                    var (place, turn, whole) = (made.Places[f][corner], made.Turned[f][corner], 0f);
                    var rest = body.Rest[corner];
                    var with = joint + Vector3.Transform(rest - root, carrier);
                    Quaternion sum = default;
                    foreach (var (bone, share) in held)
                    {
                        place += share * (heads[bone] + Vector3.Transform(rest - part.Heads[bone], turns[bone]) - with);
                        sum += turns[bone] * (Quaternion.Dot(turns[bone], turns[held[0].Bone]) < 0f ? -share : share);
                        whole += share;
                    }

                    made.Places[f][corner] = place;
                    // The surface was turned with the carrier. What the part turns on top of that is added by its share.
                    var more = Quaternion.Normalize(sum) * Quaternion.Conjugate(carrier);
                    made.Turned[f][corner] = Quaternion.Normalize(Quaternion.Slerp(Quaternion.Identity, more, Math.Min(whole, 1f)) * turn);
                }
            }
        }

        private static Vector3[] HeadsOf(ExtraPart part, Vector3 joint, Quaternion carrier, Vector3 root, Quaternion[] turns)
        {
            var heads = new Vector3[turns.Length];
            for (var b = 0; b < heads.Length; b++)
            {
                var parent = part.Parents[b];
                heads[b] = parent < 0 ? joint + Vector3.Transform(part.Heads[b] - root, carrier) : heads[parent] + Vector3.Transform(part.Heads[b] - part.Heads[parent], turns[parent]);
            }

            return heads;
        }

        private static void LieDown(NewBody body, ExtraPart part, Copied made, Vector3 root, Quaternion[][] turns)
        {
            var (count, on) = (turns.Length, (int)part.On);
            // A beaver that sits on something is lower than the ground in its animation, and so is what it sits on.
            var floors = made.Places.Select(frame => Math.Min(0f, Enumerable.Range(0, frame.Length).Where(v => body.LimbOf[v] >= 0).Min(v => frame[v].Y)) - .004f * body.Height).ToArray();
            for (var b = 0; b < part.Heads.Length; b++)
            {
                var own = part.Held.Where(one => one.Value.Where(held => held.Bone == b).Sum(held => held.Share) > .5f).Select(one => body.Rest[one.Key] - part.Heads[b]).ToArray();
                if (own.Length == 0) continue;
                var bends = new (Vector3 Axis, float Angle)[count];
                for (var f = 0; f < count; f++)
                {
                    var head = HeadsOf(part, made.Joints[f][on], made.Turns[f][on], root, turns[f])[b];
                    bends[f] = BodyCopy.Bend(own.Select(corner => Vector3.Transform(corner, turns[f][b])).ToArray(), floors[f] - head.Y);
                }

                var angles = BodyCopy.Eased(bends);
                for (var f = 0; f < count; f++) if (angles[f] > 1e-4f) turns[f][b] = Quaternion.Normalize(Quaternion.CreateFromAxisAngle(bends[f].Axis, angles[f]) * turns[f][b]);
            }
        }

        private static bool Is(string clip, string[] words) => words.Any(word => clip.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0);

        /// <summary>How far a wing goes up and down in degrees, how many times a second, and how far it is folded.</summary>
        private static (float Degrees, float Beats, float Folded) Spread(string clip)
        {
            if (Is(clip, Quiet)) return (0f, 0f, 1f);
            if (Is(clip, Free)) return (32f, 2.5f, 0f);
            if (Is(clip, Lively)) return (22f, 2f, .3f);
            return clip.IndexOf("walk", StringComparison.OrdinalIgnoreCase) >= 0 ? (5f, 1.5f, .9f) : (2.5f, .35f, .92f);
        }

        /// <summary>In the space of the body at rest. The outer half of a wing comes a little later than the inner one.</summary>
        private static Quaternion Wing(ExtraPart part, int bone, (float Degrees, float Beats, float Folded) spread, int frame, int count, bool looped)
        {
            var side = part.Tips[part.Tips.Length - 1].X < part.Heads[0].X ? -1f : 1f;
            // Folded, every bone lies along the back, towards the tail.
            Quaternion Fold(int one) => Quaternion.Slerp(Quaternion.Identity, BodyCopy.Between(part.Tips[one] - part.Heads[one], new Vector3(side * .25f, -.8f, -.55f)), spread.Folded);
            var folded = Fold(bone);
            var unfolded = part.Parents[bone] < 0 ? Quaternion.Identity : Quaternion.Conjugate(Fold(part.Parents[bone]));
            if (spread.Degrees <= 0f) return unfolded * folded;
            // A whole number of beats, so that the end meets the beginning.
            var seconds = count / Second;
            var beats = looped ? Math.Max(1f, MathF.Round(spread.Beats * seconds)) : spread.Beats * seconds;
            var late = 0;
            for (var b = part.Parents[bone]; b >= 0; b = part.Parents[b]) late++;
            var angle = MathF.Sin(2f * MathF.PI * beats * frame / count - .7f * late) * spread.Degrees * MathF.PI / 180f;
            return unfolded * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, side * angle) * folded;
        }

        /// <summary>Each bone is a weight on a spring that is late when its carrier turns or moves.</summary>
        private static Quaternion[][] Swing(ExtraPart part, bool looped, Copied made, Vector3 root)
        {
            const int Steps = 4;
            var (count, on, bones) = (made.Places.Length, (int)part.On, part.Heads.Length);
            var turns = Enumerable.Range(0, count).Select(_ => new Quaternion[bones]).ToArray();
            var ways = new Vector3[bones];
            var speeds = new Vector3[bones];
            var before = new Vector3[bones];
            var hang = part.Move == PartMove.Hang;
            var started = false;
            // A loop goes round three times, so that it ends as it began.
            for (var step = 0; step < (looped ? 3 : 1) * count * Steps; step++)
            {
                var at = step / (float)Steps;
                var (f, next, between) = ((int)at % count, looped ? ((int)at + 1) % count : Math.Min((int)at + 1, count - 1), at - (int)at);
                var carrier = Quaternion.Slerp(made.Turns[f][on], made.Turns[next][on], between);
                var joint = Vector3.Lerp(made.Joints[f][on], made.Joints[next][on], between);
                var own = new Quaternion[bones];
                var heads = new Vector3[bones];
                for (var b = 0; b < bones; b++)
                {
                    var parent = part.Parents[b];
                    var above = parent < 0 ? carrier : own[parent];
                    heads[b] = parent < 0 ? joint + Vector3.Transform(part.Heads[b] - root, carrier) : heads[parent] + Vector3.Transform(part.Heads[b] - part.Heads[parent], above);
                    var rest = part.Tips[b] - part.Heads[b];
                    var length = Math.Max(rest.Length(), .01f);
                    var kept = Vector3.Transform(rest / length, above);
                    var wanted = hang ? Vector3.Normalize(kept * .15f - Vector3.UnitY) : kept;
                    if (!started) (ways[b], before[b]) = (wanted, heads[b]);
                    var time = 1f / (Second * Steps);
                    // The end stays behind when the root is moved.
                    var way = ways[b] - Clamped((heads[b] - before[b]) / length, .2f);
                    before[b] = heads[b];
                    var (stiff, damped) = hang ? (60f, 5f) : (160f, 9f);
                    speeds[b] += time * (stiff * (wanted - way) - damped * speeds[b]);
                    way += time * speeds[b];
                    way = way.LengthSquared() < 1e-6f ? wanted : Vector3.Normalize(way);
                    // Never so far that the part goes through the body.
                    var most = hang ? 1.2f : .7f;
                    var angle = MathF.Acos(Math.Clamp(Vector3.Dot(way, wanted), -1f, 1f));
                    if (angle > most) way = Vector3.Transform(wanted, Quaternion.Slerp(Quaternion.Identity, BodyCopy.Between(wanted, way), most / angle));
                    ways[b] = way;
                    own[b] = Quaternion.Normalize(BodyCopy.Between(kept, way) * above);
                }

                started = true;
                if (step % Steps == 0) turns[f] = own;
            }

            return turns;
        }

        private static Vector3 Clamped(Vector3 way, float most) => way.Length() is var length && length > most ? way * (most / length) : way;
    }
}
