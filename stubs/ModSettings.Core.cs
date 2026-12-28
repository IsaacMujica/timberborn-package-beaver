using System;
using Timberborn.Modding;
using Timberborn.SettingsSystem;

namespace ModSettings.Core
{
    [Flags]
    public enum ModSettingsContext { All = 7 }

    public class ModSettingsOwnerRegistry { }

    public class ModSettingDescriptor
    {
        public static ModSettingDescriptor CreateLocalized(string locKey) => throw new NotSupportedException();
    }

    public abstract class ModSetting
    {
        protected ModSetting(ModSettingDescriptor descriptor) { }
        public abstract void Reset();
    }

    public abstract class NonPersistentSetting : ModSetting
    {
        protected NonPersistentSetting(ModSettingDescriptor descriptor) : base(descriptor) { }
        public override void Reset() { }
    }

    public class ModSetting<T> : ModSetting
    {
        public ModSetting(T defaultValue, ModSettingDescriptor descriptor) : base(descriptor) { }
        public event EventHandler<T> ValueChanged;
        public T Value => throw new NotSupportedException();
        public override void Reset() { }
    }

    public abstract class ModSettingsOwner
    {
        protected ModSettingsOwner(ISettings settings, ModSettingsOwnerRegistry registry, ModRepository repository) { }
        protected abstract string ModId { get; }
        public virtual ModSettingsContext ChangeableOn => ModSettingsContext.All;
        protected virtual void OnAfterLoad() { }
    }
}
