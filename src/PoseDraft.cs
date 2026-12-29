using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Numerics;
using Newtonsoft.Json.Linq;

namespace BeaverKit
{
    /// <summary>What can be dragged on a beaver.</summary>
    internal enum Grip { RightHand, LeftHand, Head, Body, Tail, RightFoot, LeftFoot, Move }

    /// <summary>
    /// A pose while somebody works on it. It is the file itself, so whatever this program doesn't know in it stays, and a file that isn't changed is saved as it was.
    /// </summary>
    internal sealed class PoseDraft
    {
        private const string Spec = "BeaverPoseSpec";
        /// <summary>Positions nearer together than this are the same one.</summary>
        internal const float Near = .02f;
        private const int MostUndo = 100;

        private readonly Stack<string> _undo = new Stack<string>(), _redo = new Stack<string>();
        private JObject _all;
        private string _text;

        private PoseDraft(string text) => Take(text);

        internal static PoseDraft Open(string text)
        {
            try
            {
                return new PoseDraft(text);
            }
            catch (Newtonsoft.Json.JsonException error)
            {
                throw new GlbException("the pose file can't be read: " + error.Message, error);
            }
        }

        /// <summary>A pose that begins and ends as the beaver stands anyway.</summary>
        internal static PoseDraft New(string id, string from = "Standing", float seconds = 2f) => new PoseDraft(Json.Write(new JObject(new JProperty(Spec, new JObject(
            new JProperty("Id", id), new JProperty("From", from), new JProperty("Seconds", Json.Short(seconds, 2)), new JProperty("Keys", new JArray(new JObject(new JProperty("At", 0)), new JObject(new JProperty("At", 1)))))))));

        /// <summary>As it goes to the file.</summary>
        internal string Text => _text;

        internal bool CanUndo => _undo.Count > 0;

        internal bool CanRedo => _redo.Count > 0;

        internal string Id => (string)Pose["Id"];

        internal string From => (string)Pose["From"];

        internal string Age => (string)Pose["Age"];

        internal float Seconds => (float?)Pose["Seconds"] ?? 0f;

        internal bool Repeats => (bool?)Pose["Repeats"] ?? false;

        internal int Shakes => (int?)Pose["Shakes"] ?? 0;

        internal IReadOnlyList<float> Times => Keys.Select(TimeOf).ToList();

        private JObject Pose => (JObject)_all[Spec];

        private List<JObject> Keys => ((JArray)Pose["Keys"]).Cast<JObject>().ToList();

        /// <summary>The pose as the game would read it. Null with a problem in plain words when it wouldn't take it.</summary>
        internal FilePose Read(out string problem)
        {
            try
            {
                return FilePose.From(ToSpec(), out problem);
            }
            catch (Exception error) when (error is Newtonsoft.Json.JsonException || error is FormatException || error is ArgumentException || error is InvalidCastException)
            {
                problem = error.Message;
                return null;
            }
        }

        /// <summary>To look at and to drag. A new pose moves nothing yet, which the game wouldn't take, but here it stands there and can be taken hold of.</summary>
        internal FilePose ReadToShow(out string problem)
        {
            if (Enum.GetNames(typeof(Grip)).Any(part => Keys.Any(key => key[part] is JObject))) return Read(out problem);
            var shown = Open(_text);
            shown.PartAt(TimeOf(shown.Keys[0]), Grip.Head);
            return shown.Read(out problem);
        }

        private BeaverPoseSpec ToSpec() => new BeaverPoseSpec
        {
            Id = Id, Age = Age, From = From, Seconds = Seconds, Repeats = Repeats, Shakes = Shakes,
            Keys = Keys.Select(key => key.ToObject<BeaverPoseKey>()).ToImmutableArray(),
            Things = Pose["Things"] is JArray things ? things.Select(thing => thing.ToObject<BeaverPoseThing>()).ToImmutableArray() : default
        };

        // Changes

        internal void Undo() => Step(_undo, _redo);

        internal void Redo() => Step(_redo, _undo);

        /// <summary>One of Id, From, Age, Seconds, Repeats and Shakes. Null leaves the line out.</summary>
        internal void Say(string name, object value) => Change(() =>
        {
            if (value == null) Pose.Remove(name);
            else if (Pose[name] is { } old) old.Replace(Token(value));
            else Pose.Property("Keys").AddBeforeSelf(new JProperty(name, Token(value)));
        });

        /// <summary>The number of one part at one time. A position is made there when there is none.</summary>
        internal void Set(float at, Grip part, string number, float value) => Set(at, part, (number, value));

        /// <summary>Several numbers of a part at once, as one step to undo. While something is dragged, `same` keeps it one step.</summary>
        internal void Set(float at, Grip part, params (string Name, float Value)[] numbers) => Change(() =>
        {
            var one = PartAt(at, part);
            foreach (var (name, value) in numbers) Put(one, name, value, name is "X" or "Y" or "Z" || name.StartsWith("Shake") && part is Grip.RightHand or Grip.LeftHand or Grip.Move ? 3 : 1);
        });

        /// <summary>What a hand goes with: Chest, Mouth, Brow, Ground or Free.</summary>
        internal void Hold(float at, Grip hand, string on, Vector3 place) => Change(() =>
        {
            var one = PartAt(at, hand);
            var before = (string)one["On"];
            if (before != on)
            {
                one.Remove("On");
                one.AddFirst(new JProperty("On", on));
            }

            foreach (var (name, value) in new[] { ("X", place.X), ("Y", place.Y), ("Z", place.Z) }) Put(one, name, value, 3);
        });

        internal float Get(float at, Grip part, string number) => (float?)(KeyAt(at)?[part.ToString()] as JObject)?[number] ?? 0f;

        internal string HeldOn(float at, Grip hand) => (string)(KeyAt(at)?[hand.ToString()] as JObject)?["On"];

        internal bool Has(float at, Grip part) => KeyAt(at)?[part.ToString()] is JObject;

        internal bool HasKey(float at) => KeyAt(at) != null;

        /// <summary>The part passes this position by.</summary>
        internal void Forget(float at, Grip part) => Change(() => KeyAt(at)?.Remove(part.ToString()));

        internal void AddKey(float at) => Change(() => Made(at));

        internal bool RemoveKey(float at)
        {
            if (KeyAt(at) == null || Keys.Count < 2) return false;
            Change(() => KeyAt(at).Remove());
            return true;
        }

        /// <summary>To another time, but never past the ones beside it.</summary>
        internal float MoveKey(float from, float to)
        {
            var keys = Keys;
            var index = keys.FindIndex(key => Math.Abs(TimeOf(key) - from) < Near);
            if (index < 0) return from;
            var (least, most) = (index == 0 ? 0f : TimeOf(keys[index - 1]) + Near, index + 1 == keys.Count ? 1f : TimeOf(keys[index + 1]) - Near);
            if (most < least) return from;
            to = (float)Math.Round(Math.Clamp(to, least, most), 3);
            Change(() => keys[index]["At"] = Json.Short(to, 3));
            return to;
        }

        /// <summary>Everything until End is one step to undo, such as one drag with the mouse.</summary>
        internal void Begin() => _before ??= _text;

        internal void End()
        {
            if (_before != null && _before != _text) Remember(_before);
            _before = null;
        }

        private string _before;

        private void Change(Action change)
        {
            var before = _text;
            var was = _all.DeepClone();
            change();
            if (JToken.DeepEquals(was, _all)) return;
            _text = Json.Write(_all);
            if (_before == null) Remember(before);
        }

        private void Remember(string text)
        {
            _undo.Push(text);
            _redo.Clear();
            if (_undo.Count <= MostUndo) return;
            var kept = _undo.Take(MostUndo).Reverse().ToList();
            _undo.Clear();
            foreach (var one in kept) _undo.Push(one);
        }

        private void Step(Stack<string> from, Stack<string> to)
        {
            End();
            if (from.Count == 0) return;
            to.Push(_text);
            Take(from.Pop());
        }

        private void Take(string text)
        {
            var all = JObject.Parse(text);
            if (!(all[Spec] is JObject pose)) throw new GlbException("this file has no " + Spec);
            if (!(pose["Keys"] is JArray keys) || keys.Count == 0 || keys.Any(key => !(key is JObject))) throw new GlbException("the pose has no Keys");
            (_all, _text) = (all, text);
        }

        private JObject PartAt(float at, Grip part)
        {
            var key = Made(at);
            var name = part.ToString();
            if (key[name] is JObject one) return one;
            key[name] = one = new JObject();
            // The hand of a file without On isn't taken.
            if (part is Grip.RightHand or Grip.LeftHand) one["On"] = "Chest";
            return one;
        }

        private JObject KeyAt(float at) => Keys.OrderBy(key => Math.Abs(TimeOf(key) - at)).FirstOrDefault(key => Math.Abs(TimeOf(key) - at) < Near);

        private JObject Made(float at)
        {
            if (KeyAt(at) is { } known) return known;
            var made = new JObject(new JProperty("At", Json.Short(at, 3)));
            var after = Keys.LastOrDefault(key => TimeOf(key) < at);
            if (after == null) ((JArray)Pose["Keys"]).AddFirst(made);
            else after.AddAfterSelf(made);
            return made;
        }

        private static float TimeOf(JObject key) => (float?)key["At"] ?? 0f;

        private static void Put(JObject part, string name, float value, int digits)
        {
            var number = Json.Short(value, digits);
            // Swing is 1 when nobody says it, everything else 0.
            if (number == (name == "Swing" ? 1m : 0m)) part.Remove(name);
            else part[name] = number;
        }

        private static JToken Token(object value) => value is float number ? new JValue(Json.Short(number, 3)) : JToken.FromObject(value);
    }

    /// <summary>One moment of a pose on the game's beaver, and the places where it can be taken hold of. All plain numbers.</summary>
    internal sealed class PoseFrame
    {
        internal readonly Vector3[] Places;
        internal readonly IReadOnlyDictionary<Grip, Vector3> Grips;
        private readonly ActionPose.Bend _bend;
        private readonly ActionPose.Body _body;

        private PoseFrame(Vector3[] places, IReadOnlyDictionary<Grip, Vector3> grips, ActionPose.Bend bend, ActionPose.Body body) => (Places, Grips, _bend, _body) = (places, grips, bend, body);

        /// <summary>Null when the body isn't one that the poses know.</summary>
        internal static PoseFrame Of(FilePose pose, ClipRead clip, float at)
        {
            var frame = Math.Clamp((int)(at * pose.Pose.Frames), 0, pose.Pose.Frames - 1);
            var made = pose.Pose.Make(clip.Rest, clip.Flat, clip.Moved, clip.Turned, pose.Bots ? clip.Triangles : null, clip.Speed, frame);
            if (made == null) return null;
            var body = ActionPose.Body.Of(clip.Rest, pose.Bots ? clip.Triangles : null);
            var places = made.Moved.Select((way, v) => clip.Rest[v] + way).ToArray();
            Vector3 Of(ActionPose.Corners corners, Vector3 rest) => corners.In(clip.Rest, clip.Flat, places, made.Turned).Place(rest);
            var mirrored = new Vector3(-1f, 1f, 1f);
            var grips = new Dictionary<Grip, Vector3>
            {
                [Grip.RightHand] = Of(body.RightHand, body.Fingers), [Grip.LeftHand] = Of(body.LeftHand, body.Fingers * mirrored), [Grip.Head] = Of(body.Skull, (body.Mouth + body.Brow) / 2f),
                [Grip.Body] = Of(body.Torso, body.Chest * body.Scale), [Grip.Tail] = Farthest(-Vector3.UnitZ, 0f), [Grip.RightFoot] = Foot(1f), [Grip.LeftFoot] = Foot(-1f)
            };
            grips[Grip.Move] = new Vector3((grips[Grip.RightFoot].X + grips[Grip.LeftFoot].X) / 2f, 0f, (grips[Grip.RightFoot].Z + grips[Grip.LeftFoot].Z) / 2f);
            return new PoseFrame(places, grips, made.Bends[0], body);

            Vector3 Foot(float side)
            {
                // The corners that are lowest at rest on this side, but not the tail.
                var low = Enumerable.Range(0, places.Length).Where(v => clip.Rest[v].Y < .05f * body.Scale && clip.Rest[v].X * side > .05f * body.Scale && clip.Rest[v].Z > -.17f * body.Scale).ToList();
                return low.Count == 0 ? new Vector3(.12f * side * body.Scale, 0f, 0f) : low.Aggregate(Vector3.Zero, (sum, v) => sum + places[v]) / low.Count;
            }

            Vector3 Farthest(Vector3 way, float _)
            {
                var most = clip.Rest.Max(corner => Vector3.Dot(corner, way));
                var end = Enumerable.Range(0, places.Length).Where(v => Vector3.Dot(clip.Rest[v], way) > most - .06f * body.Scale).ToList();
                return end.Aggregate(Vector3.Zero, (sum, v) => sum + places[v]) / end.Count;
            }
        }

        internal float Scale => _body.Scale;

        /// <summary>The numbers that bring a hand to a place.</summary>
        internal Vector3 HandAt(Grip hand, string on, Vector3 place)
        {
            var side = hand == Grip.LeftHand ? -1f : 1f;
            var at = on switch
            {
                "Mouth" => (_bend.InRest(place, true) - _body.Mouth) / _body.Scale,
                "Brow" => (_bend.InRest(place, true) - _body.Brow) / _body.Scale,
                "Ground" => place / _body.Scale,
                _ => _bend.InRest(place, false) / _body.Scale - _body.Chest
            };
            return new Vector3(at.X * side, at.Y, at.Z);
        }

        /// <summary>
        /// What dragging a part from one place to another changes. Hands and feet go where the mouse goes; the head, the body and the tail turn as if they were pulled there.
        /// </summary>
        internal (string Name, float Value)[] Dragged(Grip part, Func<string, float> now, Vector3 by, float aside, float up)
        {
            by /= _body.Scale;
            return part switch
            {
                Grip.Head => new[] { ("Turn", Turned("Turn", aside * 350f)), ("Nod", Turned("Nod", -up * 350f)) },
                Grip.Body => new[] { ("Tilt", Turned("Tilt", aside * 220f)), ("Lean", Turned("Lean", -up * 220f)) },
                Grip.Tail => new[] { ("Turn", Turned("Turn", aside * 220f)), ("Up", Turned("Up", up * 220f)) },
                Grip.RightFoot => new[] { ("X", Long("X", by.X)), ("Y", Long("Y", by.Y)), ("Z", Long("Z", by.Z)) },
                Grip.LeftFoot => new[] { ("X", Long("X", -by.X)), ("Y", Long("Y", by.Y)), ("Z", Long("Z", by.Z)) },
                Grip.Move => new[] { ("X", Long("X", by.X)), ("Y", Long("Y", by.Y)), ("Z", Long("Z", by.Z)) },
                _ => throw new ArgumentOutOfRangeException(nameof(part))
            };

            float Turned(string name, float more) => Math.Clamp(now(name) + more, -120f, 120f);
            float Long(string name, float more) => Math.Clamp(now(name) + more, -1f, 1f);
        }
    }

    /// <summary>One animation of the game as it is on its own beaver, read back whole.</summary>
    internal sealed class ClipRead
    {
        internal readonly Vector3[] Rest, Moved;
        internal readonly Quaternion[] Flat, Turned;
        internal readonly int[] Triangles;
        internal readonly float Speed;

        internal ClipRead(Vector3[] rest, Quaternion[] flat, Vector3[] moved, Quaternion[] turned, int[] triangles, float speed) => (Rest, Flat, Moved, Turned, Triangles, Speed) = (rest, flat, moved, turned, triangles, speed);

        internal int Frames => Moved.Length / Rest.Length;

        internal Vector3[] Frame(float part)
        {
            var at = Math.Clamp(part, 0f, 1f) * Frames;
            var (first, second) = ((int)at % Frames, ((int)at + 1) % Frames);
            return Rest.Select((place, v) => place + Vector3.Lerp(Moved[first * Rest.Length + v], Moved[second * Rest.Length + v], at - (int)at)).ToArray();
        }
    }
}
