using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Timberborn.NeedSpecs;
using Timberborn.NeedSystem;
using Timberborn.SingletonSystem;
using UnityEngine;
using UnityEngine.UIElements;

namespace BeaverKit
{
    /// <summary>
    /// The groups of needs in a beaver's panel fold at a click on their title, and all together at a click on the well-being above them. A folded group
    /// still tells its sum, and has a red dot when something in it is critical. What is folded stays so for the next beaver and the next game.
    /// </summary>
    public sealed class NeedFolds : ILoadableSingleton, IUnloadableSingleton
    {
        /// <summary>The well-being row, which folds all groups. No group of the game or a mod has this name.</summary>
        internal const string All = "*";
        private const string Saved = "BeaverKit.FoldedNeeds";
        private const float Seconds = .5f;

        private static readonly ConditionalWeakTable<object, Fold> Folds = new ConditionalWeakTable<object, Fold>();
        private static HashSet<string> _folded;

        // Before any Load, because the game makes its panel in one.
        public NeedFolds() => Patches.Use(typeof(Views));

        internal static HashSet<string> Folded => _folded ??= Read(PlayerPrefs.GetString(Saved, ""));

        /// <summary>Everything that the open panel shows of it.</summary>
        private static event Action Changed;

        public void Load() => KitSettings.Changed += Tell;

        public void Unload()
        {
            KitSettings.Changed -= Tell;
            Changed = null;
        }

        internal static HashSet<string> Read(string saved) => new HashSet<string>(saved.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries));

        internal static string Write(IEnumerable<string> folded) => string.Join("|", folded.OrderBy(one => one, StringComparer.Ordinal));

        internal static void Turn(string group)
        {
            if (!Folded.Remove(group)) Folded.Add(group);
            PlayerPrefs.SetString(Saved, Write(Folded));
            Tell();
        }

        internal static bool IsFolded(string group) => KitSettings.FoldNeeds && Folded.Contains(group);

        /// <summary>The sum of a group, counted as the game does for each line, and whether one of its needs is critical.</summary>
        internal static (int Sum, bool Critical) Of(NeedManager needs, string group)
        {
            var (sum, critical) = (0, false);
            foreach (var need in needs.NeedSpecs)
            {
                if (need.NeedGroupId != group) continue;
                if (needs.NeedIsActive(need.Id) || needs.NeedIsCritical(need.Id)) sum += needs.GetNeedWellbeing(need.Id);
                critical |= needs.NeedIsInCriticalState(need.Id);
            }

            return (sum, critical);
        }

        private static void Tell() => Changed?.Invoke();

        /// <summary>A title that can be clicked, with an arrow at its right end.</summary>
        private static Arrow Clickable(VisualElement title, string group)
        {
            title.pickingMode = PickingMode.Position;
            title.RegisterCallback<ClickEvent>(_ =>
            {
                if (KitSettings.FoldNeeds) Turn(group);
            });
            var arrow = new Arrow();
            title.Add(arrow);
            return arrow;
        }

        /// <summary>One group in the open panel.</summary>
        private sealed class Fold
        {
            private readonly string _group;
            private readonly VisualElement _place, _dot;
            private readonly Arrow _arrow;
            private readonly Label _sum;
            private float _next;

            internal Fold(string group, VisualElement title, VisualElement items)
            {
                // The game hides a group in which nothing is to be seen, and asks the items themselves for that. So they stay as they are, in a place of ours
                // that isn't drawn. Without any height they were drawn all the same, as a white line across the list.
                (_group, _place) = (group, new VisualElement { name = "BeaverKitItems" });
                items.parent.Insert(items.parent.IndexOf(items), _place);
                _place.Add(items);
                _arrow = Clickable(title, group);
                _sum = new Label { name = "BeaverKitSum", pickingMode = PickingMode.Ignore, style = { position = Position.Absolute, right = 26, top = 0, bottom = 0, unityTextAlign = TextAnchor.MiddleRight } };
                _dot = new VisualElement { name = "BeaverKitDot", pickingMode = PickingMode.Ignore, style = { position = Position.Absolute, right = 58, top = Length.Percent(50), marginTop = -4, width = 8, height = 8, backgroundColor = new Color(.85f, .2f, .15f) } };
                _dot.style.borderTopLeftRadius = _dot.style.borderTopRightRadius = _dot.style.borderBottomLeftRadius = _dot.style.borderBottomRightRadius = 4;
                title.Add(_sum);
                title.Add(_dot);
                title.RegisterCallback<AttachToPanelEvent>(_ =>
                {
                    Changed += Show;
                    Show();
                });
                title.RegisterCallback<DetachFromPanelEvent>(_ => Changed -= Show);
                Show();
            }

            private void Show()
            {
                var folded = IsFolded(_group);
                _place.style.display = folded ? DisplayStyle.None : DisplayStyle.Flex;
                _arrow.Turn(KitSettings.FoldNeeds, folded);
                _sum.style.display = folded ? DisplayStyle.Flex : DisplayStyle.None;
                _dot.style.display = DisplayStyle.None;
                _next = 0f;
            }

            internal void Update(NeedManager needs)
            {
                if (!IsFolded(_group) || Time.unscaledTime < _next) return;
                _next = Time.unscaledTime + Seconds;
                var (sum, critical) = Of(needs, _group);
                _sum.text = sum.ToString("+#;-#;0");
                _sum.style.color = sum > 0 ? new Color(.55f, .9f, .35f) : sum < 0 ? new Color(1f, .45f, .4f) : new Color(.75f, .75f, .7f);
                _dot.style.display = critical ? DisplayStyle.Flex : DisplayStyle.None;
            }
        }

        /// <summary>A small triangle: down when open, to the right when folded. The font of the game may not have one.</summary>
        internal sealed class Arrow : VisualElement
        {
            private const int Side = 24;
            private static Texture2D _picture;

            internal Arrow()
            {
                name = "BeaverKitArrow";
                pickingMode = PickingMode.Ignore;
                style.position = Position.Absolute;
                style.right = 8;
                style.top = Length.Percent(50);
                style.marginTop = -6;
                style.width = style.height = 12;
                style.backgroundImage = Background.FromTexture2D(Picture());
            }

            internal void Turn(bool seen, bool folded)
            {
                style.display = seen ? DisplayStyle.Flex : DisplayStyle.None;
                style.rotate = new Rotate(folded ? -90f : 0f);
            }

            private static Texture2D Picture()
            {
                if (_picture) return _picture;
                _picture = new Texture2D(Side, Side, TextureFormat.RGBA32, false) { name = "BeaverKit.Arrow", wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
                var dots = new Color32[Side * Side];
                for (var i = 0; i < dots.Length; i++) dots[i] = new Color(.93f, .85f, .63f, Cover(i % Side, i / Side));
                _picture.SetPixels32(dots);
                _picture.Apply(false, true);
                return _picture;
            }

            /// <summary>How much of a dot the triangle covers. Its tip is at the bottom, where a texture begins.</summary>
            internal static float Cover(int x, int y)
            {
                const int parts = 4;
                var inside = 0;
                for (var i = 0; i < parts * parts; i++)
                {
                    var (at, up) = (x + (i % parts + .5f) / parts, y + (i / parts + .5f) / parts);
                    if (up > 4f && up < 18f && Math.Abs(at - Side / 2f) < (up - 4f) * 10f / 14f) inside++;
                }

                return inside / (float)(parts * parts);
            }
        }

        internal static class Views
        {
            // All these classes are internal, so they are looked up by name.
            private static Type Of(string name) => Type.GetType($"Timberborn.WellbeingUI.{name}, Timberborn.WellbeingUI", true);

            [HarmonyPatch]
            private static class Create
            {
                private static MethodBase TargetMethod() => AccessTools.DeclaredMethod(Of("NeedGroupViewFactory"), "Create", new[] { typeof(NeedGroupSpec) });

                private static void Postfix(NeedGroupSpec __0, object __result)
                {
                    var root = (VisualElement)AccessTools.Property(__result.GetType(), "Root").GetValue(__result);
                    if (root.Q<Label>("Label") is { } title && root.Q<VisualElement>("Items") is { } items) Folds.Add(__result, new Fold(__0.Id, title, items));
                }
            }

            [HarmonyPatch]
            private static class Update
            {
                private static MethodBase TargetMethod() => AccessTools.DeclaredMethod(Of("NeedGroupView"), "Update");

                private static void Postfix(object __instance, NeedManager __0)
                {
                    if (Folds.TryGetValue(__instance, out var fold)) fold.Update(__0);
                }
            }

            [HarmonyPatch]
            private static class Whole
            {
                private static MethodBase TargetMethod() => AccessTools.DeclaredMethod(Of("WellbeingFragment"), "InitializeFragment");

                private static void Postfix(VisualElement __result)
                {
                    if (!(__result?.Q<VisualElement>("Summary") is { } summary) || !(__result.Q<VisualElement>("NeedViews") is { } list)) return;
                    // The game empties the row for each beaver, so the arrow lies beside its content.
                    var place = new VisualElement { name = "BeaverKitWellbeing" };
                    summary.parent.Insert(summary.parent.IndexOf(summary), place);
                    place.Add(summary);
                    var arrow = Clickable(place, All);
                    void Show()
                    {
                        list.style.display = IsFolded(All) ? DisplayStyle.None : (StyleEnum<DisplayStyle>)StyleKeyword.Null;
                        arrow.Turn(KitSettings.FoldNeeds, IsFolded(All));
                    }

                    Changed += Show;
                    Show();
                }
            }
        }
    }
}
