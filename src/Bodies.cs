using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Timberborn.BaseComponentSystem;
using Timberborn.BlueprintSystem;
using Timberborn.PrefabOptimization;
using Timberborn.SingletonSystem;
using Timberborn.TimbermeshAnimations;
using UnityEngine;

namespace BeaverKit
{
    /// <summary>
    /// Other bodies for single beavers. The game's own body stays in place, unseen, because hats, tools and backpacks hang on its bones and the
    /// game steers its animations. The other body copies what it plays, frame by frame.
    /// </summary>
    public sealed class BodyShop : ILateUpdatableSingleton, IUnloadableSingleton
    {
        private readonly ISpecService _specs;
        private readonly OptimizedPrefabInstantiator _maker;
        private readonly Dictionary<string, IReadOnlyList<string>> _clips = new Dictionary<string, IReadOnlyList<string>>();
        private readonly Dictionary<(string Body, string Wanted), string> _matches = new Dictionary<(string, string), string>();
        private readonly List<Body> _worn = new List<Body>();

        private readonly GlbBodies _files;

        public BodyShop(ISpecService specs, OptimizedPrefabInstantiator maker, GlbBodies files)
        {
            _files = files;
            _specs = specs;
            _maker = maker;
        }

        internal int Worn => _worn.Count;

        /// <summary>Throws when the file is missing or wrong. The model isn't shown before Wear.</summary>
        internal Body Make(string path, BaseComponent beaver, Transform model, IReadOnlyList<Renderer> own, bool kit, bool asKit, bool ownPicture)
        {
            var kind = GlbBodies.Is(path) ? _files.Get(path, asKit, beaver) : null;
            var thing = MakeThing(kind == null ? path : GlbBodies.Blank, model);
            try
            {
                thing.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
                if (kind != null)
                {
                    var leader = Clips.LeaderOf(beaver);
                    return new Body(path, thing, thing.GetComponentInChildren<IAnimator>(true) ?? throw new InvalidOperationException("the blank model has no animation"), leader, own) { Glb = new GlbWearer(kind, thing, leader, kit, ownPicture) };
                }

                // Null for a model without animations: it just goes where the beaver goes.
                var animator = thing.GetComponentInChildren<IAnimator>(true);
                if (animator != null && !_clips.ContainsKey(path)) _clips[path] = Clips.Of(animator);
                return new Body(path, thing, animator, Clips.LeaderOf(beaver), own);
            }
            catch
            {
                UnityEngine.Object.Destroy(thing);
                throw;
            }
        }

        /// <summary>A model from a file, not shown yet. Throws when the file is missing or wrong.</summary>
        internal GameObject MakeThing(string path, Transform parent)
        {
            var thing = _maker.InstantiateInactive(_specs.GetBlueprint(path), parent);
            thing.name = "BeaverKit.Model";
            if (thing.GetComponentsInChildren<Renderer>(true).Length > 0) return thing;
            UnityEngine.Object.Destroy(thing);
            throw new InvalidOperationException($"{path} has no model in it");
        }

        /// <summary>A body from a .glb file shows when it is ready, some frames later.</summary>
        internal void Wear(Body body)
        {
            _worn.Add(body);
            if (body.Glb == null) Show(body);
        }

        private static void Show(Body body)
        {
            body.Seen = true;
            body.Parts = body.Thing.GetComponentsInChildren<Renderer>(true);
            foreach (var renderer in body.Own) if (renderer) renderer.forceRenderingOff = true;
            body.Thing.SetActive(true);
        }

        internal void TakeOff(Body body)
        {
            _worn.Remove(body);
            foreach (var renderer in body.Own) if (renderer) renderer.forceRenderingOff = false;
            if (body.Thing) body.Thing.SetActive(false);
            body.Seen = false;
            body.Playing = null;
            body.Glb?.LetGo();
        }

        /// <summary>After the game has moved its own animations. Nothing to do while nobody wears another body.</summary>
        public void LateUpdateSingleton()
        {
            if (_worn.Count == 0) return;
            var since = Costs.Begin();
            for (var i = _worn.Count - 1; i >= 0; i--)
            {
                // More than one goes when the look of a body has failed below.
                if (i >= _worn.Count) continue;
                var body = _worn[i];
                // Its beaver was deleted, or stands inside a building where nobody sees it.
                if (!body.Thing) _worn.RemoveAt(i);
                else if (body.Glb != null) Follow(body, false);
                else if (body.Animator != null && body.Thing.activeInHierarchy)
                {
                    try
                    {
                        Copy(body, false);
                    }
                    catch (Exception error)
                    {
                        TakeOff(body);
                        body.Failed?.Invoke(error);
                    }
                }
            }

            Costs.End(Costs.Bodies, since);
        }

        /// <summary>
        /// In a large town most beavers are outside the picture, and then only a change of the animation is followed: moving them costs more than all the rest here.
        /// `always` is for a photo, which is taken before Unity knows that our camera sees them.
        /// </summary>
        private void Follow(Body body, bool always)
        {
            // Unseen itself until it is ready, so its place in the beaver counts.
            if (!body.Holder.activeInHierarchy || !body.Glb.Done) return;
            try
            {
                var (leader, wanted) = (body.Leader, body.Leader.AnimationName);
                if (wanted == null || leader.AnimationLength <= 0f) return;
                if (!body.Seen || !ReferenceEquals(wanted, body.Playing))
                {
                    if (!_matches.TryGetValue((body.Path, wanted), out var clip)) _matches[(body.Path, wanted)] = clip = body.Glb.Best(wanted);
                    var looped = Clips.IsLooped(leader);
                    if (body.Glb.Move(clip, looped) is { } move)
                    {
                        if (!body.Seen)
                        {
                            body.Glb.Fill();
                            Show(body);
                            body.Appeared?.Invoke();
                        }

                        body.Glb.Play(body.Animator, move, looped, leader.AnimationLength);
                        body.Playing = wanted;
                        always = true;
                    }
                    else if (!body.Seen) return;
                }

                if (!always && !body.IsOnScreen) return;
                var part = leader.RepeatedTime / leader.AnimationLength;
                // Nothing moves in a paused game.
                var still = !always && part == body.Part;
                if (!still) body.Animator.SetTime(part * body.Animator.AnimationLength);
                body.Part = part;
                // While the next animation is being made it still plays the last one, and hats would be somewhere between.
                if (ReferenceEquals(wanted, body.Playing)) body.Glb.Hang(part, wanted, still);
            }
            catch (Exception error)
            {
                TakeOff(body);
                body.Failed?.Invoke(error);
            }
        }

        /// <summary>Brings it to where its beaver is in its animation right now. False while the file is still being made ready.</summary>
        internal bool Keep(Body body)
        {
            if (body == null) return true;
            if (body.Glb != null)
            {
                Follow(body, true);
                return body.Seen && ReferenceEquals(body.Playing, body.Leader.AnimationName);
            }

            if (body.Animator != null) Copy(body, true);
            return true;
        }

        public void Unload() => _worn.Clear();

        /// <summary>After the file has changed. Whoever wore it must have taken it off.</summary>
        internal void Forget(string path)
        {
            _files.Forget(path);
            foreach (var key in _matches.Keys.Where(key => key.Body == path).ToList()) _matches.Remove(key);
        }

        private void Copy(Body body, bool always)
        {
            var wanted = body.Leader.AnimationName;
            if (wanted == null || body.Leader.AnimationLength <= 0f) return;
            if (!ReferenceEquals(wanted, body.Playing))
            {
                body.Playing = wanted;
                if (!_matches.TryGetValue((body.Path, wanted), out var clip)) _matches[(body.Path, wanted)] = clip = ClipNames.Best(BentClips.StockOf(wanted), _clips[body.Path]);
                body.Animator.Play(clip, Clips.IsLooped(body.Leader));
                always = true;
            }

            var part = body.Leader.RepeatedTime / body.Leader.AnimationLength;
            if (!always && (part == body.Part || !body.IsOnScreen)) return;
            body.Animator.SetTime(part * body.Animator.AnimationLength);
            body.Part = part;
        }

        /// <summary>The game's animator tells neither its list of clips nor whether one repeats.</summary>
        internal static class Clips
        {
            internal static readonly Type Animator = Type.GetType("Timberborn.TimbermeshAnimations.TimbermeshAnimator, Timberborn.TimbermeshAnimations", true);
            internal static readonly System.Reflection.FieldInfo All = AccessTools.Field(Animator, "_animations");
            internal static readonly System.Reflection.FieldInfo Looped = AccessTools.Field(Animator, "_looped");
            internal static readonly System.Reflection.PropertyInfo Name = AccessTools.Property(All.FieldType.GetGenericArguments()[0], "Name");

            private static readonly Type Control = Type.GetType("Timberborn.TimbermeshAnimations.TimbermeshAnimatorController, Timberborn.TimbermeshAnimations", true);
            private static readonly System.Reflection.FieldInfo AnimatorOf = AccessTools.Field(Control, "_animator");

            /// <summary>The one that the beaver's own controller moves. Another mod may have hung more animated models on the beaver, so the first one found could be wrong.</summary>
            internal static IAnimator LeaderOf(BaseComponent beaver) => (IAnimator)AnimatorOf.GetValue(beaver.AllComponents.Single(Control.IsInstanceOfType));

            internal static IReadOnlyList<string> Of(IAnimator animator) => ((IEnumerable)All.GetValue(animator)).Cast<object>().Select(clip => (string)Name.GetValue(clip)).ToList();

            internal static bool IsLooped(IAnimator animator) => (bool)Looped.GetValue(animator);
        }
    }

    /// <summary>Another body of one beaver, worn or put away.</summary>
    internal sealed class Body
    {
        internal readonly string Path;
        internal readonly GameObject Thing;
        internal readonly IAnimator Animator, Leader;
        /// <summary>The parts of the game's own body.</summary>
        internal readonly IReadOnlyList<Renderer> Own;
        /// <summary>The part of the beaver that it hangs on. Asking Unity for it again in every frame costs time.</summary>
        internal readonly GameObject Holder;
        internal Renderer[] Parts = Array.Empty<Renderer>();
        internal string Playing;
        /// <summary>How much of the animation was over when it was moved last.</summary>
        internal float Part = -1f;
        /// <summary>Only for a body from a .glb file.</summary>
        internal GlbWearer Glb;
        internal bool Seen;
        internal Action Appeared;
        internal Action<Exception> Failed;

        internal Body(string path, GameObject thing, IAnimator animator, IAnimator leader, IReadOnlyList<Renderer> own)
        {
            Path = path;
            Thing = thing;
            Animator = animator;
            Leader = leader;
            Own = own;
            Holder = thing.transform.parent.gameObject;
        }

        /// <summary>By the last picture that was drawn, of any camera, and its shadow counts too.</summary>
        internal bool IsOnScreen
        {
            get
            {
                foreach (var part in Parts) if (part && part.isVisible) return true;
                return false;
            }
        }
    }

    /// <summary>
    /// Finds the clip of another model that fits best: "BeaverAdult_walk_log" plays "Mouse_walk_log", or else "Mouse_walk", or else "Mouse_idle".
    /// What stands before the first _ is the model's own name and doesn't count.
    /// </summary>
    internal static class ClipNames
    {
        // The game's words for the same thing differ between its own models.
        private static readonly (string From, string To)[] Same =
        {
            ("floating", "swim_idle"), ("floating", "swimming"), ("swimming", "swim"), ("swim", "swimming"), ("working", "work"), ("work", "working"), ("dying", "death"), ("death", "dead"), ("run", "walk"), ("pull", "walk"), ("walk", "run"),
            ("sleeping", "sitting"), ("dig", "digging"), ("flying", "Zipline")
        };

        internal static string Best(string wanted, IReadOnlyList<string> have)
        {
            var word = Move(wanted);
            var tried = new HashSet<string>();
            return Try(word) ?? Find("idle") ?? have[0];

            string Try(string move)
            {
                for (var part = move; part != ""; part = Shorter(part))
                {
                    if (!tried.Add(part)) continue;
                    if (Find(part) is { } found) return found;
                    foreach (var same in Same)
                    {
                        if (string.Equals(same.From, part, StringComparison.OrdinalIgnoreCase) && Try(same.To) is { } other) return other;
                    }
                }

                return null;
            }

            string Find(string move) => have.FirstOrDefault(clip => string.Equals(Move(clip), move, StringComparison.OrdinalIgnoreCase));
        }

        private static string Move(string clip) => clip.Substring(clip.IndexOf('_') + 1);

        private static string Shorter(string move) => move.LastIndexOf('_') is var end && end > 0 ? move.Substring(0, end) : "";
    }
}
