using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace BeaverKit
{
    /// <summary>A pose from a file, read and checked. It becomes an <see cref="ActionPose"/> like our own.</summary>
    internal sealed class FilePose
    {
        internal const float Shortest = .5f, Longest = 10f;
        internal const float FramesPerSecond = 24f;

        private static readonly Dictionary<string, (string Clip, string Switch)> Stocks = new Dictionary<string, (string, string)>
        {
            ["Standing"] = ("idle", "ForcedIdle"), ["Sitting"] = ("sitting", "Sitting"), ["Floating"] = ("floating", "Floating"), ["Walking"] = ("walk", "Walking")
        };

        private static readonly string[] Ons = { "Chest", "Mouth", "Brow", "Ground", "Free" };

        private readonly Track _right, _left, _head, _body, _tail, _rightFoot, _leftFoot, _move;
        private readonly int _shakes;

        private FilePose(BeaverPoseSpec spec, BeaverPoseKey[] keys)
        {
            Id = spec.Id;
            Bots = spec.Age == "Bot";
            Adults = !Bots && spec.Age != "Kit";
            Kits = !Bots && spec.Age != "Adult";
            Repeats = spec.Repeats;
            Walking = spec.From == "Walking";
            Seconds = spec.Seconds;
            _shakes = spec.Shakes;
            Things = (spec.Things.IsDefault ? Array.Empty<BeaverPoseThing>() : spec.Things.ToArray()).Select(thing => new HandThing(thing)).ToArray();
            _right = Hand(key => key.RightHand);
            _left = Hand(key => key.LeftHand);
            _head = Of(key => key.Head, one => new[] { one.Nod, one.Turn, one.Tilt, one.ShakeNod, one.ShakeTurn, one.ShakeTilt }, 6);
            _body = Of(key => key.Body, one => new[] { one.Lean, one.Turn, one.Tilt, one.ShakeLean, one.ShakeTurn, one.ShakeTilt, one.Roll, one.ShakeRoll, one.X, one.Y, one.Z }, 11);
            _tail = Of(key => key.Tail, one => new[] { one.Up, one.Turn, one.Tilt, one.ShakeUp, one.ShakeTurn, one.ShakeTilt }, 6);
            _rightFoot = Foot(key => key.RightFoot);
            _leftFoot = Foot(key => key.LeftFoot);
            _move = Of(key => key.Move, one => new[] { one.X, one.Y, one.Z, one.ShakeX, one.ShakeY, one.ShakeZ }, 6);
            var frames = (int)MathF.Round(spec.Seconds * FramesPerSecond);
            var (clip, stockSwitch) = Stocks[spec.From];
            Pose = new ActionPose(spec.Id, clip, stockSwitch, frames, At, true);

            Track Hand(Func<BeaverPoseKey, BeaverPoseHand> part) => Of(part, one => new[] { one.X, one.Y, one.Z, one.ShakeX, one.ShakeY, one.ShakeZ }, 6, one => one.On);
            Track Foot(Func<BeaverPoseKey, BeaverPoseFoot> part) => Of(part, one => new[] { one.X, one.Y, one.Z, one.Toes, (one.Swing ?? 1f) - 1f }, 5);

            Track Of<T>(Func<BeaverPoseKey, T> part, Func<T, float[]> numbers, int count, Func<T, string> on = null) where T : class
            {
                if (keys.All(key => part(key) == null)) return null;
                var stops = keys.Where(key => part(key) != null || IsEmpty(key))
                    .Select(key => part(key) is { } one ? new Stop(key.At, on?.Invoke(one), numbers(one)) : new Stop(key.At, "Free", new float[count])).ToList();
                return new Track(stops, Repeats);
            }
        }

        internal string Id { get; }

        internal ActionPose Pose { get; }

        internal bool Adults { get; }

        internal bool Kits { get; }

        internal bool Bots { get; }

        internal bool Repeats { get; }

        internal bool Walking { get; }

        internal float Seconds { get; }

        internal HandThing[] Things { get; }

        internal bool IsFor(bool kit, bool bot = false) => bot ? Bots : kit ? Kits : Adults;

        internal static FilePose From(BeaverPoseSpec spec, out string problem)
        {
            var keys = spec.Keys.IsDefault ? Array.Empty<BeaverPoseKey>() : spec.Keys.ToArray();
            problem = string.IsNullOrWhiteSpace(spec.Id) ? "it has no Id"
                : ActionPose.All.Any(one => one.Name == spec.Id) ? $"the Id {spec.Id} is one of Package Beaver's own poses"
                : !string.IsNullOrEmpty(spec.Age) && spec.Age != "Adult" && spec.Age != "Kit" && spec.Age != "Bot" ? $"Age \"{spec.Age}\" is not Adult, Kit or Bot"
                : spec.From == null || !Stocks.ContainsKey(spec.From) ? $"From \"{spec.From}\" is not one of {string.Join(", ", Stocks.Keys)}"
                : !(spec.Seconds >= Shortest && spec.Seconds <= Longest) ? "Seconds must be from 0.5 to 10"
                : spec.Shakes < 0 || spec.Shakes > spec.Seconds * FramesPerSecond / 3f ? "Shakes must be from 0 to 8 for each second"
                : keys.Length == 0 ? "it has no Keys"
                : keys.Any(key => !(key.At >= 0f && key.At <= 1f)) ? "At must be from 0 to 1"
                : keys.Zip(keys.Skip(1), (one, next) => next.At - one.At).Any(gap => !(gap > .001f)) ? "each At must be higher than the one before"
                : keys.All(IsEmpty) ? "no key names a part of the body"
                : keys.SelectMany(Hands).FirstOrDefault(hand => !Ons.Contains(hand.On)) is { } wrong ? $"On \"{wrong.On}\" is not one of {string.Join(", ", Ons)}"
                : keys.SelectMany(Lengths).Any(one => !(MathF.Abs(one) <= 1f)) ? "X, Y and Z must be from -1 to 1"
                : keys.SelectMany(Angles).Any(one => !(MathF.Abs(one) <= 180f)) ? "a turn must be from -180 to 180 degrees"
                : keys.SelectMany(Feet).Any(one => one.Swing is { } swing && !(swing >= 0f && swing <= 2f)) ? "Swing must be from 0 to 2"
                : spec.Shakes == 0 && keys.SelectMany(Shaken).Any(one => one != 0f) ? "something has a Shake, but Shakes is 0"
                : spec.Things.IsDefault ? null
                : spec.Things.Any(thing => string.IsNullOrWhiteSpace(thing.Model)) ? "one of its Things has no Model"
                : spec.Things.FirstOrDefault(thing => !HandThing.Ons.Contains(thing.On)) is { } held ? $"On \"{held.On}\" of a thing is not one of {string.Join(", ", HandThing.Ons)}"
                : spec.Things.Any(thing => thing.Scale is { } scale && !(scale > 0f)) ? "Scale of a thing is not above 0"
                : null;
            return problem == null ? new FilePose(spec, keys) : null;
        }

        private static bool IsEmpty(BeaverPoseKey key) => key.RightHand == null && key.LeftHand == null && key.Head == null && key.Body == null && key.Tail == null && key.RightFoot == null && key.LeftFoot == null && key.Move == null;

        private static IEnumerable<BeaverPoseHand> Hands(BeaverPoseKey key) => new[] { key.RightHand, key.LeftHand }.Where(one => one != null);

        private static IEnumerable<BeaverPoseFoot> Feet(BeaverPoseKey key) => new[] { key.RightFoot, key.LeftFoot }.Where(one => one != null);

        private static IEnumerable<float> Lengths(BeaverPoseKey key) => Hands(key).SelectMany(one => new[] { one.X, one.Y, one.Z, one.ShakeX, one.ShakeY, one.ShakeZ })
            .Concat((key.Body is { } body ? new[] { body.X, body.Y, body.Z } : Array.Empty<float>())).Concat(Feet(key).SelectMany(one => new[] { one.X, one.Y, one.Z }))
            .Concat(key.Move is { } move ? new[] { move.X, move.Y, move.Z, move.ShakeX, move.ShakeY, move.ShakeZ } : Array.Empty<float>());

        private static IEnumerable<float> Angles(BeaverPoseKey key) => (key.Head is { } head ? new[] { head.Nod, head.Turn, head.Tilt } : Array.Empty<float>())
            .Concat(key.Body is { } body ? new[] { body.Lean, body.Turn, body.Tilt, body.Roll } : Array.Empty<float>())
            .Concat(key.Tail is { } tail ? new[] { tail.Up, tail.Turn, tail.Tilt } : Array.Empty<float>()).Concat(Feet(key).Select(one => one.Toes)).Concat(ShakenAngles(key));

        private static IEnumerable<float> ShakenAngles(BeaverPoseKey key) => (key.Head is { } head ? new[] { head.ShakeNod, head.ShakeTurn, head.ShakeTilt } : Array.Empty<float>())
            .Concat(key.Body is { } body ? new[] { body.ShakeLean, body.ShakeTurn, body.ShakeTilt, body.ShakeRoll } : Array.Empty<float>())
            .Concat(key.Tail is { } tail ? new[] { tail.ShakeUp, tail.ShakeTurn, tail.ShakeTilt } : Array.Empty<float>());

        private static IEnumerable<float> Shaken(BeaverPoseKey key) => Hands(key).SelectMany(one => new[] { one.ShakeX, one.ShakeY, one.ShakeZ })
            .Concat(ShakenAngles(key))
            .Concat(key.Move is { } move ? new[] { move.ShakeX, move.ShakeY, move.ShakeZ } : Array.Empty<float>());

        private ActionPose.Wish At(float t, ActionPose.Body body)
        {
            var shake = MathF.Sin(2f * MathF.PI * _shakes * t);
            var wish = new ActionPose.Wish { Lean = Quaternion.Identity, Nod = Quaternion.Identity, Around = true };
            (wish.Right, wish.RightFree) = Held(_right, 1f);
            (wish.Left, wish.LeftFree) = Held(_left, -1f);
            if (_head != null) wish.Nod = Turned(_head.Find(t));
            var bodyMove = Vector3.Zero;
            if (_body != null)
            {
                var now = _body.Find(t);
                wish.Lean = Turned(now);
                wish.Roll = (now[6] + now[7] * shake) * MathF.PI / 180f;
                bodyMove = new Vector3(now[8], now[9], now[10]);
            }

            if (_move != null)
            {
                var now = _move.Find(t);
                var by = new Vector3(now[0], now[1], now[2]) + shake * new Vector3(now[3], now[4], now[5]);
                // The bend sizes a shift only when it goes up or down, because a beaver at a post has to reach it.
                wish.Shift = by.Y == 0f ? by * body.Scale : by;
            }

            if (_tail == null && _rightFoot == null && _leftFoot == null && bodyMove == Vector3.Zero) return wish;
            var tail = _tail?.Find(t);
            wish.Below = new ActionPose.BelowWish
            {
                Body = bodyMove, Right = Step(_rightFoot, 1f), Left = Step(_leftFoot, -1f),
                Tail = tail == null ? Vector3.Zero : new Vector3(tail[0] + tail[3] * shake, tail[1] + tail[4] * shake, tail[2] + tail[5] * shake)
            };
            return wish;

            Quaternion Turned(float[] now) => ActionPose.Turn(now[0] + now[3] * shake, now[1] + now[4] * shake, now[2] + now[5] * shake);

            ActionPose.Step Step(Track foot, float side)
            {
                if (foot == null) return new ActionPose.Step { Swing = 1f };
                var now = foot.Find(t);
                return new ActionPose.Step { By = new Vector3(now[0] * side, now[1], now[2]), Toes = now[3], Swing = 1f + now[4] };
            }

            (ActionPose.Spot, float) Held(Track hand, float side)
            {
                if (hand == null) return (default, 1f);
                var (one, next, part) = hand.Around(t);
                if (one.On == "Free") return next.On == "Free" ? (default, 1f) : (Spot(next), 1f - part);
                return next.On == "Free" ? (Spot(one), part) : (ActionPose.Spot.Mix(Spot(one), Spot(next), part), 0f);

                ActionPose.Spot Spot(Stop stop)
                {
                    var now = stop.Numbers;
                    var at = new Vector3((now[0] + now[3] * shake) * side, now[1] + now[4] * shake, now[2] + now[5] * shake);
                    return stop.On switch
                    {
                        "Chest" => new ActionPose.Spot(ActionPose.Around.Chest, body.Chest + at),
                        "Mouth" => new ActionPose.Spot(ActionPose.Around.Head, body.Mouth + at * body.Scale),
                        "Brow" => new ActionPose.Spot(ActionPose.Around.Head, body.Brow + at * body.Scale),
                        _ => new ActionPose.Spot(ActionPose.Around.Place, at)
                    };
                }
            }
        }

        private sealed class Stop
        {
            internal readonly float At;
            internal readonly string On;
            internal readonly float[] Numbers;

            internal Stop(float at, string on, float[] numbers) => (At, On, Numbers) = (at, on, numbers);
        }

        /// <summary>One part of the body on its way through the keys that name it.</summary>
        private sealed class Track
        {
            private readonly List<Stop> _stops;
            private readonly bool _repeats;

            internal Track(List<Stop> stops, bool repeats) => (_stops, _repeats) = (stops, repeats);

            internal (Stop One, Stop Next, float Part) Around(float t)
            {
                for (var i = 1; i < _stops.Count; i++)
                {
                    if (t >= _stops[i - 1].At && t <= _stops[i].At) return (_stops[i - 1], _stops[i], ActionPose.Smooth(t, _stops[i - 1].At, _stops[i].At));
                }

                var (first, last) = (_stops[0], _stops[^1]);
                if (!_repeats) return t < first.At ? (first, first, 0f) : (last, last, 0f);
                // From the last key over the end to the first one.
                var gap = first.At + 1f - last.At;
                return gap < .001f ? (first, first, 0f) : (last, first, ActionPose.Smooth(t >= last.At ? t - last.At : t + 1f - last.At, 0f, gap));
            }

            internal float[] Find(float t)
            {
                var (one, next, part) = Around(t);
                return one.Numbers.Select((number, i) => number + (next.Numbers[i] - number) * part).ToArray();
            }
        }
    }
}
