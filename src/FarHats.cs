using System;
using System.Collections.Generic;
using System.Linq;
using Timberborn.CameraSystem;
using Timberborn.SingletonSystem;
using UnityEngine;
using UnityEngine.Rendering;

namespace BeaverKit
{
    /// <summary>
    /// Hats that are too far away to be seen aren't drawn, and from half that distance on they throw no shadow. It looks at an eighth of the hats in each
    /// frame, and touches a hat only when it crosses a line. Only hats that Package Beaver put on; the game's own job hats stay as they are.
    /// </summary>
    public sealed class FarHats : ILateUpdatableSingleton, IUnloadableSingleton
    {
        internal const int Near = 0, NoShadow = 1, Gone = 2;
        private const int Turns = 8;
        // A hat on the line would go on and off with each step of its beaver.
        private const float Slack = 1.05f;

        private readonly CameraService _camera;
        private readonly List<Worn> _worn = new List<Worn>();
        private int _turn;

        public FarHats(CameraService camera) => _camera = camera;

        internal string Report => $"{_worn.Count} hats worn, {_worn.Count(hat => hat.State == Gone)} too far to be drawn, {_worn.Count(hat => hat.State == NoShadow)} without a shadow";

        internal Worn PutOn(Transform thing)
        {
            var hat = new Worn(thing);
            _worn.Add(hat);
            Look(hat, _camera.Transform.position);
            return hat;
        }

        internal void TakeOff(Worn hat)
        {
            _worn.Remove(hat);
            hat.Set(Near);
        }

        public void LateUpdateSingleton()
        {
            if (_worn.Count == 0) return;
            var since = Costs.Begin();
            _turn = (_turn + 1) % Turns;
            var eye = _camera.Transform.position;
            for (var i = _worn.Count - 1 - _turn; i >= 0; i -= Turns)
            {
                try
                {
                    if (_worn[i].Thing) Look(_worn[i], eye);
                }
                catch (Exception error)
                {
                    // It is drawn as it is now, and not looked at any more.
                    _worn.RemoveAt(i);
                    Log.Once("a hat is drawn from any distance, after an error: " + error);
                }
            }

            Costs.End(Costs.Hats, since);
        }

        public void Unload() => _worn.Clear();

        private static void Look(Worn hat, Vector3 eye) =>
            hat.Set(Next(hat.State, (hat.Thing.position - eye).sqrMagnitude, KitSettings.SkipFarHats ? KitSettings.HatDistance : 0));

        /// <summary>What a hat does at this distance, squared. `limit` 0 draws all of them.</summary>
        internal static int Next(int state, float squared, float limit)
        {
            if (limit <= 0f) return Near;
            if (Beyond(limit, state >= Gone)) return Gone;
            return Beyond(limit / 2f, state >= NoShadow) ? NoShadow : Near;

            bool Beyond(float line, bool already)
            {
                if (!already) line *= Slack;
                return squared > line * line;
            }
        }

        internal sealed class Worn
        {
            internal readonly Transform Thing;
            private readonly Renderer[] _parts;
            private readonly ShadowCastingMode[] _shadows;

            internal Worn(Transform thing)
            {
                Thing = thing;
                _parts = thing.GetComponentsInChildren<Renderer>(true);
                _shadows = _parts.Select(part => part.shadowCastingMode).ToArray();
            }

            internal int State { get; private set; }

            internal void Set(int state)
            {
                if (state == State) return;
                State = state;
                for (var i = 0; i < _parts.Length; i++)
                {
                    if (!_parts[i]) continue;
                    _parts[i].forceRenderingOff = state == Gone;
                    _parts[i].shadowCastingMode = state == Near ? _shadows[i] : ShadowCastingMode.Off;
                }
            }
        }
    }
}
