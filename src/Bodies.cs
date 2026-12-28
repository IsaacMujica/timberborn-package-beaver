using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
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

        public BodyShop(ISpecService specs, OptimizedPrefabInstantiator maker)
        {
            _specs = specs;
            _maker = maker;
        }

        internal int Worn => _worn.Count;

        /// <summary>Throws when the file is missing or wrong. The model isn't shown before Wear.</summary>
        internal Body Make(string path, Transform model, IReadOnlyList<Renderer> own)
        {
            var thing = MakeThing(path, model);
            try
            {
                thing.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
                // Null for a model without animations: it just goes where the beaver goes.
                var animator = thing.GetComponentInChildren<IAnimator>(true);
                if (animator != null && !_clips.ContainsKey(path)) _clips[path] = Clips.Of(animator);
                return new Body(path, thing, animator, model.GetComponent<IAnimator>() ?? model.GetComponentInChildren<IAnimator>(true), own);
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

        internal void Wear(Body body)
        {
            foreach (var renderer in body.Own) if (renderer) renderer.forceRenderingOff = true;
            body.Thing.SetActive(true);
            _worn.Add(body);
        }

        internal void TakeOff(Body body)
        {
            _worn.Remove(body);
            foreach (var renderer in body.Own) if (renderer) renderer.forceRenderingOff = false;
            if (body.Thing) body.Thing.SetActive(false);
        }

        /// <summary>After the game has moved its own animations. Nothing to do while nobody wears another body.</summary>
        public void LateUpdateSingleton()
        {
            for (var i = _worn.Count - 1; i >= 0; i--)
            {
                var body = _worn[i];
                // Its beaver was deleted, or stands inside a building where nobody sees it.
                if (!body.Thing) _worn.RemoveAt(i);
                else if (body.Animator != null && body.Thing.activeInHierarchy) Copy(body);
            }
        }

        public void Unload() => _worn.Clear();

        private void Copy(Body body)
        {
            var wanted = body.Leader.AnimationName;
            if (wanted == null || body.Leader.AnimationLength <= 0f) return;
            if (!ReferenceEquals(wanted, body.Playing))
            {
                body.Playing = wanted;
                if (!_matches.TryGetValue((body.Path, wanted), out var clip)) _matches[(body.Path, wanted)] = clip = ClipNames.Best(wanted, _clips[body.Path]);
                body.Animator.Play(clip, Clips.IsLooped(body.Leader));
            }

            body.Animator.SetTime(body.Leader.RepeatedTime / body.Leader.AnimationLength * body.Animator.AnimationLength);
        }

        /// <summary>The game's animator tells neither its list of clips nor whether one repeats.</summary>
        internal static class Clips
        {
            internal static readonly Type Animator = Type.GetType("Timberborn.TimbermeshAnimations.TimbermeshAnimator, Timberborn.TimbermeshAnimations", true);
            internal static readonly System.Reflection.FieldInfo All = AccessTools.Field(Animator, "_animations");
            internal static readonly System.Reflection.FieldInfo Looped = AccessTools.Field(Animator, "_looped");
            internal static readonly System.Reflection.PropertyInfo Name = AccessTools.Property(All.FieldType.GetGenericArguments()[0], "Name");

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
        internal string Playing;

        internal Body(string path, GameObject thing, IAnimator animator, IAnimator leader, IReadOnlyList<Renderer> own)
        {
            Path = path;
            Thing = thing;
            Animator = animator;
            Leader = leader;
            Own = own;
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
