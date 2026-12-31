using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Timberborn.CharacterModelSystem;
using Timberborn.SingletonSystem;
using UnityEngine;
using Plain = System.Numerics;

namespace BeaverKit
{
    /// <summary>
    /// Beavers and bots that pull a cart or a sled. The vehicle is a Transform of the other mod: it rolls behind the beaver as on a rope, and an adult
    /// leans into it with both arms back. Kits, and bots, walk as usual in front of it. A vehicle can also be pushed: then it is held in front.
    /// </summary>
    public sealed class Pulling : ILateUpdatableSingleton, IUnloadableSingleton
    {
        private readonly List<Team> _teams = new List<Team>();
        private readonly PullClip _clip = new PullClip();
        private readonly PoseMotion _push = PushOf(null), _botPush = PushOf("Bot");

        public Pulling() => Current = this;

        internal static Pulling Current { get; private set; }

        public void Unload()
        {
            _teams.Clear();
            _clip.Dispose();
            _push.Dispose();
            _botPush.Dispose();
            if (Current == this) Current = null;
        }

        internal bool Start(KitBeaver beaver, string owner, Transform vehicle, float rope, bool pushes = false)
        {
            if (!KitSettings.Moves || !vehicle || owner == null || rope <= 0f || !beaver.Alive || beaver.PlacedBy != null && beaver.PlacedBy != owner) return false;
            var team = Find(beaver);
            if (team != null && team.Owner != owner || _teams.Any(other => other != team && other.Vehicle == vehicle)) return false;
            if (team != null && team.Pushes != pushes)
            {
                End(team);
                team = null;
            }

            Poser.Current?.Stop(beaver);
            if (team == null) _teams.Add(team = new Team(beaver, owner, pushes));
            var other = team.Vehicle != vehicle;
            team.Vehicle = vehicle;
            team.Rope = rope;
            if (other) team.Put();
            return true;
        }

        internal bool Stop(KitBeaver beaver, string owner)
        {
            var team = Find(beaver);
            if (team == null || team.Owner != owner) return false;
            End(team);
            return true;
        }

        internal string PulledBy(KitBeaver beaver) => Find(beaver)?.Owner;

        /// <summary>After the game has moved the beavers. Nothing to do while nobody pulls.</summary>
        public void LateUpdateSingleton()
        {
            if (_teams.Count == 0) return;
            var since = Costs.Begin();
            for (var i = _teams.Count - 1; i >= 0; i--)
            {
                var team = _teams[i];
                try
                {
                    Go(team);
                }
                catch (Exception error)
                {
                    _teams.Remove(team);
                    Log.Once($"the cart of {team.Owner} is let go after an error: {error}");
                }
            }

            Costs.End(Costs.Carts, since);
        }

        private void Go(Team team)
        {
            if (!team.Beaver || !team.Vehicle || !team.Beaver.Alive || !KitSettings.Moves)
            {
                End(team);
                return;
            }

            team.Follow();
            if (team.Leans) return;
            if (team.Pushes)
            {
                if (!PushFor(team.Beaver).Ready(team.Beaver)) return;
                PushFor(team.Beaver).Set(team.Beaver, true);
            }
            else
            {
                if (team.Beaver.IsKit || team.Beaver.IsBot || !_clip.GiveTo(team.Beaver)) return;
                team.Beaver.GetComponent<CharacterAnimator>().SetBool(PullClip.Parameter, true);
            }

            team.Leans = true;
        }

        private Team Find(KitBeaver beaver)
        {
            foreach (var team in _teams) if (team.Beaver == beaver) return team;
            return null;
        }

        private void End(Team team)
        {
            _teams.Remove(team);
            if (!team.Leans || !team.Beaver) return;
            if (team.Pushes) PushFor(team.Beaver).Set(team.Beaver, false);
            else team.Beaver.GetComponent<CharacterAnimator>().SetBool(PullClip.Parameter, false);
        }

        private PoseMotion PushFor(KitBeaver beaver) => beaver.IsBot ? _botPush : _push;

        private static BeaverPoseHand Handle => new BeaverPoseHand { On = "Chest", X = .12f, Y = -.07f, Z = .07f };

        /// <summary>Both hands on the handles, over the game's walk. It is written like the pose files of other mods.</summary>
        internal static PoseMotion PushOf(string age)
        {
            var pose = FilePose.From(new BeaverPoseSpec
            {
                Id = "PushingCart", Age = age, From = "Walking", Seconds = 1f, Repeats = true,
                Keys = ImmutableArray.Create(new BeaverPoseKey
                {
                    RightHand = Handle, LeftHand = Handle, Body = new BeaverPoseBody { Lean = 12f }
                })
            }, out var problem);
            return new PoseMotion(pose ?? throw new InvalidOperationException(problem));
        }

        private sealed class Team
        {
            internal readonly KitBeaver Beaver;
            internal readonly string Owner;
            private readonly CharacterModel _model;
            internal Transform Vehicle;
            internal float Rope;
            internal bool Leans;

            internal readonly bool Pushes;

            internal Team(KitBeaver beaver, string owner, bool pushes)
            {
                Pushes = pushes;
                Beaver = beaver;
                Owner = owner;
                _model = beaver.GetComponent<CharacterModel>();
            }

            internal void Put() => Vehicle.SetPositionAndRotation(_model.Position + _model.Rotation * Vector3.forward * (Pushes ? Rope : -Rope), _model.Rotation);

            /// <summary>It turns towards the beaver like a real one, and stands still while the rope is loose.</summary>
            internal void Follow()
            {
                if (Pushes)
                {
                    Put();
                    return;
                }

                var rope = _model.Position - Vehicle.position;
                var length = rope.magnitude;
                if (length > Rope * 4f) Put(); // the beaver took a zipline or a tube
                else if (length > Rope) Vehicle.SetPositionAndRotation(_model.Position - rope / length * Rope, Quaternion.LookRotation(rope));
            }
        }
    }

    /// <summary>The clip of a pulling adult: the game's own walk, bent into the pose of <see cref="PullPose"/>.</summary>
    internal sealed class PullClip : MadeClip
    {
        internal const string Parameter = "PullingCart";
        internal const string ClipName = "BeaverAdult_pull_cart";
        private static readonly string[] Leaning = { "#Head", "#Teeth", "#Backpack", "#CarriedInHands" };

        internal PullClip() : base(ClipName, "BeaverAdult_walk", "BeaverAdult_A-pose", Parameter, (Parameter, true), ("Walking", true), ("Swimming", false))
        {
        }

        protected override string WithoutIt => "beavers that pull walk as usual";

        protected override (Plain.Vector3[], Plain.Quaternion[]) Make(Plain.Vector3[] rest, Plain.Quaternion[] flat, Plain.Vector3[] moved, Plain.Quaternion[] turned, int[] triangles, float stockSpeed) =>
            PullPose.Bend(rest, flat, moved, turned) ? (moved, turned) : (null, null);

        protected override (Plain.Vector3, Plain.Quaternion) Hang(string part, int frame, Plain.Vector3 place, Plain.Quaternion turn) =>
            Leaning.Contains(part) ? PullPose.LeanWhole(place, turn) : (place, turn);
    }
}
