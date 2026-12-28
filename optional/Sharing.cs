using System.Linq;
using ModSettings.Core;
using ModSettings.CoreUI;
using Timberborn.Localization;
using UnityEngine;
using UnityEngine.UIElements;

namespace BeaverKit.Settings
{
    public sealed class SharingSetting : NonPersistentSetting
    {
        public SharingSetting(ModSettingDescriptor descriptor) : base(descriptor)
        {
        }
    }

    /// <summary>The list at the end of the page. Mod Settings makes the page anew each time that it opens, so the list is always of now.</summary>
    public sealed class SharingElementFactory : IModSettingElementFactory
    {
        private readonly ILoc _loc;

        public SharingElementFactory(ILoc loc) => _loc = loc;

        public int Priority => 100;

        public bool TryCreateElement(ModSetting modSetting, out IModSettingElement element)
        {
            element = null;
            if (!(modSetting is SharingSetting)) return false;
            var root = new VisualElement { name = "BeaverKit.Sharing", style = { marginTop = 12, marginBottom = 12, marginLeft = 4, marginRight = 4 } };
            root.Add(Line("Title", new string[0], FontStyle.Bold));
            foreach (var line in Sharing.Lines((key, parts) => Text(key, parts))) root.Add(Label(line, FontStyle.Normal));
            element = new SharingElement(root, modSetting);
            return true;
        }

        private Label Line(string key, string[] parts, FontStyle style) => Label(Text(key, parts), style);

        private string Text(string key, string[] parts)
        {
            // The game's own call fills at most three places.
            var text = _loc.T("BeaverKit.Sharing." + key);
            return parts.Select((part, place) => (part, place)).Aggregate(text, (made, one) => made.Replace("{" + one.place + "}", one.part));
        }

        private static Label Label(string text, FontStyle style)
        {
            var label = new Label(text) { enableRichText = false, style = { whiteSpace = WhiteSpace.Normal, unityFontStyleAndWeight = style, marginBottom = 4 } };
            label.AddToClassList("settings-text");
            return label;
        }

        private sealed class SharingElement : IModSettingElement
        {
            internal SharingElement(VisualElement root, ModSetting modSetting)
            {
                Root = root;
                ModSetting = modSetting;
            }

            public VisualElement Root { get; }

            public bool ShouldBlockInput => false;

            public ModSetting ModSetting { get; }
        }
    }
}
