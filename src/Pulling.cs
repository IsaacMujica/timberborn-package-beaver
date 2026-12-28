using System.Collections.Generic;
using System.Linq;
using Timberborn.CharacterModelSystem;
using Timberborn.SingletonSystem;
using UnityEngine;
using Plain = System.Numerics;

namespace BeaverKit
{
    /// <summary>
    /// Beavers and bots that pull a cart or a sled. The vehicle is a Transform of the other mod: it rolls behind the beaver as on a rope, and an adult
    /// leans into it with both arms back. Kits, and bots, walk as usual in front of it.
    /// </summary>
    public sealed class Pulling : ILateUpdatableSingleton, IUnloadableSingleton
    {
        private readonly List<Team> _teams = new List<Team>();
        private readonly PullClip _clip = new PullClip();

        public Pulling() => Current = this;

        internal static Pulling Current { get; private set; }

        public void Unload()
        {
            _teams.Clear();
            _clip.Dispose();
            if (Current == this) Current = null;
        }

        internal bool Start(KitBeaver beaver, string owner, Transform vehicle, float rope)
        {
            if (!KitSettings.Moves || !vehicle || owner == null || rope <= 0f || !beaver.Alive || beaver.PlacedBy != null && beaver.PlacedBy != owner) return false;
            var team = Find(beaver);
            if (team != null && team.Owner != owner || _teams.Any(other => other != team && other.Vehicle == vehicle)) return false;
            if (team == null) _teams.Add(team = new Team(beaver, owner));
            var other = team.Vehicle != vehicle;
            team.Vehicle = vehicle;
            team.Rope = rope;
            if (other) team.PutBehind();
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
            for (var i = _teams.Count - 1; i >= 0; i--)
            {
                var team = _teams[i];
                if (!team.Beaver || !team.Vehicle || !team.Beaver.Alive || !KitSettings.Moves)
                {
                    End(team);
                    continue;
                }

                team.Follow();
                if (team.Leans || team.Beaver.IsKit || team.Beaver.IsBot || !_clip.GiveTo(team.Beaver)) continue;
                team.Leans = true;
                team.Beaver.GetComponent<CharacterAnimator>().SetBool(PullClip.Parameter, true);
            }
        }

        private Team Find(KitBeaver beaver)
        {
            foreach (var team in _teams) if (team.Beaver == beaver) return team;
            return null;
        }

        private void End(Team team)
        {
            _teams.Remove(team);
            if (team.Leans && team.Beaver) team.Beaver.GetComponent<CharacterAnimator>().SetBool(PullClip.Parameter, false);
        }

        private sealed class Team
        {
            internal readonly KitBeaver Beaver;
            internal readonly string Owner;
            private readonly CharacterModel _model;
            internal Transform Vehicle;
            internal float Rope;
            internal bool Leans;

            internal Team(KitBeaver beaver, string owner)
            {
                Beaver = beaver;
                Owner = owner;
                _model = beaver.GetComponent<CharacterModel>();
            }

            internal void PutBehind() => Vehicle.SetPositionAndRotation(_model.Position - _model.Rotation * Vector3.forward * Rope, _model.Rotation);

            /// <summary>It turns towards the beaver like a real one, and stands still while the rope is loose.</summary>
            internal void Follow()
            {
                var rope = _model.Position - Vehicle.position;
                var length = rope.magnitude;
                if (length > Rope * 4f) PutBehind(); // the beaver took a zipline or a tube
                else if (length > Rope) Vehicle.SetPositionAndRotation(_model.Position - rope / length * Rope, Quaternion.LookRotation(rope));
            }
        }
    }

    /// <summary>The clip of a pulling adult: the game's own walk, bent into the pose of <see cref="PullPose"/>.</summary>
    internal sealed class PullClip : MadeClip
    {
        internal const string Parameter = "PullingCart";
        internal const string Name = "BeaverAdult_pull_cart";
        private static readonly string[] Leaning = { "#Head", "#Teeth", "#Backpack", "#CarriedInHands" };

        internal PullClip() : base(Name, "BeaverAdult_walk", "BeaverAdult_A-pose", Parameter, (Parameter, true), ("Walking", true), ("Swimming", false))
        {
        }

        protected override string WithoutIt => "beavers that pull walk as usual";

        protected override (Plain.Vector3[], Plain.Quaternion[]) Make(Plain.Vector3[] rest, Plain.Quaternion[] flat, Plain.Vector3[] moved, Plain.Quaternion[] turned) =>
            PullPose.Bend(rest, flat, moved, turned) ? (moved, turned) : (null, null);

        protected override (Plain.Vector3, Plain.Quaternion) Hang(string part, int frame, Plain.Vector3 place, Plain.Quaternion turn) =>
            Leaning.Contains(part) ? PullPose.LeanWhole(place, turn) : (place, turn);
    }
}
