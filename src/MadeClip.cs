using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using HarmonyLib;
using Timberborn.BaseComponentSystem;
using Timberborn.TimbermeshAnimations;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using Plain = System.Numerics;

namespace BeaverKit
{
    /// <summary>
    /// A clip that isn't a file: the first time somebody needs it, a clip of the game is read back from the graphics card and bent into another pose. The
    /// game keeps its clips to itself, so this goes through hidden fields; when one of them has changed, beavers keep the game's animation, with one line
    /// in the log.
    /// </summary>
    internal abstract class MadeClip : IDisposable
    {
        private readonly string _name, _stock, _rest, _parameter;
        private readonly (string Name, bool On)[] _when;
        private readonly List<Texture2D> _pictures = new List<Texture2D>();
        private readonly Dictionary<string, object> _bones = new Dictionary<string, object>();
        private readonly HashSet<object> _have = new HashSet<object>();
        // Beavers share their list of states. With more clips than one there are several such lists, so each gets its longer copy once.
        private readonly Dictionary<object, object> _states = new Dictionary<object, object>(new SameThing());
        private Hidden _hidden;
        private object _body, _entry;
        private Task<(Plain.Vector3[] Moved, Plain.Quaternion[] Turned)> _work;
        private Texture _like;
        private int _corners, _frames, _stockFrames;
        private float _stockSpeed;
        private bool _asked, _failed, _over;

        /// <summary>`stock` is the game's clip it is made from, and `when` are the switches that play ours.</summary>
        protected MadeClip(string name, string stock, string rest, string parameter, params (string Name, bool On)[] when) =>
            (_name, _stock, _rest, _parameter, _when) = (name, stock, rest, parameter, when);

        internal string Name => _name;

        internal string Switch => _parameter;

        internal bool Failed => _failed;

        /// <summary>For the log: what beavers do when the clip can't be made.</summary>
        protected abstract string WithoutIt { get; }

        /// <summary>Not on the main thread: only numbers, nothing of the game. Nulls when the body isn't the one it knows.</summary>
        protected abstract (Plain.Vector3[] Moved, Plain.Quaternion[] Turned) Make(Plain.Vector3[] rest, Plain.Quaternion[] flat, Plain.Vector3[] moved, Plain.Quaternion[] turned, int[] triangles, float stockSpeed);

        /// <summary>Where a thing that hangs on the beaver is in a frame of ours: the hat, the backpack.</summary>
        protected abstract (Plain.Vector3 Place, Plain.Quaternion Turn) Hang(string part, int frame, Plain.Vector3 place, Plain.Quaternion turn);

        /// <summary>Set for a clip that plays over whatever the game's own state asks for, such as walking: it plays exactly when the game's clip would.</summary>
        protected virtual bool OnlyWithStock => false;

        /// <summary>How fast it plays and if it starts again, or null for the same as the game's clip.</summary>
        protected virtual (float Speed, bool Looped)? Pace(int frames, int stockFrames, float stockSpeed, float length) => null;

        protected virtual (int First, int Second, float Part) Between(int frame, int stockFrames) => (frame, frame, 0f);

        /// <summary>True once this beaver has the clip. The graphics card answers a few frames after the first question.</summary>
        internal bool GiveTo(BaseComponent beaver)
        {
            if (_failed) return false;
            try
            {
                _hidden ??= new Hidden();
                var control = beaver.AllComponents.Single(_hidden.Control.IsInstanceOfType);
                if (_have.Contains(control)) return true;
                var animator = (Component)_hidden.AnimatorOf.GetValue(control);
                if (!_asked) Ask(control, animator);
                if (_body == null && _work?.IsCompleted == true) Finish(animator);
                if (_body == null) return false;
                Give(control, animator);
                _have.Add(control);
                return true;
            }
            catch (Exception error)
            {
                Fail(error.ToString());
                return false;
            }
        }

        /// <summary>The part of the model that the clip moves, or null before the beaver has the clip.</summary>
        internal Transform BodyOf(BaseComponent beaver)
        {
            var control = beaver.AllComponents.Single(_hidden.Control.IsInstanceOfType);
            var parts = ((Component)_hidden.AnimatorOf.GetValue(control)).GetComponentsInChildren(_hidden.BodyUpdater, true);
            return parts.FirstOrDefault(part => _hidden.ClipsOf(part)?.Contains(_name) == true)?.transform;
        }

        /// <summary>The animator that plays the clip, also while the beaver is hidden: a search from its parts upwards finds nothing then.</summary>
        internal IAnimator AnimatorOf(BaseComponent beaver) => _hidden.AnimatorOf.GetValue(beaver.AllComponents.Single(_hidden.Control.IsInstanceOfType)) as IAnimator;

        public void Dispose()
        {
            _over = true;
            foreach (var picture in _pictures) UnityEngine.Object.Destroy(picture);
            _pictures.Clear();
            BentClips.Remove(_name);
        }

        private void Fail(string why)
        {
            _failed = true;
            if (!_over) Log.Once($"no animation {_name}, {WithoutIt}: {why}");
        }

        private void Ask(object control, Component animator)
        {
            _asked = true;
            _stockSpeed = _hidden.SpeedOf(_hidden.StatesOf.GetValue(control), _stock);
            if (!SystemInfo.supportsAsyncGPUReadback) throw new NotSupportedException("the graphics card can't give pictures back");
            foreach (var part in animator.GetComponentsInChildren(_hidden.BodyUpdater, true))
            {
                var clips = _hidden.ClipsOf(part);
                if (clips == null || !clips.Contains(_stock) || !clips.Contains(_rest)) continue;
                var (stock, rest) = (clips[_stock], clips[_rest]);
                var mesh = part.GetComponent<MeshFilter>().sharedMesh;
                var (corners, triangles) = (mesh.vertices, mesh.triangles);
                Texture moved = _hidden.Offsets(stock), turned = _hidden.Rotations(stock), flat = _hidden.Rotations(rest);
                if (moved.width != corners.Length || flat.width != corners.Length) throw new InvalidOperationException("the clip and the body don't fit together");
                var answers = new Plain.Vector4[3][];
                var left = 3;
                _like = moved;
                Read(moved, 0);
                Read(turned, 1);
                Read(flat, 2);
                return;

                void Read(Texture picture, int place) => AsyncGPUReadback.Request(picture, 0, request =>
                {
                    if (_failed || _over) return;
                    try
                    {
                        if (request.hasError) throw new InvalidOperationException("the graphics card gave no picture back");
                        answers[place] = Numbers(request.GetData<ushort>());
                        if (--left == 0) Start(corners.Select(To).ToArray(), triangles, answers);
                    }
                    catch (Exception error)
                    {
                        Fail(error.ToString());
                    }
                });
            }

            throw new InvalidOperationException("this body has no clip " + _stock);
        }

        private void Start(Plain.Vector3[] rest, int[] triangles, Plain.Vector4[][] answers)
        {
            _corners = rest.Length;
            _stockFrames = answers[0].Length / _corners;
            _work = Task.Run(() =>
            {
                var moved = answers[0].Select(one => new Plain.Vector3(one.X, one.Y, one.Z)).ToArray();
                // The rest pose is the same in every frame of its clip, so the first one is enough.
                return Make(rest, answers[2].Take(rest.Length).Select(Turn).ToArray(), moved, answers[1].Select(Turn).ToArray(), triangles, _stockSpeed);
            });
        }

        private void Finish(Component animator)
        {
            var (moved, turned) = _work.GetAwaiter().GetResult();
            _work = null;
            if (moved == null) throw new InvalidOperationException("the body of the beaver has changed");
            _frames = moved.Length / _corners;
            foreach (var part in animator.GetComponentsInChildren(_hidden.BoneUpdater, true))
            {
                var clips = _hidden.ClipsOf(part);
                if (clips == null || !clips.Contains(_stock)) continue;
                var name = part.gameObject.name;
                _bones[name] = _hidden.NewBoneClip(_name, clips[_stock], _frames, Between, (frame, place, turn) =>
                {
                    var (at, way) = Hang(name, frame, To(place), new Plain.Quaternion(turn.x, turn.y, turn.z, turn.w));
                    return (new Vector3(at.X, at.Y, at.Z), new Quaternion(way.X, way.Y, way.Z, way.W));
                });
            }

            BentClips.Add(_name, _stock, moved);
            _body = _hidden.NewBodyClip(_name, _frames, _corners, Picture(moved.Select(one => new Plain.Vector4(one, 0f))),
                Picture(turned.Select(one => new Plain.Vector4(one.X, one.Y, one.Z, one.W))));
        }

        private void Give(object control, Component animator)
        {
            _entry ??= _hidden.NewEntry(_name, ((IDictionary)_hidden.Entries.GetValue(animator))[_stock], (float)_frames / _stockFrames);
            foreach (var part in animator.GetComponentsInChildren(_hidden.BodyUpdater, true))
            {
                var clips = _hidden.ClipsOf(part);
                if (clips != null && clips.Contains(_stock) && part.GetComponent<MeshFilter>().sharedMesh.vertexCount == _corners) clips[_name] = _body;
            }

            foreach (var part in animator.GetComponentsInChildren(_hidden.BoneUpdater, true))
            {
                if (_bones.TryGetValue(part.gameObject.name, out var bone) && _hidden.ClipsOf(part) is { } clips) clips[_name] = bone;
            }

            ((IDictionary)_hidden.Entries.GetValue(animator))[_name] = _entry;
            ((IList)_hidden.EntryList.GetValue(animator)).Add(_entry);
            // The state is added last: until now nothing has asked for the clip.
            var states = _hidden.StatesOf.GetValue(control);
            if (!_states.TryGetValue(states, out var longer)) _states[states] = longer = _hidden.WithState(states, _stock, _name, _parameter, OnlyWithStock, Pace(_frames, _stockFrames, _stockSpeed, _hidden.LengthOf(_entry)), _when);
            ((IDictionary)_hidden.Switches.GetValue(control))[_parameter] = false;
            _hidden.StatesOf.SetValue(control, longer);
        }

        private Texture2D Picture(IEnumerable<Plain.Vector4> numbers)
        {
            var picture = new Texture2D(_corners, _frames, TextureFormat.RGBAHalf, false, true) { name = _name, filterMode = _like.filterMode, wrapMode = _like.wrapMode, anisoLevel = _like.anisoLevel };
            _pictures.Add(picture);
            var halves = new ushort[_corners * _frames * 4];
            var i = 0;
            foreach (var one in numbers)
            {
                halves[i++] = Mathf.FloatToHalf(one.X);
                halves[i++] = Mathf.FloatToHalf(one.Y);
                halves[i++] = Mathf.FloatToHalf(one.Z);
                halves[i++] = Mathf.FloatToHalf(one.W);
            }

            picture.SetPixelData(halves, 0);
            picture.Apply(false, true);
            return picture;
        }

        private static Plain.Vector4[] Numbers(NativeArray<ushort> halves)
        {
            var numbers = new Plain.Vector4[halves.Length / 4];
            for (var i = 0; i < numbers.Length; i++)
            {
                numbers[i] = new Plain.Vector4(Mathf.HalfToFloat(halves[4 * i]), Mathf.HalfToFloat(halves[4 * i + 1]), Mathf.HalfToFloat(halves[4 * i + 2]), Mathf.HalfToFloat(halves[4 * i + 3]));
            }

            return numbers;
        }

        private static Plain.Vector3 To(Vector3 one) => new Plain.Vector3(one.x, one.y, one.z);

        private static Plain.Quaternion Turn(Plain.Vector4 one) => Plain.Quaternion.Normalize(new Plain.Quaternion(one.X, one.Y, one.Z, one.W));

        private sealed class SameThing : IEqualityComparer<object>
        {
            bool IEqualityComparer<object>.Equals(object one, object other) => ReferenceEquals(one, other);

            int IEqualityComparer<object>.GetHashCode(object one) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(one);
        }

        /// <summary>The names of the game's hidden parts, all in one place. Throws when one is missing.</summary>
        internal sealed class Hidden
        {
            internal readonly Type Control = Of("TimbermeshAnimatorController"), BodyUpdater = Of("VertexAnimationUpdater"), BoneUpdater = Of("NodeAnimationUpdater");
            internal readonly System.Reflection.FieldInfo AnimatorOf, StatesOf, Switches, BodyClips, BoneClips, Entries, EntryList;
            private readonly Type _bodyClip = Of("VertexAnimation"), _boneClip = Of("NodeAnimation"), _entry = Of("AnimationMetadata"), _spec = Of("TimbermeshAnimatorControllerSpec"), _state = Of("AnimatorState"), _condition = Of("AnimatorStateCondition");

            internal Hidden()
            {
                AnimatorOf = Field(Control, "_animator");
                StatesOf = Field(Control, "_spec");
                Switches = Field(Control, "_boolValues");
                BodyClips = Field(BodyUpdater, "_animationsMap");
                BoneClips = Field(BoneUpdater, "_animationsMap");
                var animator = Of("TimbermeshAnimator");
                Entries = Field(animator, "_animationMap");
                EntryList = Field(animator, "_animations");
            }

            private static Hidden _known;

            /// <summary>For those who don't make a clip of their own.</summary>
            internal static Hidden Get() => _known ??= new Hidden();

            /// <summary>Null for a part that has never been switched on, such as a new body that still waits for its file: the game reads its clips only then.</summary>
            internal IDictionary ClipsOf(Component part) => (IDictionary)(BodyUpdater.IsInstanceOfType(part) ? BodyClips : BoneClips).GetValue(part);

            /// <summary>All of a list of clips. Cast and LINQ would ask the list as a generic one, which gives pairs of another kind.</summary>
            internal static IEnumerable<(string Name, object Clip)> Entered(IDictionary clips)
            {
                foreach (DictionaryEntry one in clips) yield return ((string)one.Key, one.Value);
            }

            internal Texture Offsets(object clip) => (Texture)Get(clip, "Offsets");

            internal Texture Rotations(object clip) => (Texture)Get(clip, "Rotations");

            internal object NewBodyClip(string name, int frames, int corners, Texture offsets, Texture rotations) => Activator.CreateInstance(_bodyClip, name, frames, corners, offsets, rotations);

            /// <summary>`longer` is how much longer it takes than the clip that it is made like.</summary>
            internal object NewEntry(string name, object like, float longer) => Activator.CreateInstance(_entry, name, (float)Get(like, "Length") * longer);

            internal object NewEntry(string name, float seconds) => Activator.CreateInstance(_entry, name, seconds);

            internal float LengthOf(object entry) => (float)Get(entry, "Length");

            internal float SpeedOf(object spec, string clip) => (float)Get(StateOf(spec, clip), "Speed");

            private static object StateOf(object spec, string clip) => ((IEnumerable)Get(spec, "AnimatorStates")).Cast<object>()
                .FirstOrDefault(state => (string)Get(state, "AnimationName") == clip && ((IEnumerable)Get(state, "Conditions")).Cast<object>().Any()) ?? throw new InvalidOperationException("nothing plays the clip " + clip);

            /// <summary>`from` tells which two frames of the game's clip a frame of ours lies between, `bend` where it hangs in ours.</summary>
            internal object NewBoneClip(string name, object like, int count, Func<int, int, (int First, int Second, float Part)> from, Func<int, Vector3, Quaternion, (Vector3, Quaternion)> bend)
            {
                var stock = (int)Get(like, "FrameCount");
                var (places, turns, sizes) = (new Vector3[count], new Quaternion[count], new Vector3[count]);
                for (var frame = 0; frame < count; frame++)
                {
                    var (first, second, part) = from(frame, stock);
                    var place = Vector3.Lerp((Vector3)Call(like, "GetPositionUnsafe", first), (Vector3)Call(like, "GetPositionUnsafe", second), part);
                    var turn = Quaternion.Slerp((Quaternion)Call(like, "GetRotationUnsafe", first), (Quaternion)Call(like, "GetRotationUnsafe", second), part);
                    (places[frame], turns[frame]) = bend(frame, place, turn);
                    sizes[frame] = (Vector3)Call(like, "GetScaleUnsafe", first);
                }

                return Method(_boneClip, "Create").Invoke(null, new object[] { name, count, places, turns, sizes });
            }

            /// <summary>A copy of the list with one more switch and one more state. The game asks the last state first, so ours goes before its own.</summary>
            internal object WithState(object spec, string stock, string clip, string parameter, bool onlyWithStock, (float Speed, bool Looped)? pace, params (string Name, bool On)[] when)
            {
                var states = Get(spec, "AnimatorStates");
                var like = StateOf(spec, stock);
                var conditions = Get(like, "Conditions");
                var one = ((IEnumerable)conditions).Cast<object>().First();
                var ours = onlyWithStock ? conditions : Call(conditions, "Clear");
                foreach (var (name, on) in when)
                {
                    ours = Method(ours.GetType(), "Add", _condition).Invoke(ours, new[] { Copy(one, ("ParameterName", name), ("MustBeTrue", on)) });
                }

                var state = Copy(like, ("StateName", parameter), ("AnimationName", clip), ("Conditions", ours));
                if (pace is { } own) state = Copy(state, ("Speed", own.Speed), ("Looped", own.Looped));
                var parameters = Get(spec, "BoolParameters");
                return Copy(spec, ("BoolParameters", Method(parameters.GetType(), "Add", typeof(string)).Invoke(parameters, new object[] { parameter })),
                    ("AnimatorStates", Method(states.GetType(), "Add", _state).Invoke(states, new[] { state })));
            }

            private static object Copy(object record, params (string Name, object Value)[] changes)
            {
                var copy = Method(record.GetType(), "<Clone>$").Invoke(record, null);
                foreach (var (name, value) in changes) Property(record.GetType(), name).SetValue(copy, value);
                return copy;
            }

            private static Type Of(string name) => Type.GetType($"Timberborn.TimbermeshAnimations.{name}, Timberborn.TimbermeshAnimations", true);

            private static System.Reflection.FieldInfo Field(Type type, string name) => AccessTools.Field(type, name) ?? throw new MissingFieldException(type.Name, name);

            private static System.Reflection.PropertyInfo Property(Type type, string name) => AccessTools.Property(type, name) ?? throw new MissingMemberException(type.Name, name);

            private static System.Reflection.MethodInfo Method(Type type, string name, params Type[] takes) =>
                (takes.Length == 0 ? AccessTools.Method(type, name) : AccessTools.Method(type, name, takes)) ?? throw new MissingMethodException(type.Name, name);

            private static object Get(object from, string name) => Property(from.GetType(), name).GetValue(from);

            private static object Call(object on, string name, params object[] with) => Method(on.GetType(), name, with.Select(one => one.GetType()).ToArray()).Invoke(on, with);
        }
    }
}
