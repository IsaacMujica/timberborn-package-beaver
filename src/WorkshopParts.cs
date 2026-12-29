using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace BeaverKit
{
    /// <summary>
    /// The buttons and texts of the workshop. They set every colour themselves, because the style sheets of the game's panels aren't loaded for a window of a mod.
    /// </summary>
    internal static class Parts
    {
        internal static readonly Color Plain = new Color(.8f, .8f, .8f), Good = new Color(.45f, .78f, .4f), Look = new Color(.93f, .78f, .35f), Bad = new Color(.9f, .4f, .33f), Quiet = new Color(.55f, .6f, .57f);
        private static readonly Color Fill = new Color(.13f, .21f, .19f), Over = new Color(.2f, .31f, .28f), Edge = new Color(.3f, .4f, .36f), Chosen = new Color(.93f, .78f, .47f);

        internal static VisualElement Window(float width)
        {
            var window = new VisualElement { style = { position = Position.Absolute, left = 60f, top = 90f, width = width, backgroundColor = new Color(.075f, .12f, .11f, .98f), paddingLeft = 10f, paddingRight = 10f, paddingTop = 6f, paddingBottom = 10f } };
            Border(window, Edge, 2f);
            return window;
        }

        internal static Label Text(string text, float size = 13f, Color? color = null)
        {
            var label = new Label(text) { style = { color = color ?? Plain, fontSize = size, whiteSpace = WhiteSpace.Normal, marginTop = 2f, marginBottom = 2f } };
            // Names of files and mods are shown as they are, never as an order to the text.
            label.enableRichText = false;
            return label;
        }

        internal static Label Heading(string text)
        {
            var label = Text(text, 15f, Chosen);
            label.style.marginTop = 8f;
            label.style.unityFontStyleAndWeight = FontStyle.Bold;
            return label;
        }

        internal static VisualElement Row(params VisualElement[] parts)
        {
            var row = new VisualElement { style = { flexDirection = FlexDirection.Row, alignItems = Align.Center, flexWrap = Wrap.Wrap } };
            foreach (var part in parts) row.Add(part);
            return row;
        }

        internal static Label Button(string text, Action click, float? width = null)
        {
            var button = new Label(text) { style = { color = Color.white, fontSize = 13f, backgroundColor = Fill, unityTextAlign = TextAnchor.MiddleCenter, paddingLeft = 8f, paddingRight = 8f, paddingTop = 4f, paddingBottom = 4f, marginRight = 4f, marginTop = 3f, marginBottom = 3f } };
            button.enableRichText = false;
            if (width is { } wide) button.style.width = wide;
            Border(button, Edge, 1f);
            button.RegisterCallback<PointerEnterEvent>(_ => button.style.backgroundColor = Over);
            button.RegisterCallback<PointerLeaveEvent>(_ => button.style.backgroundColor = Fill);
            button.RegisterCallback<ClickEvent>(_ => click());
            return button;
        }

        internal static void Choose(VisualElement button, bool chosen) => Border(button, chosen ? Chosen : Edge, chosen ? 2f : 1f);

        internal static void Border(VisualElement element, Color color, float wide)
        {
            var style = element.style;
            style.borderLeftColor = style.borderRightColor = style.borderTopColor = style.borderBottomColor = color;
            style.borderLeftWidth = style.borderRightWidth = style.borderTopWidth = style.borderBottomWidth = wide;
        }

        internal static TextField Field(string text, float width)
        {
            var field = new TextField { value = text, maxLength = 40, style = { width = width, marginRight = 4f, color = Color.white, fontSize = 13f } };
            var inner = field.Q(TextField.textInputUssName) ?? field;
            inner.style.backgroundColor = new Color(.04f, .07f, .06f);
            inner.style.color = Color.white;
            inner.style.paddingLeft = inner.style.paddingRight = 5f;
            inner.style.paddingTop = inner.style.paddingBottom = 3f;
            Border(inner, Edge, 1f);
            return field;
        }

        internal static void Show(this VisualElement element, bool shown) => element.style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;
    }

    /// <summary>A number that is pulled along a line. The game's own slider needs style sheets that aren't here.</summary>
    internal sealed class Pull : VisualElement
    {
        private const float High = 18f, Knob = 10f;

        private readonly VisualElement _line, _knob;
        private readonly Label _says;
        private readonly float _least, _most;
        private readonly Func<float, string> _write;
        private bool _held;

        /// <summary>`moved` with every step, `done` when the mouse is let go.</summary>
        internal Pull(string name, float least, float most, float value, float width, Func<float, string> write, Action<float> moved, Action<float> done = null)
        {
            (_least, _most, _write) = (least, most, write);
            style.flexDirection = FlexDirection.Row;
            style.alignItems = Align.Center;
            style.marginTop = style.marginBottom = 2f;
            if (name != null)
            {
                var label = Parts.Text(name);
                label.style.width = 92f;
                Add(label);
            }

            _line = new VisualElement { style = { width = width, height = High, backgroundColor = new Color(.04f, .07f, .06f) } };
            _knob = new VisualElement { style = { position = Position.Absolute, top = 1f, width = Knob, height = High - 4f, backgroundColor = Parts.Look }, pickingMode = PickingMode.Ignore };
            Parts.Border(_line, new Color(.3f, .4f, .36f), 1f);
            _line.Add(_knob);
            Add(_line);
            _says = Parts.Text("");
            _says.style.marginLeft = 6f;
            Add(_says);
            Width = width;
            Value = value;
            _line.RegisterCallback<PointerDownEvent>(down =>
            {
                _held = true;
                _line.CapturePointer(down.pointerId);
                down.StopPropagation();
                Take(down.localPosition.x);
            });
            _line.RegisterCallback<PointerMoveEvent>(move =>
            {
                if (_held) Take(move.localPosition.x);
            });
            _line.RegisterCallback<PointerUpEvent>(up =>
            {
                if (!_held) return;
                _line.ReleasePointer(up.pointerId);
            });
            _line.RegisterCallback<PointerCaptureOutEvent>(_ =>
            {
                if (!_held) return;
                _held = false;
                done?.Invoke(Value);
            });

            void Take(float x)
            {
                Value = _least + Mathf.Clamp01((x - Knob / 2f) / (Width - Knob)) * (_most - _least);
                moved?.Invoke(Value);
            }
        }

        private float Width { get; }

        private float _value;

        internal VisualElement Track => _line;

        internal float Value
        {
            get => _value;
            set
            {
                _value = Mathf.Clamp(value, _least, _most);
                _knob.style.left = (_value - _least) / (_most - _least) * (Width - Knob - 2f);
                _says.text = _write?.Invoke(_value) ?? "";
            }
        }
    }

    /// <summary>One of many: a button that shows what is chosen, and a list below it while it is open.</summary>
    internal sealed class Picker : VisualElement
    {
        private readonly Label _button;
        private readonly ScrollView _list;
        private readonly Func<IReadOnlyList<string>> _all;
        private readonly Action<string> _picked;

        internal Picker(float width, Func<IReadOnlyList<string>> all, Action<string> picked)
        {
            (_all, _picked) = (all, picked);
            style.width = width;
            style.marginRight = 6f;
            _button = Parts.Button("", Open);
            _button.style.unityTextAlign = TextAnchor.MiddleLeft;
            _button.style.overflow = Overflow.Hidden;
            _button.style.whiteSpace = WhiteSpace.NoWrap;
            Add(_button);
            _list = new ScrollView { style = { maxHeight = 220f } };
            _list.Show(false);
            Add(_list);
        }

        internal string Text
        {
            get => _button.text;
            set => _button.text = value;
        }

        private void Open()
        {
            var open = _list.childCount == 0;
            _list.Clear();
            _list.Show(open);
            if (!open) return;
            foreach (var one in _all())
            {
                var line = Parts.Button(one, () =>
                {
                    Close();
                    Text = one;
                    _picked(one);
                });
                line.style.marginTop = line.style.marginBottom = 0f;
                line.style.unityTextAlign = TextAnchor.MiddleLeft;
                _list.Add(line);
            }
        }

        internal void Close()
        {
            _list.Clear();
            _list.Show(false);
        }
    }
}
