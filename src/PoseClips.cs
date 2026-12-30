using System;
using System.Collections.Generic;
using System.Linq;
using Timberborn.BaseComponentSystem;
using Timberborn.CharacterModelSystem;
using UnityEngine;
using Plain = System.Numerics;

namespace BeaverKit
{
    /// <summary>One thing that a beaver can do with its body, whoever asks for it.</summary>
    internal abstract class Motion
    {
        internal abstract string Id { get; }

        /// <summary>One round, at normal speed of the game.</summary>
        internal abstract float Seconds { get; }

        internal abstract bool Repeats { get; }

        /// <summary>It plays over the game's walking and rests while the beaver stands. All others are for a beaver that stays where it is.</summary>
        internal virtual bool Walking => false;

        internal abstract bool IsFor(bool kit, bool bot);

        /// <summary>After an error nobody plays it any more until the next load.</summary>
        internal bool Broken { get; private set; }

        /// <summary>True once Set can be called. The first beaver may have to wait for a few frames.</summary>
        internal bool Ready(KitBeaver beaver)
        {
            if (Broken) return false;
            try
            {
                return IsReady(beaver);
            }
            catch (Exception error)
            {
                Break(error);
                return false;
            }
        }

        /// <summary>It never will be ready for a body like this.</summary>
        internal bool Failed(KitBeaver beaver)
        {
            if (Broken) return true;
            try
            {
                return HasFailed(beaver);
            }
            catch (Exception error)
            {
                Break(error);
                return true;
            }
        }

        internal void Set(KitBeaver beaver, bool on)
        {
            if (Broken && on) return;
            try
            {
                Switch(beaver, on);
            }
            catch (Exception error)
            {
                Break(error);
            }
        }

        /// <summary>Only this one is switched off. An error here must never reach the game, or the game stops.</summary>
        internal void Break(Exception error)
        {
            if (Broken) return;
            Broken = true;
            Log.Problem($"the animation {Id} is off until the next load, after an error: {error}");
        }

        protected abstract bool IsReady(KitBeaver beaver);

        protected abstract bool HasFailed(KitBeaver beaver);

        protected abstract void Switch(KitBeaver beaver, bool on);
    }

    /// <summary>An animation that the game's own model has, by the name of its switch.</summary>
    internal sealed class StockMotion : Motion
    {
        private readonly string _switch;

        internal StockMotion(string name, float seconds) => (_switch, Seconds) = (name, seconds);

        internal override string Id => _switch;

        internal override float Seconds { get; }

        internal override bool Repeats => false;

        internal override bool IsFor(bool kit, bool bot) => true;

        protected override bool IsReady(KitBeaver beaver) => !HasFailed(beaver);

        protected override bool HasFailed(KitBeaver beaver) => !Moves.Has(beaver, _switch);

        protected override void Switch(KitBeaver beaver, bool on) => beaver.GetComponent<CharacterAnimator>().SetBool(_switch, on);
    }

    /// <summary>A pose of ours or from a file, with its clips for each kind of body.</summary>
    internal sealed class PoseMotion : Motion, IDisposable
    {
        private readonly ActionPose _pose;
        private readonly FilePose _file;
        private readonly Dictionary<string, ActionClip[]> _clips = new Dictionary<string, ActionClip[]>();

        internal PoseMotion(ActionPose pose) => _pose = pose;

        internal PoseMotion(FilePose file) : this(file.Pose) => _file = file;

        internal override string Id => _pose.Name;

        internal override float Seconds => _file?.Seconds ?? _pose.Frames / FilePose.FramesPerSecond;

        internal override bool Repeats => _file?.Repeats ?? true;

        internal override bool Walking => _file?.Walking == true;

        internal IReadOnlyList<HandThing> Things => _file?.Things ?? Array.Empty<HandThing>();

        internal override bool IsFor(bool kit, bool bot) => _file?.IsFor(kit, bot) ?? !bot;

        protected override bool IsReady(KitBeaver beaver)
        {
            var ready = false;
            foreach (var clip in ClipsOf(beaver))
            {
                if (clip.GiveTo(beaver)) ready = true;
                else if (!clip.Failed) return false;
            }

            return ready;
        }

        protected override bool HasFailed(KitBeaver beaver) => ClipsOf(beaver).All(clip => clip.Failed);

        protected override void Switch(KitBeaver beaver, bool on)
        {
            var animator = beaver.GetComponent<CharacterAnimator>();
            foreach (var clip in ClipsOf(beaver)) if (!clip.Failed) animator.SetBool(clip.Switch, on);
            Poser.Current?.Hold(beaver, this, on);
        }

        public void Dispose()
        {
            foreach (var clip in _clips.Values.SelectMany(clips => clips)) clip.Dispose();
        }

        internal ActionClip[] ClipsOf(KitBeaver beaver)
        {
            var body = beaver.IsBot ? "Bot" : beaver.IsKit ? "BeaverChild" : "BeaverAdult";
            if (_clips.TryGetValue(body, out var clips)) return clips;
            // Beavers run as long as nothing slows them down, and the game has a clip for each. Ours has to fit whichever plays.
            var stocks = Walking ? new[] { "run", "walk" } : new[] { _pose.Stock };
            return _clips[body] = stocks.Select(stock => new ActionClip(body, stock, _pose, _file)).ToArray();
        }
    }

    /// <summary>A pose on one kind of body, over one clip of the game.</summary>
    internal sealed class ActionClip : MadeClip
    {
        private static readonly string[] OnHead = { "#Head", "#Teeth" }, OnBody = { "#Head", "#Teeth", "#Backpack", "#CarriedInHands" };
        private readonly ActionPose _pose;
        private readonly FilePose _file;
        private readonly bool _bot;
        private ActionPose.Bend[] _bends;
        private float _stockSpeed;

        internal ActionClip(string body, string stock, ActionPose pose, FilePose file) : this(body, stock, pose, file, "BeaverKit" + pose.Name + (file?.Walking == true ? "." + stock : ""))
        {
        }

        private ActionClip(string body, string stock, ActionPose pose, FilePose file, string parameter)
            : base($"{body}_{parameter}", $"{body}_{NameOf(body, stock)}", body == "Bot" ? "Bot_A-Pose" : body + "_A-pose", parameter, (parameter, true))
        {
            _pose = pose;
            _file = file;
            _bot = body == "Bot";
        }

        /// <summary>Where each thing of the pose is, frame after frame. Set when the clip is ready.</summary>
        internal HeldPlaces[] Held { get; private set; } = Array.Empty<HeldPlaces>();

        protected override string WithoutIt => "beavers do the game's own animation";

        protected override bool OnlyWithStock => _file?.Walking == true;

        protected override (float Speed, bool Looped)? Pace(int frames, int stockFrames, float stockSpeed, float length) =>
            _file == null ? ((float, bool)?)null
            : _file.Walking ? (_pose.StepSpeed(stockFrames, stockSpeed), true)
            : (length / _file.Seconds, _file.Repeats);

        protected override (Plain.Vector3[], Plain.Quaternion[]) Make(Plain.Vector3[] rest, Plain.Quaternion[] flat, Plain.Vector3[] moved, Plain.Quaternion[] turned, int[] triangles, float stockSpeed)
        {
            _stockSpeed = stockSpeed;
            // Only a bot is told by how its parts hang together.
            if (_bot) triangles ??= Array.Empty<int>();
            else triangles = null;
            var made = _pose.Make(rest, flat, moved, turned, triangles, stockSpeed);
            _bends = made?.Bends;
            if (made != null && _file != null) Held = _file.Things.Select(thing => thing.Follow(rest, flat, made, triangles)).ToArray();
            return (made?.Moved, made?.Turned);
        }

        protected override (int First, int Second, float Part) Between(int frame, int stockFrames) => _pose.Between(frame, stockFrames, _stockSpeed);

        protected override (Plain.Vector3, Plain.Quaternion) Hang(string part, int frame, Plain.Vector3 place, Plain.Quaternion turn) =>
            _bends[frame].Hung(place, turn, OnHead.Contains(part), OnBody.Contains(part));

        private static string NameOf(string body, string stock) => body == "Bot" && stock == "floating" ? "swim_idle" : stock;
    }

    /// <summary>A thing in a hand or in the mouth while a pose plays. Only numbers, so it can be checked without the game.</summary>
    internal sealed class HandThing
    {
        internal static readonly string[] Ons = { "RightHand", "LeftHand", "Mouth" };

        private readonly string _on;
        private readonly Plain.Vector3 _at;
        private readonly Plain.Quaternion _way;
        private readonly bool _withHand;

        internal HandThing(BeaverPoseThing spec)
        {
            Model = spec.Model;
            Scale = spec.Scale ?? 1f;
            _on = spec.On;
            _at = new Plain.Vector3(spec.X, spec.Y, spec.Z);
            _way = ActionPose.Turn(spec.Nod, spec.Turn, spec.Tilt);
            _withHand = spec.TurnsWithHand;
        }

        internal string Model { get; }

        internal float Scale { get; }

        internal HeldPlaces Follow(Plain.Vector3[] rest, Plain.Quaternion[] flat, ActionPose.Made made, int[] triangles)
        {
            var body = ActionPose.Body.Of(rest, triangles);
            var (count, frames) = (rest.Length, made.Bends.Length);
            var found = new HeldPlaces(new Vector3[frames], new Quaternion[frames], Scale * body.Scale);
            var (places, turns) = (new Plain.Vector3[count], new Plain.Quaternion[count]);
            var hand = _on == "LeftHand" ? body.LeftHand : body.RightHand;
            var fingers = _on == "LeftHand" ? new Plain.Vector3(-body.Fingers.X, body.Fingers.Y, body.Fingers.Z) : body.Fingers;
            for (var frame = 0; frame < frames; frame++)
            {
                for (var k = 0; k < count; k++) places[k] = rest[k] + made.Moved[frame * count + k];
                Array.Copy(made.Turned, frame * count, turns, 0, count);
                var (at, turn) = Point();
                at += Plain.Vector3.Transform(_at * body.Scale, turn);
                turn = Plain.Quaternion.Normalize(turn * _way);
                found.Places[frame] = new Vector3(at.X, at.Y, at.Z);
                found.Turns[frame] = new Quaternion(turn.X, turn.Y, turn.Z, turn.W);
            }

            return found;

            (Plain.Vector3, Plain.Quaternion) Point()
            {
                if (_on == "Mouth")
                {
                    var skull = body.Skull.In(rest, flat, places, turns);
                    return (skull.Place(body.Mouth), skull.Turn);
                }

                var held = hand.In(rest, flat, places, turns);
                // A cup stays upright while the arm turns, so a thing goes by the chest unless it is meant to swing with the hand.
                return (held.Place(fingers), _withHand ? held.Turn : body.Torso.In(rest, flat, places, turns).Turn);
            }
        }
    }

    internal sealed class HeldPlaces
    {
        internal readonly Vector3[] Places;
        internal readonly Quaternion[] Turns;
        internal readonly float Scale;

        internal HeldPlaces(Vector3[] places, Quaternion[] turns, float scale) => (Places, Turns, Scale) = (places, turns, scale);
    }
}
