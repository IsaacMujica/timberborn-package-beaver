using Bindito.Core;
using ModSettings.Core;
using ModSettings.CoreUI;
using Timberborn.Modding;
using Timberborn.SettingsSystem;

namespace BeaverKit.Settings
{
    public sealed class SettingsConfigurator : Configurator
    {
        protected override void Configure()
        {
            Bind<KitModSettings>().AsSingleton();
            MultiBind<IModSettingElementFactory>().To<SharingElementFactory>().AsSingleton();
        }
    }

    public sealed class KitModSettings : ModSettingsOwner
    {
        public KitModSettings(ISettings settings, ModSettingsOwnerRegistry registry, ModRepository repository)
            : base(settings, registry, repository)
        {
        }

        protected override string ModId => "LocalAI.BeaverKit";

        public override ModSettingsContext ChangeableOn => ModSettingsContext.All;

        // The names of these are the saved keys, so they stay.
        public ModSetting<bool> Fur { get; } = Switch(nameof(Fur));

        public ModSetting<bool> Marks { get; } = Switch(nameof(Marks));

        public ModSetting<bool> Dye { get; } = Switch(nameof(Dye));

        public ModSetting<bool> Hats { get; } = Switch(nameof(Hats));

        public ModSetting<bool> Bodies { get; } = Switch(nameof(Bodies));

        public ModSetting<bool> Portraits { get; } = Switch(nameof(Portraits));

        public ModSetting<bool> Photos { get; } = Switch(nameof(Photos));

        public ModSetting<bool> KeepFur { get; } = Switch(nameof(KeepFur));

        public ModSetting<bool> Family { get; } = Switch(nameof(Family));

        public ModSetting<bool> FamilyPanel { get; } = Switch(nameof(FamilyPanel));

        public ModSetting<bool> FoldNeeds { get; } = Switch(nameof(FoldNeeds));

        public ModSetting<bool> Habits { get; } = Switch(nameof(Habits));

        public ModSetting<bool> Bonuses { get; } = Switch(nameof(Bonuses));

        public ModSetting<bool> Moves { get; } = Switch(nameof(Moves));

        public ModSetting<bool> Moments { get; } = Switch(nameof(Moments));

        public ModSetting<bool> CalmWhenFast { get; } = Switch(nameof(CalmWhenFast));

        public ModSetting<bool> SkipFarHats { get; } = Switch(nameof(SkipFarHats));

        public ModSetting<int> HatDistance { get; } = new ModSetting<int>(KitSettings.UsualHatDistance, Text(nameof(HatDistance)));

        public ModSetting<int> MemoryLimit { get; } = new ModSetting<int>(KitSettings.UsualMemoryLimit, Text(nameof(MemoryLimit)));

        /// <summary>Only to read, so nothing of it is saved.</summary>
        public SharingSetting Sharing { get; } = new SharingSetting(Text("Sharing"));

        protected override void OnAfterLoad()
        {
            foreach (var setting in new[] { Fur, Marks, Dye, Hats, Bodies, Portraits, Photos, KeepFur, Family, FamilyPanel, FoldNeeds, Habits, Bonuses, Moves, Moments, CalmWhenFast, SkipFarHats }) setting.ValueChanged += (_, _) => Apply();
            HatDistance.ValueChanged += (_, _) => Apply();
            MemoryLimit.ValueChanged += (_, _) => Apply();
            Apply();
        }

        private static ModSetting<bool> Switch(string key) => new ModSetting<bool>(true, Text(key));

        private static ModSettingDescriptor Text(string key) => ModSettingDescriptor.CreateLocalized("BeaverKit.Setting." + key);

        private void Apply()
        {
            KitSettings.Fur = Fur.Value;
            KitSettings.Marks = Marks.Value;
            KitSettings.Dye = Dye.Value;
            KitSettings.Hats = Hats.Value;
            KitSettings.Bodies = Bodies.Value;
            KitSettings.Portraits = Portraits.Value;
            KitSettings.Photos = Photos.Value;
            KitSettings.KeepFur = KeepFur.Value;
            KitSettings.Family = Family.Value;
            KitSettings.FamilyPanel = FamilyPanel.Value;
            KitSettings.FoldNeeds = FoldNeeds.Value;
            KitSettings.Habits = Habits.Value;
            KitSettings.Bonuses = Bonuses.Value;
            KitSettings.Moves = Moves.Value;
            KitSettings.Moments = Moments.Value;
            KitSettings.CalmWhenFast = CalmWhenFast.Value;
            KitSettings.SkipFarHats = SkipFarHats.Value;
            KitSettings.HatDistance = System.Math.Clamp(HatDistance.Value, 20, 1000);
            KitSettings.MemoryLimit = System.Math.Clamp(MemoryLimit.Value, 32, 4096);
            KitSettings.Tell();
        }
    }
}
