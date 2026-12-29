using System;
using System.Linq;
using System.Numerics;

namespace BeaverKit
{
    /// <summary>
    /// The poses of beavers that do something at a building. Each one takes a clip of the game (standing, sitting, floating) for the legs, the tail and
    /// the breathing, and adds arms, head and body of its own. Only numbers, so it can be checked without the game. The model looks to +z, +y is up, its
    /// feet are at 0, and "right" is the +x side. All lengths are those of an adult; a kit is <see cref="Body.Scale"/> as big.
    /// </summary>
    internal sealed partial class ActionPose
    {
        private const float Degree = MathF.PI / 180f;

        /// <summary>At a post in front of the beaver, with this much room up to it. It doesn't get smaller for a kit.</summary>
        internal const float PostAt = .15f;

        internal static readonly ActionPose[] All =
        {
            // Stands at a post, stretches up and drags the front paws down in turns.
            new ActionPose("Claw", "idle", "ForcedIdle", 72, Claw),
            // Sits in water, scoops it up, washes the face, then both arms.
            new ActionPose("Bathe", "sitting", "Sitting", 144, Bathe),
            // Lies in mud on the back, rolls from side to side and rubs it into the belly.
            new ActionPose("Wallow", "floating", "Floating", 140, Wallow),
            // Sits in the heat with a heavy head, and wipes the brow.
            new ActionPose("Sweat", "sitting", "Sitting", 149, Sweat),
            // Stands, holds food in both paws and nibbles at it.
            new ActionPose("Eat", "idle", "ForcedIdle", 120, Eat)
        };

        private readonly Func<float, Body, Wish> _at;
        private readonly bool _ofFile;

        internal ActionPose(string name, string stock, string stockSwitch, int frames, Func<float, Body, Wish> at, bool ofFile = false)
        {
            Name = name;
            Stock = stock;
            StockSwitch = stockSwitch;
            Frames = frames;
            _at = at;
            _ofFile = ofFile;
        }

        internal string Name { get; }

        /// <summary>The game's clip that it starts from, without the name of the body, and the switch that plays that clip.</summary>
        internal string Stock { get; }

        internal string StockSwitch { get; }

        internal int Frames { get; }

        /// <summary>
        /// The new clip, frame after frame, or null when this isn't a body that the numbers here were made for. `moved` holds how far each corner is from its
        /// rest place in the game's clip and `turned` how its surface is turned; `flat` is the turn in the rest pose. `only` makes a single frame, for someone who drags a hand.
        /// </summary>
        internal Made Make(Vector3[] rest, Quaternion[] flat, Vector3[] moved, Quaternion[] turned, int[] triangles = null, float stockSpeed = 1f, int? only = null)
        {
            var count = rest.Length;
            if (count == 0 || flat.Length != count || moved.Length != turned.Length || moved.Length < count || moved.Length % count != 0) return null;
            var body = Body.Of(rest, triangles);
            if (body == null) return null;
            var stockFrames = moved.Length / count;
            var frames = only == null ? Frames : 1;
            var made = new Made(new Vector3[frames * count], new Quaternion[frames * count], new Bend[frames]);
            var places = new Vector3[count];
            var turns = new Quaternion[count];
            Below below = null;
            for (var frame = 0; frame < frames; frame++)
            {
                var at = only ?? frame;
                var (first, second, part) = Between(at, stockFrames, stockSpeed);
                for (var k = 0; k < count; k++)
                {
                    places[k] = rest[k] + Vector3.Lerp(moved[first * count + k], moved[second * count + k], part);
                    turns[k] = Quaternion.Lerp(turned[first * count + k], turned[second * count + k], part);
                }

                var wish = _at((float)at / Frames, body);
                if (wish.Below != null) below ??= new Below(body, rest, moved);
                if (wish.Below != null) below.Bend(wish.Below, places, turns);
                var bend = made.Bends[frame] = new Bend(body, wish, body.Torso.In(rest, flat, places, turns), body.Skull.In(rest, flat, places, turns),
                    wish.RightFree > 0f ? body.RightHand.In(rest, flat, places, turns) : default, wish.LeftFree > 0f ? body.LeftHand.In(rest, flat, places, turns) : default);
                for (var k = 0; k < count; k++)
                {
                    var (place, way) = bend.Corner(rest[k], places[k], turns[k], flat[k], body.Arm[k], body.Lower[k], body.Head[k], body.Upper[k]);
                    made.Moved[frame * count + k] = place - rest[k];
                    made.Turned[frame * count + k] = way;
                }
            }

            return made;
        }

        /// <summary>
        /// How many times the game's clip runs in one round of ours. A pose from a file counts in seconds, so there the speed at which the game plays its clip
        /// matters. Our own poses are played as fast as the game's clip, which makes up for it.
        /// </summary>
        internal int Rounds(int stockFrames, float stockSpeed) => Math.Max(1, (int)MathF.Round(Frames * (_ofFile ? stockSpeed : 1f) / stockFrames));

        /// <summary>How fast a clip of ours over walking has to play so that the feet keep their pace.</summary>
        internal float StepSpeed(int stockFrames, float stockSpeed) => stockSpeed * Frames / (stockFrames * Rounds(stockFrames, stockSpeed));

        /// <summary>Which two frames of the game's clip belong to this frame. That clip runs a whole number of times, so the end meets the beginning.</summary>
        internal (int First, int Second, float Part) Between(int frame, int stockFrames, float stockSpeed)
        {
            var at = (float)frame * Rounds(stockFrames, stockSpeed) * stockFrames / Frames;
            var first = (int)at;
            return (first % stockFrames, (first + 1) % stockFrames, at - first);
        }

        private static Wish Claw(float t, Body body)
        {
            var sway = MathF.Sin(4f * MathF.PI * t);
            return new Wish
            {
                Lean = Turn(-26f + sway, 0f, 4f * sway),
                Nod = Turn(4f, 5f * sway, 0f),
                Shift = new Vector3(0f, 0f, PostAt - .175f * body.Scale),
                Right = Paw(1f, 0f),
                Left = Paw(-1f, .5f)
            };

            Spot Paw(float side, float late)
            {
                var part = (2f * t + late) % 1f;
                var down = part < .62f ? Smooth(part, 0f, .62f) : 1f - Smooth(part, .62f, 1f);
                var off = part < .62f ? 0f : MathF.Sin(MathF.PI * (part - .62f) / .38f);
                var height = (.5f - .17f * down) * body.Scale;
                return new Spot(Around.Place, new Vector3(.08f * side * body.Scale, height, PostAt - .012f - .05f * off * body.Scale), true);
            }
        }

        private static Wish Bathe(float t, Body body)
        {
            var rub = MathF.Sin(2f * MathF.PI * t * 12f);
            var wish = new Wish { Shift = new Vector3(0f, -.15f, 0f) };
            wish.Right = Way(t, (0f, Water(1f)), (.12f, Scoop(1f)), (.22f, Face(1f)), (.40f, Face(1f)), (.50f, Water(1f)), (.58f, OtherArm(1f, 0f)), (.72f, OtherArm(1f, 1f)), (.80f, Chest(1f)), (.94f, Chest(1f)), (1f, Water(1f)));
            wish.Left = Way(t, (0f, Water(-1f)), (.12f, Scoop(-1f)), (.22f, Face(-1f)), (.40f, Face(-1f)), (.50f, Water(-1f)), (.56f, Held(-1f)), (.74f, Held(-1f)), (.80f, Chest(-1f)), (.94f, Chest(-1f)), (1f, Water(-1f)));
            var washes = Hold(t, .12f, .22f, .40f, .50f);
            wish.Lean = Turn(4f + 6f * washes, 0f, 5f * Hold(t, .50f, .58f, .72f, .80f));
            wish.Nod = Turn(14f * washes + 2f * rub * washes, -18f * Hold(t, .50f, .58f, .72f, .80f), 0f);
            return wish;

            Spot Water(float side) => new Spot(Around.Chest, new Vector3(.10f * side, .23f, .17f));
            Spot Scoop(float side) => new Spot(Around.Chest, new Vector3(.04f * side, .22f, .20f));
            Spot Face(float side) => new Spot(Around.Head, body.Mouth + new Vector3((.062f + .008f * rub) * side, .055f + .022f * rub, -.012f));
            Spot OtherArm(float side, float down) => new Spot(Around.Chest, new Vector3((-.09f - .05f * down) * side, .33f - .05f * down, .13f + .02f * down));
            Spot Held(float side) => new Spot(Around.Chest, new Vector3(.17f * side, .22f, .13f));
            Spot Chest(float side) => new Spot(Around.Chest, new Vector3((.055f + .015f * rub) * side, .29f + .025f * rub * side, .155f));
        }

        private static Wish Wallow(float t, Body body)
        {
            var roll = MathF.Sin(2f * MathF.PI * t);
            var (sin, cos) = (MathF.Sin(10f * MathF.PI * t), MathF.Cos(10f * MathF.PI * t));
            var right = Smooth(roll, .55f, .9f);
            var left = Smooth(-roll, .55f, .9f);
            return new Wish
            {
                Roll = 30f * roll * Degree,
                Lean = Turn(0f, 0f, 7f * MathF.Sin(2f * MathF.PI * t * 2f)),
                Nod = Turn(6f * cos, 10f * roll, 0f),
                Right = Spot.Mix(Belly(1f), Out(1f), left),
                Left = Spot.Mix(Belly(-1f), Out(-1f), right)
            };

            Spot Belly(float side) => new Spot(Around.Chest, new Vector3((.06f + .025f * cos) * side, .27f + .035f * sin * side, .155f));
            Spot Out(float side) => new Spot(Around.Chest, new Vector3(.24f * side, .40f + .02f * sin, .10f));
        }

        private static Wish Sweat(float t, Body body)
        {
            var breath = MathF.Sin(2f * MathF.PI * t * 3f);
            var wipes = Hold(t, .30f, .38f, .56f, .62f);
            return new Wish
            {
                Lean = Turn(5f + 2f * breath - 5f * wipes, 0f, 2f * MathF.Sin(2f * MathF.PI * t)),
                Nod = Turn(12f - 3f * breath - 20f * wipes, 6f * MathF.Sin(2f * MathF.PI * t) * (1f - wipes), 0f),
                Right = Way(t, (0f, Knee(1f)), (.28f, Knee(1f)), (.38f, Brow(-.035f)), (.52f, Brow(.06f)), (.60f, new Spot(Around.Chest, new Vector3(.22f, .33f, .12f))), (.70f, Knee(1f)), (1f, Knee(1f))),
                Left = Knee(-1f)
            };

            Spot Knee(float side) => new Spot(Around.Chest, new Vector3(.13f * side, .195f + .004f * breath, .12f));
            Spot Brow(float x) => new Spot(Around.Head, body.Brow + new Vector3(x, 0f, 0f));
        }

        private static Wish Eat(float t, Body body)
        {
            var bites = Hold(t, .06f, .14f, .70f, .78f);
            var nibble = MathF.Sin(2f * MathF.PI * t * 14f) * bites;
            var looks = Hold(t, .78f, .84f, .92f, .99f);
            return new Wish
            {
                Lean = Turn(3f + 4f * bites, 0f, 0f),
                Nod = Turn(9f * bites + 2.5f * nibble, 16f * looks, 0f),
                Right = Paw(1f),
                Left = Paw(-1f)
            };

            Spot Paw(float side) => Spot.Mix(new Spot(Around.Chest, new Vector3(.032f * side, .285f, .185f)), new Spot(Around.Head, body.Mouth + new Vector3(.027f * side, -.012f + .006f * nibble, .012f)), bites);
        }

        /// <summary>From 0 up to 1, there for a while, and back.</summary>
        private static float Hold(float at, float from, float up, float until, float down) => Smooth(at, from, up) * (1f - Smooth(at, until, down));

        private static Spot Way(float at, params (float When, Spot Where)[] stops)
        {
            for (var i = 1; i < stops.Length; i++)
            {
                if (at <= stops[i].When) return Spot.Mix(stops[i - 1].Where, stops[i].Where, Smooth(at, stops[i - 1].When, stops[i].When));
            }

            return stops[^1].Where;
        }

        internal static float Smooth(float at, float from, float to)
        {
            var part = Math.Clamp((at - from) / (to - from), 0f, 1f);
            return part * part * (3f - 2f * part);
        }

        /// <summary>In degrees: forwards, to the beaver's own +x side, and tilted towards +x.</summary>
        internal static Quaternion Turn(float forwards, float aside, float tilt) =>
            Quaternion.CreateFromYawPitchRoll(aside * Degree, forwards * Degree, -tilt * Degree);

        internal sealed class Made
        {
            internal readonly Vector3[] Moved;
            internal readonly Quaternion[] Turned;
            internal readonly Bend[] Bends;

            internal Made(Vector3[] moved, Quaternion[] turned, Bend[] bends) => (Moved, Turned, Bends) = (moved, turned, bends);
        }

        /// <summary>What a pose wants in one frame.</summary>
        internal struct Wish
        {
            internal Quaternion Lean, Nod;
            internal Vector3 Shift;
            internal float Roll;
            internal Spot Right, Left;
            /// <summary>How much of each arm is left to the game's clip, from 0 to 1.</summary>
            internal float RightFree, LeftFree;
            /// <summary>A hand goes from one place to the next around the shoulder and not straight through it, where the elbow would flip over.</summary>
            internal bool Around;
            /// <summary>Null when the legs and the tail do what the game's clip does.</summary>
            internal BelowWish Below;
        }

        internal enum Around { Chest, Head, Place }

        /// <summary>Where a hand should be: held to the chest or to the head, both given in the rest pose, or to the place where the beaver stands. Two of them can be mixed.</summary>
        internal readonly struct Spot
        {
            private readonly Around _around, _other;
            private readonly Vector3 _at, _otherAt;
            private readonly float _part;
            private readonly bool _exact;

            internal Spot(Around around, Vector3 at, bool exact = false) => (_around, _at, _other, _otherAt, _part, _exact) = (around, at, around, at, 0f, exact);

            private Spot(Spot one, Spot other, float part)
            {
                (_around, _at) = part < 1f ? (one._around, one._at) : (other._around, other._at);
                (_other, _otherAt, _part, _exact) = (other._around, other._at, part, one._exact);
            }

            /// <summary>Only between spots that aren't mixed themselves.</summary>
            internal static Spot Mix(Spot one, Spot other, float part) => new Spot(one, other, part);

            internal Vector3 Find(float scale, Func<Around, Vector3, Vector3> inRest, Vector3? shoulder = null)
            {
                var size = _exact ? 1f : scale;
                var (one, other) = (inRest(_around, Sized(_around, _at)), inRest(_other, Sized(_other, _otherAt)));
                return shoulder is { } point ? Arc(one, other, _part, point) : Vector3.Lerp(one, other, _part);

                // What is held to the head comes from the numbers of the body, which have its size already.
                Vector3 Sized(Around around, Vector3 at) => around == Around.Head ? at : at * size;
            }
        }

        /// <summary>One frame: how the body of the game's clip is bent.</summary>
        internal sealed class Bend
        {
            private readonly Vector3 _hip, _neck, _middle, _shift;
            private readonly Quaternion _lean, _nod, _roll;
            private readonly Stiff _torso, _skull;
            private readonly Limb _right, _left;
            private readonly float _rightShare, _leftShare;

            internal Bend(Body body, Wish wish, Stiff torso, Stiff skull, Stiff rightHand, Stiff leftHand)
            {
                (_torso, _skull) = (torso, skull);
                // Lean and nod are meant as seen from the beaver, however it lies.
                _lean = Quaternion.Normalize(torso.Turn * wish.Lean * Quaternion.Conjugate(torso.Turn));
                _nod = Quaternion.Normalize(skull.Turn * wish.Nod * Quaternion.Conjugate(skull.Turn));
                _hip = torso.Place(body.Hip);
                _neck = skull.Place(body.Neck);
                _middle = torso.Place(body.Middle);
                // Around the line from the tail to the head.
                _roll = wish.Roll == 0f ? Quaternion.Identity : Quaternion.CreateFromAxisAngle(Vector3.Transform(Vector3.UnitY, torso.Turn), wish.Roll);
                _shift = wish.Shift * (wish.Shift.Y == 0f ? 1f : body.Scale);
                _right = new Limb(body, 1f, Hand(1f, wish.Right, wish.RightFree, rightHand));
                _left = new Limb(body, -1f, Hand(-1f, wish.Left, wish.LeftFree, leftHand));
                // The hand is brought to where the game has it first, and only then the arm is handed over, so nothing jumps or shrinks.
                _rightShare = 1f - Smooth(wish.RightFree, .7f, 1f);
                _leftShare = 1f - Smooth(wish.LeftFree, .7f, 1f);

                Vector3 Hand(float side, Spot spot, float free, Stiff now)
                {
                    var shoulder = wish.Around ? Mirror(body.Shoulder, side) : (Vector3?)null;
                    if (free <= 0f) return spot.Find(body.Scale, InRest, shoulder);
                    var games = _torso.Back(now.Place(Mirror(body.Fingers, side)));
                    return free >= 1f ? games : Arc(spot.Find(body.Scale, InRest, shoulder), games, free, Mirror(body.Shoulder, side));
                }

                Vector3 InRest(Around around, Vector3 at) => around switch
                {
                    Around.Chest => at,
                    Around.Head => _torso.Back(Nod(skull.Place(at), Quaternion.Identity, 1f).Place),
                    _ => _torso.Back(Unwhole(at))
                };
            }

            internal (Vector3 Place, Quaternion Turn) Corner(Vector3 rest, Vector3 place, Quaternion turn, Quaternion flat, float arm, float lower, float head, float upper)
            {
                if (head > 0f) (place, turn) = Nod(place, turn, head);
                var share = arm * (rest.X > 0f ? _rightShare : _leftShare);
                if (share > 0f)
                {
                    var (held, bent) = (rest.X > 0f ? _right : _left).Move(rest, lower);
                    place = Vector3.Lerp(place, _torso.Place(held), share);
                    turn = Quaternion.Lerp(turn, _torso.Turn * bent * flat, share);
                }

                return Whole(place, turn, Math.Max(arm, upper));
            }

            /// <summary>For what hangs on the head, on the upper body, or on the beaver as a whole.</summary>
            internal (Vector3 Place, Quaternion Turn) Hung(Vector3 place, Quaternion turn, bool head, bool upper)
            {
                if (head) (place, turn) = Nod(place, turn, 1f);
                return Whole(place, turn, upper ? 1f : 0f);
            }

            private (Vector3 Place, Quaternion Turn) Nod(Vector3 place, Quaternion turn, float share)
            {
                var nod = Quaternion.Slerp(Quaternion.Identity, _nod, share);
                return (Vector3.Transform(place - _neck, nod) + _neck, nod * turn);
            }

            private (Vector3 Place, Quaternion Turn) Whole(Vector3 place, Quaternion turn, float share)
            {
                var lean = Quaternion.Slerp(Quaternion.Identity, _lean, share);
                place = Vector3.Transform(place - _hip, lean) + _hip;
                return (Vector3.Transform(place - _middle, _roll) + _middle + _shift, _roll * lean * turn);
            }

            /// <summary>Where a place in the world of the beaver is in the rest pose of its upper body, or of its head. The other way round than for a hand that is put there.</summary>
            internal Vector3 InRest(Vector3 at, bool head)
            {
                at = Unwhole(at);
                if (!head) return _torso.Back(at);
                return _skull.Back(Vector3.Transform(at - _neck, Quaternion.Conjugate(_nod)) + _neck);
            }

            private Vector3 Unwhole(Vector3 at)
            {
                at = Vector3.Transform(at - _shift - _middle, Quaternion.Conjugate(_roll)) + _middle;
                return Vector3.Transform(at - _hip, Quaternion.Conjugate(_lean)) + _hip;
            }
        }

        /// <summary>One arm in one frame, in the rest pose of the body: the upper part turns at the shoulder, the lower part at the elbow, so that the hand gets where it should.</summary>
        private readonly struct Limb
        {
            private readonly Vector3 _shoulder, _elbow, _bentElbow;
            private readonly Quaternion _upper, _lower;

            internal Limb(Body body, float side, Vector3 hand)
            {
                _shoulder = Mirror(body.Shoulder, side);
                _elbow = Mirror(body.Elbow, side);
                var fingers = Mirror(body.Fingers, side);
                var (upper, lower) = (Vector3.Distance(_shoulder, _elbow), Vector3.Distance(_elbow, fingers));
                var way = hand - _shoulder;
                var length = Math.Clamp(way.Length(), Math.Abs(upper - lower) * 1.15f, (upper + lower) * .99f);
                way = Vector3.Normalize(way);
                // The elbow points outwards, down and a bit back.
                var aside = new Vector3(.75f * side, -.6f, -.35f);
                aside = Vector3.Normalize(aside - way * Vector3.Dot(aside, way));
                var along = (upper * upper - lower * lower + length * length) / (2f * length);
                _bentElbow = _shoulder + way * along + aside * MathF.Sqrt(Math.Max(0f, upper * upper - along * along));
                _upper = FromTo(_elbow - _shoulder, _bentElbow - _shoulder);
                _lower = FromTo(fingers - _elbow, _shoulder + way * length - _bentElbow);
            }

            internal (Vector3 Place, Quaternion Turn) Move(Vector3 rest, float lower)
            {
                var upperPlace = Vector3.Transform(rest - _shoulder, _upper) + _shoulder;
                var lowerPlace = Vector3.Transform(rest - _elbow, _lower) + _bentElbow;
                return (Vector3.Lerp(upperPlace, lowerPlace, lower), Quaternion.Lerp(_upper, _lower, lower));
            }
        }

        /// <summary>From one place to the other on a curve around a point.</summary>
        private static Vector3 Arc(Vector3 one, Vector3 other, float part, Vector3 around)
        {
            var (from, to) = (one - around, other - around);
            var (near, far) = (from.Length(), to.Length());
            if (near < .001f || far < .001f) return Vector3.Lerp(one, other, part);
            var way = Vector3.Transform(from / near, Quaternion.Slerp(Quaternion.Identity, FromTo(from, to), part));
            // A long way round goes in front of the body, never behind it.
            way += Vector3.UnitZ * (MathF.Sin(MathF.PI * part) * .4f * (1f - Vector3.Dot(from, to) / (near * far)));
            return around + Vector3.Normalize(way) * (near + (far - near) * part);
        }

        private static Vector3 Mirror(Vector3 point, float side) => new Vector3(point.X * side, point.Y, point.Z);

        private static Quaternion FromTo(Vector3 from, Vector3 to)
        {
            from = Vector3.Normalize(from);
            to = Vector3.Normalize(to);
            var both = 1f + Vector3.Dot(from, to);
            return both < .0001f ? new Quaternion(0f, 0f, 1f, 0f) : Quaternion.Normalize(new Quaternion(Vector3.Cross(from, to), both));
        }

        /// <summary>A part of the body that hardly bends, as it is in one frame.</summary>
        internal readonly struct Stiff
        {
            private readonly Vector3 _rest, _now;

            internal readonly Quaternion Turn;

            internal Stiff(Vector3 rest, Vector3 now, Quaternion turn) => (_rest, _now, Turn) = (rest, now, turn);

            internal Vector3 Place(Vector3 rest) => Vector3.Transform(rest - _rest, Turn) + _now;

            internal Vector3 Back(Vector3 now) => Vector3.Transform(now - _now, Quaternion.Conjugate(Turn)) + _rest;
        }

        internal sealed class Corners
        {
            private readonly int[] _which;
            private readonly Vector3 _middle;

            internal Corners(Vector3[] rest, Func<Vector3, bool> belongs) : this(rest, Enumerable.Range(0, rest.Length).Where(k => belongs(rest[k])).ToArray())
            {
            }

            internal Corners(Vector3[] rest, int[] which)
            {
                _which = which;
                foreach (var k in _which) _middle += rest[k] / _which.Length;
            }

            internal int Count => _which.Length;

            internal Stiff In(Vector3[] rest, Quaternion[] flat, Vector3[] places, Quaternion[] turns)
            {
                var place = Vector3.Zero;
                var sum = default(Quaternion);
                foreach (var k in _which)
                {
                    place += places[k] / _which.Length;
                    var turn = turns[k] * Quaternion.Conjugate(flat[k]);
                    sum = Quaternion.Dot(sum, turn) < 0f ? sum - turn : sum + turn;
                }

                return new Stiff(_middle, place, Quaternion.Normalize(sum));
            }
        }

        /// <summary>Joints of the adult and of the kit in the rest pose, and which corner belongs to which part. The two have different shapes, not only sizes.</summary>
        internal sealed partial class Body
        {
            internal float Scale { get; private set; }

            internal Vector3 Hip { get; private set; }

            internal Vector3 Neck { get; private set; }

            internal Vector3 Middle { get; private set; }

            internal Vector3 Shoulder { get; private set; }

            internal Vector3 Elbow { get; private set; }

            internal Vector3 Fingers { get; private set; }

            internal Vector3 Mouth { get; private set; }

            internal Vector3 Brow { get; private set; }

            /// <summary>The middle of the chest, a little in front of it, in the size of an adult.</summary>
            internal Vector3 Chest { get; private set; } = new Vector3(0f, .29f, .155f);

            internal Corners Torso { get; private set; }

            internal Corners Skull { get; private set; }

            internal Corners RightHand { get; private set; }

            internal Corners LeftHand { get; private set; }

            internal float[] Arm { get; private set; }

            /// <summary>1 below the elbow.</summary>
            internal float[] Lower { get; private set; }

            internal float[] Head { get; private set; }

            internal float[] Upper { get; private set; }

            internal static Body Of(Vector3[] rest, int[] triangles = null)
            {
                if (BotOf(rest, triangles) is { } bot) return bot;
                var height = rest.Max(corner => corner.Y);
                var body = height > .48f && height < .58f ? Adult() : height > .29f && height < .35f ? Kit() : null;
                if (body == null) return null;
                var size = body.Scale;
                body.Arm = rest.Select(body.ArmPart).ToArray();
                body.Lower = rest.Select(body.BelowElbow).ToArray();
                body.Head = rest.Select(body.HeadPart).ToArray();
                body.Upper = rest.Select(corner => Smooth(corner.Y, .1f * size, .32f * size) * Smooth(corner.Z, -.2f * size, -.1f * size)).ToArray();
                body.Torso = new Corners(rest, corner => corner.Y > .56f * height && corner.Y < .74f * height && Math.Abs(corner.X) < .15f * height && body.HeadPart(corner) < .3f);
                body.Skull = new Corners(rest, corner => body.HeadPart(corner) > .95f);
                body.RightHand = body.Palm(rest, 1f);
                body.LeftHand = body.Palm(rest, -1f);
                return body.Torso.Count > 10 && body.Skull.Count > 40 && body.HandIsThere(rest, 1f) && body.HandIsThere(rest, -1f) ? body : null;
            }

            private static Body Adult() => new Body
            {
                Scale = 1f, Hip = new Vector3(0f, .15f, -.04f), Neck = new Vector3(0f, .4f, .02f), Middle = new Vector3(0f, .25f, .03f),
                Shoulder = new Vector3(.1f, .355f, .02f), Elbow = new Vector3(.168f, .285f, -.035f), Fingers = new Vector3(.222f, .21f, .085f),
                Mouth = new Vector3(0f, .385f, .2f), Brow = new Vector3(0f, .5f, .17f)
            };

            private static Body Kit() => new Body
            {
                Scale = .6f, Hip = new Vector3(0f, .085f, -.025f), Neck = new Vector3(0f, .235f, .01f), Middle = new Vector3(0f, .15f, .02f),
                Shoulder = new Vector3(.066f, .19f, .003f), Elbow = new Vector3(.093f, .158f, -.012f), Fingers = new Vector3(.122f, .118f, .055f),
                Mouth = new Vector3(0f, .238f, .113f), Brow = new Vector3(0f, .3f, .112f)
            };

            private bool IsKit => Scale < 1f;

            /// <summary>1 for a corner of an arm, 0 for the rest of the body, between them at the shoulder. Below the arm come the thighs, so the limit falls outwards.</summary>
            private float ArmPart(Vector3 rest)
            {
                var side = Math.Abs(rest.X);
                if (IsKit)
                {
                    var low = side < .092f ? Between(side, .066f, .092f, .16f, .14f) : Between(side, .092f, .1f, .14f, .09f);
                    return Smooth(side, .066f, .09f) * Smooth(rest.Y, low - .018f, low + .018f) * (1f - Smooth(rest.Y, .2f + (side - .08f), .225f + (side - .08f)));
                }

                var limit = side < .15f ? Between(side, .09f, .15f, .33f, .235f) : Between(side, .15f, .19f, .235f, .165f);
                return Smooth(side, .085f, .125f) * Smooth(rest.Y, limit - .03f, limit + .03f);
            }

            private float HeadPart(Vector3 rest)
            {
                // The snout hangs lower than the neck behind it.
                var up = rest.Y / Scale + .6f * Math.Max(0f, rest.Z / Scale - .05f);
                return Smooth(up, .375f, .45f);
            }

            private float BelowElbow(Vector3 rest) => IsKit ? Smooth(Math.Abs(rest.X), .087f, .1f) : Smooth(Math.Abs(rest.X), .16f, .19f);

            private Corners Palm(Vector3[] rest, float side)
            {
                var reach = rest.Where((corner, k) => Arm[k] > .5f).Select(corner => corner.X * side).DefaultIfEmpty().Max();
                return new Corners(rest, corner => corner.X * side > reach - .03f * Scale && ArmPart(corner) > .5f);
            }

            /// <summary>The outermost corners are the hand.</summary>
            private bool HandIsThere(Vector3[] rest, float side)
            {
                var arm = rest.Where((corner, k) => corner.X * side > 0f && Arm[k] > .5f).ToArray();
                if (arm.Length < 20) return false;
                var reach = arm.Max(corner => corner.X * side);
                var hand = arm.Where(corner => corner.X * side > reach - .03f * Scale).ToArray();
                return Vector3.Distance(hand.Aggregate(Vector3.Zero, (sum, corner) => sum + corner) / hand.Length, Mirror(Fingers, side)) < .05f * Scale;
            }

            private static float Between(float at, float from, float to, float first, float last) => first + (last - first) * Math.Clamp((at - from) / (to - from), 0f, 1f);
        }
    }
}
