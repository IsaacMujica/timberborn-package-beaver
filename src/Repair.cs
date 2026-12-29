using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace BeaverKit
{
    /// <summary>What a modder has changed in one copied animation, so that it fits a body on which the copy alone doesn't look right.</summary>
    internal readonly struct Repair : IEquatable<Repair>
    {
        internal const float MostArms = 2f, MostHeight = .5f, MostHands = .2f;

        /// <summary>1 leaves it as it is.</summary>
        internal static readonly Repair None = new Repair(1f, 0f, 0f);

        /// <summary>How much of the arms' swing is left: 0 keeps them where they are on average, 2 swings twice as far.</summary>
        internal readonly float Arms;

        /// <summary>The whole body higher or lower, and each hand further out or in. In tiles.</summary>
        internal readonly float Height, Hands;

        internal Repair(float arms, float height, float hands) => (Arms, Height, Hands) = (arms, height, hands);

        internal bool IsNone => Equals(None);

        public bool Equals(Repair other) => Arms == other.Arms && Height == other.Height && Hands == other.Hands;

        public override bool Equals(object other) => other is Repair one && Equals(one);

        public override int GetHashCode() => (Arms, Height, Hands).GetHashCode();

        private static readonly int[][] ArmLimbs = { new[] { (int)Limb.ArmPlus, (int)Limb.ForearmPlus, (int)Limb.HandPlus }, new[] { (int)Limb.ArmMinus, (int)Limb.ForearmMinus, (int)Limb.HandMinus } };

        /// <summary>Changes how far the arms swing, before the limbs are put together. `turns` is for each frame and limb.</summary>
        internal void Swing(Quaternion[][] turns)
        {
            if (Arms == 1f) return;
            foreach (var arm in ArmLimbs)
            {
                // How each part is turned as seen from the one that it hangs on, before anything is changed.
                var own = arm.Select(limb => turns.Select(frame => Quaternion.Normalize(Quaternion.Conjugate(frame[Limbs.All[limb].Parent]) * frame[limb])).ToArray()).ToArray();
                for (var part = 0; part < arm.Length; part++)
                {
                    var middle = Middle(own[part]);
                    for (var f = 0; f < turns.Length; f++)
                    {
                        turns[f][arm[part]] = Quaternion.Normalize(turns[f][Limbs.All[arm[part]].Parent] * middle * Times(Quaternion.Conjugate(middle) * own[part][f], Arms));
                    }
                }
            }
        }

        /// <summary>Moves both hands out or in, by turning each arm at its shoulder. The joints of the arms have to be put together again after it.</summary>
        internal void Spread(Quaternion[] turns, Vector3[] joints)
        {
            if (Hands == 0f) return;
            foreach (var arm in ArmLimbs)
            {
                var (shoulder, hand) = (joints[arm[0]], joints[arm[2]]);
                var side = Limbs.Side(arm[0]);
                var turn = BodyCopy.Between(hand - shoulder, hand + Vector3.Transform(new Vector3(side * Hands, 0f, 0f), turns[(int)Limb.Chest]) - shoulder);
                foreach (var limb in arm) turns[limb] = Quaternion.Normalize(turn * turns[limb]);
            }
        }

        private static Quaternion Middle(Quaternion[] turns)
        {
            var sum = default(Quaternion);
            foreach (var turn in turns) sum += Quaternion.Dot(sum, turn) < 0f ? -turn : turn;
            return Quaternion.Normalize(sum);
        }

        /// <summary>The same turn, but `much` as far.</summary>
        private static Quaternion Times(Quaternion turn, float much)
        {
            if (turn.W < 0f) turn = -turn;
            var axis = new Vector3(turn.X, turn.Y, turn.Z);
            var size = axis.Length();
            return size < 1e-6f ? Quaternion.Identity : Quaternion.CreateFromAxisAngle(axis / size, 2f * MathF.Atan2(size, turn.W) * much);
        }
    }
}
