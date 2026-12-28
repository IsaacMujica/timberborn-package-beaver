using System;
using System.Collections.Generic;
using BeaverKit;
using Bindito.Core;
using Timberborn.Beavers;
using Timberborn.BaseComponentSystem;
using Timberborn.BehaviorSystem;
using Timberborn.Characters;
using Timberborn.Debugging;
using Timberborn.GameFactionSystem;
using Timberborn.Localization;
using Timberborn.SingletonSystem;
using Timberborn.TimeSystem;
using UnityEngine;

namespace BeaverKitSampleCode
{
    [Context("Game")]
    public sealed class ExampleConfigurator : Configurator
    {
        protected override void Configure()
        {
            Bind<MorningPaint>().AsSingleton();
            Bind<LookingAround>().AsSingleton();
            Bind<Sleds>().AsSingleton();
            MultiBind<IDevModule>().To<SelfCheck>().AsSingleton();
        }
    }

    /// <summary>Every morning one beaver in ten gets painted stripes. They last half a day, and a new colour replaces the old one.</summary>
    public sealed class MorningPaint : ILoadableSingleton, IUnloadableSingleton
    {
        private const string Group = "BeaverKitSampleCode.Paint";

        private readonly CharacterPopulation _population;
        private readonly FactionService _factionService;
        private readonly EventBus _eventBus;
        private readonly List<Texture2D> _pictures = new List<Texture2D>();
        private readonly List<string> _paints = new List<string>();

        public MorningPaint(CharacterPopulation population, FactionService factionService, EventBus eventBus)
        {
            _population = population;
            _factionService = factionService;
            _eventBus = eventBus;
        }

        public void Load()
        {
            if (_factionService.Current.Id == "IronTeeth")
            {
                AddPaint("Orange", new Color32(226, 120, 30, 210));
                AddPaint("Teal", new Color32(20, 150, 140, 210));
            }
            else
            {
                AddPaint("Blue", new Color32(50, 120, 220, 210));
                AddPaint("Berry", new Color32(190, 40, 100, 210));
            }

            _eventBus.Register(this);
        }

        [OnEvent]
        public void OnMorning(DaytimeStartEvent morning)
        {
            foreach (var character in _population.Characters)
            {
                if (UnityEngine.Random.value > .1f || !character.GetComponent<Beaver>()) continue;
                Looks.Give(character, _paints[UnityEngine.Random.Range(0, _paints.Count)], days: .5f);
            }
        }

        public void Unload()
        {
            // The pictures are ours, so we clear them away.
            foreach (var picture in _pictures) UnityEngine.Object.Destroy(picture);
        }

        private void AddPaint(string name, Color32 color)
        {
            var id = "BeaverKitSampleCode." + name;
            // Package Beaver asks for the picture only when a beaver first wears it.
            Looks.AddMark(id, _ => Stripes(color), Group, order: 100);
            _paints.Add(id);
        }

        private Texture2D Stripes(Color32 color)
        {
            const int size = 128;
            var pixels = new Color32[size * size];
            for (var i = 0; i < pixels.Length; i++)
            {
                // Outside a stripe the colour stays and only the alpha is 0, so that no dark rim shows.
                var inside = i / size % 32 < 10;
                pixels[i] = new Color32(color.r, color.g, color.b, inside ? color.a : (byte)0);
            }

            var picture = new Texture2D(size, size, TextureFormat.RGBA32, true) { name = "Stripes" };
            picture.SetPixels32(pixels);
            picture.Apply(true, true);
            _pictures.Add(picture);
            return picture;
        }
    }

    /// <summary>A habit, with a memory for each beaver and a line in its panel. A kit takes the memory with it when it grows up.</summary>
    public sealed class LookingAround : ILoadableSingleton
    {
        internal const string Id = "BeaverKitSampleCode.LookAround";
        internal static bool BreakNext;

        private readonly ILoc _loc;
        private string _title;

        public LookingAround(ILoc loc) => _loc = loc;

        public void Load()
        {
            BreakNext = false;
            Life.AddAwayOwner("BeaverKitSampleCode.Check");
            Habits.Add(Id, Habits.AfterWork, beaver => !Life.IsBot(beaver), LookAround, everyHours: 6f);
            Panel.Add(Id, beaver => Times(beaver) > 0 ? _loc.T("BeaverKitSampleCode.LookedAround", Times(beaver).ToString()) : null);
            Panel.AddTitle(Id, beaver => Times(beaver) > 2 ? _title : null);
            _title = _loc.T("BeaverKitSampleCode.Lookout");
        }

        private static Decision LookAround(BehaviorAgent beaver)
        {
            if (BreakNext) throw new InvalidOperationException("broken on purpose, to see that only this habit goes off");
            Memory.Set(beaver, Id, (Times(beaver) + 1).ToString());
            return Habits.Play(beaver, Life.IsKit(beaver) ? "BeaverChild_idle_watching" : "BeaverAdult_idle_watching", .3f);
        }

        private static int Times(BaseComponent beaver) => int.TryParse(Memory.Get(beaver, Id), out var times) ? times : 0;
    }
}
