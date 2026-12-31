using System;
using System.Collections.Generic;
using System.Linq;
using Timberborn.BlueprintSystem;
using Timberborn.CameraSystem;
using Timberborn.SingletonSystem;
using Timberborn.TimbermeshAnimations;
using Timberborn.WalkingSystem;
using UnityEngine;

namespace BeaverKit
{
    /// <summary>
    /// The poses of this town, and the beavers that play one outside of a building's places. It only turns switches of the animator, so the beaver goes on
    /// with what it does, and nothing of it is saved.
    /// </summary>
    public sealed class Poser : IUpdatableSingleton, ILateUpdatableSingleton, IUnloadableSingleton
    {
        // The first beaver waits for its clip. After this long, the moment is over. In real seconds: the graphics card isn't faster in a fast game.
        private const float Patience = 3f;

        /// <summary>Between the game's x3 and x7. Two seconds of the game are less than a third of a second there, so nobody would know a wave for one.</summary>
        internal const float FastestGame = 3.5f;

        private readonly ISpecService _specs;
        private readonly BlueprintSourceService _sources;
        private readonly BodyShop _shop;
        private readonly Dictionary<KitBeaver, Turn> _plays = new Dictionary<KitBeaver, Turn>();
        private readonly List<KitBeaver> _over = new List<KitBeaver>();
        private readonly HandThings _things;
        private Dictionary<string, PoseMotion> _motions;

        public Poser(ISpecService specs, BlueprintSourceService sources, BodyShop shop, CameraService camera)
        {
            _specs = specs;
            _sources = sources;
            _shop = shop;
            _things = new HandThings(shop, new Sight(camera));
            Current = this;
            KitSettings.Changed += OnSettings;
        }

        internal static Poser Current { get; private set; }

        internal string Report => $"{Motions.Count - ActionPose.All.Length} poses from files, {_plays.Count} beavers play one";

        /// <summary>Set by Actions, which comes after this one.</summary>
        internal Func<KitBeaver, bool> IsAtPlace { get; set; } = _ => false;

        private Dictionary<string, PoseMotion> Motions => _motions ??= Read();

        internal PoseMotion Find(string id) => id != null && Motions.TryGetValue(id, out var motion) ? motion : null;

        /// <summary>One more pose, as if it had been in a file. It needs a name that was never used in this game, because a beaver keeps the clips of a name.</summary>
        internal PoseMotion Add(FilePose pose)
        {
            var motion = new PoseMotion(pose);
            Motions.Add(pose.Id, motion);
            return motion;
        }

        public void Unload()
        {
            KitSettings.Changed -= OnSettings;
            _plays.Clear();
            if (_motions != null) foreach (var motion in _motions.Values) motion.Dispose();
            if (Current == this) Current = null;
        }

        /// <summary>Only what goes on and on may play while the game runs very fast.</summary>
        internal static bool IsTooFast(bool repeats, float speed) => KitSettings.CalmWhenFast && !repeats && speed > FastestGame;

        internal static bool IsTooFast(Motion motion) => IsTooFast(motion.Repeats, Time.timeScale);

        /// <summary>`delay` in seconds. False when this beaver can't, or does something else already.</summary>
        internal bool Play(KitBeaver beaver, string owner, Motion motion, float delay = 0f)
        {
            if (IsTooFast(motion) || !CanPlay(beaver) || !motion.IsFor(beaver.IsKit, beaver.IsBot) || motion.Failed(beaver)) return false;
            _plays.Add(beaver, new Turn(owner, motion, delay));
            return true;
        }

        internal bool CanPlay(KitBeaver beaver) =>
            KitSettings.Moves && beaver && beaver.Alive && !_plays.ContainsKey(beaver) && beaver.PlacedBy == null && Pulling.Current?.PulledBy(beaver) == null && !IsAtPlace(beaver);

        internal bool Stop(KitBeaver beaver)
        {
            if (!_plays.Remove(beaver, out var play)) return false;
            End(beaver, play);
            return true;
        }

        internal string PlayedBy(KitBeaver beaver) => _plays.TryGetValue(beaver, out var play) ? play.Owner : null;

        internal string Playing(KitBeaver beaver) => _plays.TryGetValue(beaver, out var play) ? play.Motion.Id : null;

        public void UpdateSingleton()
        {
            if (_plays.Count == 0) return;
            var since = Costs.Begin();
            foreach (var pair in _plays)
            {
                try
                {
                    if (!Go(pair.Key, pair.Value, Time.deltaTime)) _over.Add(pair.Key);
                }
                catch (Exception error)
                {
                    pair.Value.Motion.Break(error);
                    _over.Add(pair.Key);
                }
            }

            foreach (var beaver in _over) Stop(beaver);
            _over.Clear();
            Costs.End(Costs.Poses, since);
        }

        public void LateUpdateSingleton()
        {
            var since = Costs.Begin();
            _things.Follow();
            Costs.End(Costs.Things, since);
        }

        /// <summary>False when it is over.</summary>
        private static bool Go(KitBeaver beaver, Turn play, float passed)
        {
            if (!beaver || !beaver.Alive || beaver.PlacedBy != null || Pulling.Current?.PulledBy(beaver) != null) return false;
            if (play.Motion.Broken || IsTooFast(play.Motion)) return false;
            play.Time += passed;
            if (play.Time < 0f) return true;
            if (!play.Motion.Walking && !beaver.GetComponent<Walker>().Stopped()) return false;
            if (!play.On)
            {
                play.Waited += Time.unscaledDeltaTime;
                if (play.Motion.Failed(beaver) || play.Waited > Patience) return false;
                if (!play.Motion.Ready(beaver)) return true;
                play.On = true;
                play.Time = 0f;
                play.Motion.Set(beaver, true);
                return true;
            }

            return play.Motion.Repeats || play.Time < play.Motion.Seconds;
        }

        private static void End(KitBeaver beaver, Turn play)
        {
            if (play.On && beaver) play.Motion.Set(beaver, false);
        }

        /// <summary>A pose with things in the hand is on now, wherever the beaver plays it.</summary>
        internal void Hold(KitBeaver beaver, PoseMotion motion, bool on) => _things.Hold(beaver, motion, on);

        private void OnSettings()
        {
            if (KitSettings.Moves) return;
            foreach (var beaver in _plays.Keys.ToList()) Stop(beaver);
        }

        private Dictionary<string, PoseMotion> Read()
        {
            var motions = ActionPose.All.ToDictionary(pose => pose.Name, pose => new PoseMotion(pose));
            try
            {
                foreach (var spec in _specs.GetSpecs<BeaverPoseSpec>())
                {
                    var pose = FilePose.From(spec, out var problem);
                    if (pose == null)
                    {
                        Log.Problem($"pose {spec.Id} of {SourceOf(spec)} is left out: {problem}");
                        continue;
                    }

                    if (motions.ContainsKey(pose.Id)) Log.Problem($"pose {pose.Id} is there twice. The one of {SourceOf(spec)} counts");
                    motions[pose.Id] = new PoseMotion(pose);
                }
            }
            catch (Exception error)
            {
                Log.Problem("a pose file can't be read, so it and the ones after it are left out: " + error);
            }

            if (motions.Count > ActionPose.All.Length) Log.Write($"{motions.Count - ActionPose.All.Length} poses: {string.Join(", ", motions.Keys.Skip(ActionPose.All.Length))}");
            return motions;
        }

        private string SourceOf(BeaverPoseSpec spec)
        {
            try
            {
                return string.Join(" + ", _sources.Get(spec.Blueprint).Sources.Distinct());
            }
            catch (KeyNotFoundException)
            {
                return "an unknown mod";
            }
        }

        private sealed class Turn
        {
            internal readonly string Owner;
            internal readonly Motion Motion;
            /// <summary>Below 0 it hasn't begun.</summary>
            internal float Time;
            /// <summary>For its clip.</summary>
            internal float Waited;
            internal bool On;

            internal Turn(string owner, Motion motion, float delay) => (Owner, Motion, Time) = (owner, motion, -delay);
        }
    }

    /// <summary>What beavers hold while a pose plays. Each beaver keeps its things, unseen, for the next time.</summary>
    internal sealed class HandThings
    {
        // Shadows of what is just outside of the picture fall into it.
        private const float Margin = 3f;

        private readonly BodyShop _shop;
        private readonly Sight _sight;
        private readonly Dictionary<(KitBeaver, PoseMotion), List<Held>> _made = new Dictionary<(KitBeaver, PoseMotion), List<Held>>();
        private readonly List<Held> _shown = new List<Held>();
        private readonly HashSet<PoseMotion> _broken = new HashSet<PoseMotion>();

        internal HandThings(BodyShop shop, Sight sight) => (_shop, _sight) = (shop, sight);

        internal void Hold(KitBeaver beaver, PoseMotion motion, bool on)
        {
            if (motion.Things.Count == 0 || _broken.Contains(motion)) return;
            if (!_made.TryGetValue((beaver, motion), out var things))
            {
                if (!on) return;
                try
                {
                    _made[(beaver, motion)] = things = Make(beaver, motion);
                }
                catch (Exception error)
                {
                    Break(motion, error);
                    return;
                }
            }

            foreach (var thing in things)
            {
                if (on) _shown.Add(thing);
                else _shown.Remove(thing);
                if (!on && thing.Thing) thing.Thing.SetActive(false);
            }
        }

        /// <summary>After the game has moved its animations.</summary>
        internal void Follow()
        {
            for (var i = _shown.Count - 1; i >= 0; i--)
            {
                // More than one goes when a pose is switched off below.
                if (i >= _shown.Count) continue;
                var held = _shown[i];
                if (!held.Thing)
                {
                    _shown.RemoveAt(i);
                    continue;
                }

                try
                {
                    held.Follow(_sight);
                }
                catch (Exception error)
                {
                    Break(held.Motion, error);
                }
            }

            if (_shown.Count == 0 && _made.Count > 200) foreach (var gone in _made.Keys.Where(key => !key.Item1).ToList()) _made.Remove(gone);
        }

        /// <summary>The pose goes on with empty hands. An error here must never reach the game, or the game stops.</summary>
        private void Break(PoseMotion motion, Exception error)
        {
            if (_broken.Add(motion)) Log.Problem($"pose {motion.Id} plays without its things until the next load: {error}");
            foreach (var held in _shown) if (held.Motion == motion && held.Thing) held.Thing.SetActive(false);
            _shown.RemoveAll(held => held.Motion == motion);
        }

        private List<Held> Make(KitBeaver beaver, PoseMotion motion)
        {
            var things = new List<Held>();
            foreach (var clip in motion.ClipsOf(beaver))
            {
                if (clip.Failed || !(clip.BodyOf(beaver) is { } body) || !(clip.AnimatorOf(beaver) is { } animator)) continue;
                for (var i = 0; i < clip.Held.Length; i++)
                {
                    var thing = beaver.GetComponent<BeaverLooks>().MakeHeld(motion.Things[i].Model, body);
                    thing.transform.localScale = Vector3.one * clip.Held[i].Scale;
                    things.Add(new Held(motion, thing, body, clip.Name, clip.Held[i], animator));
                }
            }

            return things;
        }

        private sealed class Held
        {
            internal readonly PoseMotion Motion;
            internal readonly GameObject Thing;
            private readonly Transform _body;
            private readonly string _clip;
            private readonly HeldPlaces _places;
            private readonly IAnimator _animator;

            internal Held(PoseMotion motion, GameObject thing, Transform body, string clip, HeldPlaces places, IAnimator animator) =>
                (Motion, Thing, _body, _clip, _places, _animator) = (motion, thing, body, clip, places, animator);

            internal void Follow(Sight sight)
            {
                var plays = _animator.AnimationName == _clip;
                if (Thing.activeSelf != plays) Thing.SetActive(plays);
                if (!plays || _animator.AnimationLength <= 0f) return;
                // Its place comes from the time of the clip alone, so it is right again as soon as it is looked at.
                if (!sight.IsAround(_body.position, Margin)) return;
                var frames = _places.Places.Length;
                var at = Mathf.Clamp01(_animator.RepeatedTime / _animator.AnimationLength) * frames;
                var first = Mathf.Min((int)at, frames - 1);
                // The last frame runs into the first one, as it does for the body.
                var next = (first + 1) % frames;
                Thing.transform.SetLocalPositionAndRotation(Vector3.Lerp(_places.Places[first], _places.Places[next], at - first), Quaternion.Slerp(_places.Turns[first], _places.Turns[next], at - first));
            }
        }
    }

    /// <summary>What the player can see now.</summary>
    internal sealed class Sight
    {
        /// <summary>In tiles. A beaver is some ten pixels high there.</summary>
        internal const float Farthest = 80f;

        private readonly CameraService _camera;
        private Matrix4x4 _view;
        private float _wide, _high;
        private int _frame = -1;

        internal Sight(CameraService camera) => _camera = camera;

        internal bool Sees(Vector3 place)
        {
            var seen = FromCamera(place);
            return IsIn(seen.x, seen.y, seen.z, _wide, _high);
        }

        /// <summary>In the picture or at most `margin` tiles outside of it, from any distance.</summary>
        internal bool IsAround(Vector3 place, float margin)
        {
            var seen = FromCamera(place);
            return IsAround(seen.x, seen.y, seen.z, _wide, _high, margin);
        }

        /// <summary>The camera is asked once in a frame.</summary>
        private Vector3 FromCamera(Vector3 place)
        {
            if (_frame != Time.frameCount)
            {
                var projection = _camera.ProjectionMatrix;
                (_view, _wide, _high, _frame) = (_camera.Transform.worldToLocalMatrix, projection[0, 0], projection[1, 1], Time.frameCount);
            }

            return _view.MultiplyPoint3x4(place);
        }

        internal static bool IsAround(float x, float y, float ahead, float wide, float high, float margin) =>
            ahead > -margin && Math.Abs(x) * wide < ahead + margin * Math.Sqrt(1f + wide * wide) && Math.Abs(y) * high < ahead + margin * Math.Sqrt(1f + high * high);

        /// <summary>`wide` and `high` are how much the picture is stretched, as the camera has it.</summary>
        internal static bool IsIn(float x, float y, float ahead, float wide, float high) => ahead > 0f && ahead < Farthest && Math.Abs(x) * wide < ahead && Math.Abs(y) * high < ahead;
    }
}
