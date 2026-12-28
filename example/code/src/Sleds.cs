using System.Collections.Generic;
using BeaverKit;
using Timberborn.BlueprintSystem;
using Timberborn.Characters;
using Timberborn.GameFactionSystem;
using Timberborn.PrefabOptimization;
using Timberborn.SingletonSystem;
using UnityEngine;

namespace BeaverKitSampleCode
{
    /// <summary>A sled of our own behind a beaver. The beaver goes on with its day; Package Beaver moves the sled and bends the beaver.</summary>
    public sealed class Sleds : ILoadableSingleton
    {
        private const string Owner = "BeaverKitSampleCode.Sled";
        // From the beaver to the middle of the sled. The shafts of the model are made for this length.
        private const float RopeLength = 1.1f;

        private readonly ISpecService _specs;
        private readonly OptimizedPrefabInstantiator _maker;
        private readonly FactionService _factionService;
        private readonly Dictionary<string, GameObject> _sleds = new Dictionary<string, GameObject>();

        public Sleds(ISpecService specs, OptimizedPrefabInstantiator maker, FactionService factionService)
        {
            _specs = specs;
            _maker = maker;
            _factionService = factionService;
        }

        // Pulling ends by itself when the beaver dies, but the sled is ours to clear away.
        public void Load() => Life.Died += death => Remove(Life.IdOf(death.Beaver));

        /// <summary>False when nobody can pull here.</summary>
        internal bool Toggle(Character beaver)
        {
            var id = Life.IdOf(beaver);
            if (Moves.StopPulling(beaver, Owner))
            {
                Remove(id);
                return true;
            }

            Remove(id);
            // Each faction has its own names for wood, so there is one model for each.
            var faction = _factionService.Current.Id == "IronTeeth" ? "IronTeeth" : "Folktails";
            var sled = _maker.InstantiateInactive(_specs.GetBlueprint($"BeaverKitSampleCode/BeaverKitSampleCode.Sled{faction}.blueprint"), null);
            if (!Moves.Pull(beaver, Owner, sled.transform, RopeLength))
            {
                Object.Destroy(sled);
                return false;
            }

            sled.SetActive(true);
            _sleds[id] = sled;
            return true;
        }

        private void Remove(string id)
        {
            if (!_sleds.TryGetValue(id, out var sled)) return;
            _sleds.Remove(id);
            Object.Destroy(sled);
        }
    }
}
