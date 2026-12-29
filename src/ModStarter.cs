using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using Bindito.Core;
using Timberborn.Beavers;
using Timberborn.Bots;
using Timberborn.Debugging;
using Timberborn.EntityPanelSystem;
using Timberborn.ModManagerScene;
using Timberborn.Reproduction;
using Timberborn.SlotSystem;
using Timberborn.TemplateInstantiation;

[assembly: InternalsVisibleTo("BeaverKit.ModSettings")]
[assembly: InternalsVisibleTo("Tests")]
[assembly: InternalsVisibleTo("BeaverKitAutoTest")]

namespace BeaverKit
{
    public sealed class ModStarter : IModStarter
    {
        internal const string Id = "LocalAI.BeaverKit";

        internal static string Folder { get; private set; }

        public void StartMod(IModEnvironment modEnvironment) => Folder = modEnvironment.ModPath;
    }

    [Context("Game")]
    public sealed class KitConfigurator : Configurator
    {
        protected override void Configure()
        {
            Bind<FamilyBook>().AsSingleton();
            Bind<BotKinds>().AsSingleton();
            Bind<Town>().AsSingleton();
            Bind<LookBook>().AsSingleton();
            Bind<LookPainter>().AsSingleton();
            Bind<Portraits>().AsSingleton();
            Bind<GlbBodies>().AsSingleton();
            Bind<BodyShop>().AsSingleton();
            Bind<FarHats>().AsSingleton();
            Bind<Pulling>().AsSingleton();
            Bind<Poser>().AsSingleton();
            Bind<Moments>().AsSingleton();
            Bind<Workshop>().AsSingleton();
            Bind<WorkshopWindow>().AsSingleton();
            Bind<Actions>().AsSingleton();
            Bind<ActionSpots>().AsTransient();
            Bind<BeaverLooks>().AsTransient();
            Bind<KitBeaver>().AsTransient();
            Bind<PodFeeders>().AsTransient();
            Bind<BeaverKitBeforeWork>().AsTransient();
            Bind<BeaverKitAfterWork>().AsTransient();
            Bind<BeaverKitFreeTime>().AsTransient();
            Bind<FamilyFragment>().AsSingleton();
            Bind<NeedFolds>().AsSingleton();
            Bind<Photos>().AsSingleton();
            MultiBind<EntityPanelModule>().ToProvider<PanelModule>().AsSingleton();
            MultiBind<TemplateModule>().ToProvider(Templates).AsSingleton();
            MultiBind<IDevModule>().To<KitDevModule>().AsSingleton();
            OptionalModSettings.Install(Install);
        }

        private static TemplateModule Templates()
        {
            var builder = new TemplateModule.Builder();
            // The looks first: they hold the number of a beaver that has grown up.
            builder.AddDecorator<BeaverSpec, BeaverLooks>();
            builder.AddDecorator<BeaverSpec, KitBeaver>();
            builder.AddDecorator<BotSpec, BeaverLooks>();
            builder.AddDecorator<BotSpec, KitBeaver>();
            builder.AddDecorator<KitBeaver, BeaverKitBeforeWork>();
            builder.AddDecorator<KitBeaver, BeaverKitAfterWork>();
            builder.AddDecorator<KitBeaver, BeaverKitFreeTime>();
            builder.AddDecorator<BreedingPod, PodFeeders>();
            builder.AddDecorator<SlotManager, ActionSpots>();
            return builder.Build();
        }
    }

    internal sealed class PanelModule : IProvider<EntityPanelModule>
    {
        private readonly FamilyFragment _family;

        public PanelModule(FamilyFragment family) => _family = family;

        public EntityPanelModule Get()
        {
            var builder = new EntityPanelModule.Builder();
            builder.AddBottomFragment(_family);
            return builder.Build();
        }
    }

    [Context("MainMenu")]
    public sealed class KitMainMenuConfigurator : Configurator
    {
        protected override void Configure() => OptionalModSettings.Install(Install);
    }

    /// <summary>
    /// The settings page needs Mod Settings, which not everyone has. It is a file of its own with the ending .bin, because the game reads
    /// every .dll of a mod and stops at one with something missing.
    /// </summary>
    internal static class OptionalModSettings
    {
        private static bool _tried;
        private static Type _page;

        internal static void Install(Action<IConfigurator> install)
        {
            try
            {
                if (!_tried) _page = Load();
                if (_page != null) install((IConfigurator)Activator.CreateInstance(_page));
            }
            catch (Exception error)
            {
                Log.Problem("no settings page, everything stays on: " + error);
            }
        }

        private static Type Load()
        {
            _tried = true;
            if (Loaded("ModSettings.Core") == null) return null;
            AppDomain.CurrentDomain.AssemblyResolve += (_, wanted) => Loaded(new AssemblyName(wanted.Name).Name);
            return Assembly.Load(File.ReadAllBytes(Path.Combine(ModStarter.Folder, "BeaverKit.ModSettings.bin"))).GetType("BeaverKit.Settings.SettingsConfigurator", true);
        }

        private static Assembly Loaded(string name) => AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(assembly => assembly.GetName().Name == name);
    }
}
