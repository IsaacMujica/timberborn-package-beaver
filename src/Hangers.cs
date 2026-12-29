using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace BeaverKit
{
    /// <summary>
    /// Where hats, backpacks and tools go on a new body. The game hangs them on bones of its own body, so for each frame that place is carried over: on top of the
    /// new head, behind the new back and between the new hands, and as much bigger or smaller as these are. All plain numbers.
    /// </summary>
    internal sealed class Hangers
    {
        internal const string Head = "#Head", Teeth = "#Teeth", Back = "#Backpack", Hands = "#CarriedInHands";

        private readonly NewBody _body;
        private readonly MovedBody _game;
        private readonly BodyFile _file;
        private readonly (Vector3 Game, Vector3 New, float Size) _head, _back, _teeth;
        private readonly float _size;

        internal Hangers(MovedBody game, NewBody body, BodyFile file)
        {
            (_game, _body, _file) = (game, body, file);
            _size = body.Height / game.Height;
            _head = Pair(Top(game.Rest, game.LimbOf), Top(body.Rest, body.LimbOf), Joint.Neck);
            _back = Pair(Behind(game.Rest, game.LimbOf, game.Seen), Behind(body.Rest, body.LimbOf, body.Stance), Joint.Waist);
            _teeth = (game.Seen[(int)Joint.Nose], body.Stance[(int)Joint.Nose], _head.Size);
        }

        internal Vector3 TopOfHead => _head.New;

        internal float HeadSize => _head.Size;

        /// <summary>Where the game's own adult has its hands' bone at rest.</summary>
        private static readonly Vector3 HandsAtRest = new Vector3(.0958f, .1881f, .0822f);

        private static readonly int[] OnHead = { (int)Limb.Head }, OnBack = { (int)Limb.Chest }, InHands = { (int)Limb.HandPlus, (int)Limb.HandMinus };

        /// <summary>The limbs that Where needs for this part.</summary>
        internal static int[] LimbsOf(string part) => part == Hands ? InHands : part == Back ? OnBack : OnHead;

        internal static bool Knows(string part) => part is Head or Teeth or Back or Hands;

        /// <summary>`place` and `turn` are where the game has it in this frame, and `fit` how the game's limbs are turned then.</summary>
        internal (Vector3 Place, Quaternion Turn, float Size) Where(string part, Vector3 place, Quaternion turn, (Quaternion Turn, Vector3 Shift)[] fit, Vector3[] joints, Quaternion[] turns)
        {
            if (part == Hands)
            {
                var (theirs, ours) = (Vector3.Zero, Vector3.Zero);
                foreach (var hand in InHands)
                {
                    var (from, to) = (Limbs.All[hand].From, Limbs.All[hand].To);
                    var middle = (_game.Seen[(int)from] + _game.Seen[(int)to]) / 2f;
                    theirs += (Vector3.Transform(middle, fit[hand].Turn) + fit[hand].Shift) / 2f;
                    ours += (joints[hand] + Vector3.Transform((_body.Points[(int)to] - _body.Points[(int)from]) / 2f, turns[hand])) / 2f;
                }

                var moved = _file.Hands.Position;
                if (_body.Spots.TryGetValue(Hands, out var asked)) moved += asked - Middle(_body.Points) - _size * (HandsAtRest - Middle(_game.Seen));
                return (ours + _size * (place - theirs) + moved, turn, _size * _file.Hands.Size);
            }

            var limb = (int)(part == Back ? Limb.Chest : Limb.Head);
            var (game, own, size) = part == Back ? _back : part == Teeth ? _teeth : _head;
            var (more, larger) = part == Back ? _file.Backpack : part == Teeth ? (Vector3.Zero, 1f) : _file.Hat;
            var back = Quaternion.Conjugate(fit[limb].Turn);
            var atRest = _body.Spots.TryGetValue(part, out var spot) ? spot + more : own + size * (Vector3.Transform(place - fit[limb].Shift, back) - game) + more;
            return (joints[limb] + Vector3.Transform(atRest - _body.Points[(int)Limbs.All[limb].From], turns[limb]), Quaternion.Normalize(turns[limb] * back * turn), size * larger);
        }

        private static Vector3 Middle(Vector3[] points) => (points[(int)Joint.WristPlus] + points[(int)Joint.FingersPlus] + points[(int)Joint.WristMinus] + points[(int)Joint.FingersMinus]) / 4f;

        private (Vector3, Vector3, float) Pair((Vector3 Place, float Wide)? game, (Vector3 Place, float Wide)? own, Joint joint) =>
            game is { } one && own is { } other ? (one.Place, other.Place, Math.Clamp(other.Wide / one.Wide, .2f, 5f)) : (_game.Seen[(int)joint], _body.Stance[(int)joint], _size);

        /// <summary>The top of the head between the ears.</summary>
        private static (Vector3, float)? Top(Vector3[] rest, int[] limbOf)
        {
            var head = Of(rest, limbOf, Limb.Head);
            if (head.Count < 4) return null;
            // The ears stand out, so the width is that of the lower half.
            var (low, high) = (head.Min(one => one.Y), head.Max(one => one.Y));
            var wide = Wide(head.Where(one => one.Y < (low + high) / 2f));
            var middle = head.Where(one => Math.Abs(one.X) < .25f * wide).ToList();
            if (middle.Count == 0) middle = head;
            var top = middle.Max(one => one.Y);
            return (new Vector3(0f, top, middle.Where(one => one.Y > top - .25f * (top - low)).Average(one => one.Z)), wide);
        }

        /// <summary>The middle of the back.</summary>
        private static (Vector3, float)? Behind(Vector3[] rest, int[] limbOf, Vector3[] joints)
        {
            var trunk = Of(rest, limbOf, Limb.Chest);
            trunk.AddRange(Of(rest, limbOf, Limb.Pelvis));
            if (trunk.Count < 4) return null;
            var (waist, neck) = (joints[(int)Joint.Waist], joints[(int)Joint.Neck]);
            var (height, room) = ((waist.Y + neck.Y) / 2f, .3f * Math.Abs(neck.Y - waist.Y) + .02f);
            var near = trunk.Where(one => Math.Abs(one.Y - height) < room).ToList();
            if (near.Count < 3) near = trunk;
            var wide = Wide(near);
            var middle = near.Where(one => Math.Abs(one.X) < .35f * wide).ToList();
            return (new Vector3(0f, height, (middle.Count > 0 ? middle : near).Min(one => one.Z)), wide);
        }

        private static List<Vector3> Of(Vector3[] rest, int[] limbOf, Limb limb) => rest.Where((_, v) => limbOf[v] == (int)limb).ToList();

        private static float Wide(IEnumerable<Vector3> corners) => Math.Max(corners.Select(one => one.X).DefaultIfEmpty().Max() - corners.Select(one => one.X).DefaultIfEmpty().Min(), .02f);
    }
}
