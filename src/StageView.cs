using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using Plain = System.Numerics;

namespace BeaverKit
{
    /// <summary>A point on the stage that can be dragged.</summary>
    internal readonly struct StageDot
    {
        internal readonly object What;
        internal readonly Plain.Vector3 At;
        internal readonly Color Color;
        internal readonly float Wide;

        internal StageDot(object what, Plain.Vector3 at, Color color, float wide = 6f) => (What, At, Color, Wide) = (what, at, color, wide);
    }

    /// <summary>
    /// Draws bodies into the window itself, as flat triangles. So it needs no camera, no light and no place in the town, and nothing of it can be seen or saved there.
    /// Dragging beside a point turns the stage, the wheel makes it larger.
    /// </summary>
    internal sealed class StageView : VisualElement
    {
        private const float Reach = 14f;
        private static readonly Color Ground = new Color(1f, 1f, 1f, .13f);

        internal readonly StageCamera Camera = new StageCamera();
        private readonly List<(Plain.Vector3[] Places, IReadOnlyList<int> Triangles, IReadOnlyList<Plain.Vector2> PicturePlaces, Texture Picture, Color Color)> _bodies = new List<(Plain.Vector3[], IReadOnlyList<int>, IReadOnlyList<Plain.Vector2>, Texture, Color)>();
        private readonly List<StageDot> _dots = new List<StageDot>();
        private readonly List<(Plain.Vector3 From, Plain.Vector3 To)> _lines = new List<(Plain.Vector3, Plain.Vector3)>();
        private object _held;
        private bool _turns;
        private Vector2 _last;

        internal StageView(float size)
        {
            style.width = style.height = size;
            style.backgroundColor = new Color(.1f, .15f, .14f);
            style.overflow = Overflow.Hidden;
            Camera.Size = new Plain.Vector2(size, size);
            generateVisualContent += Draw;
            RegisterCallback<PointerDownEvent>(OnDown);
            RegisterCallback<PointerMoveEvent>(OnMove);
            RegisterCallback<PointerUpEvent>(OnUp);
            RegisterCallback<PointerCaptureOutEvent>(_ => LetGo());
            RegisterCallback<WheelEvent>(wheel =>
            {
                Camera.Zoom(wheel.delta.y > 0f ? 1f : -1f);
                wheel.StopPropagation();
                MarkDirtyRepaint();
            });
        }

        /// <summary>Taken hold of, dragged by so many pixels, let go.</summary>
        internal Action<object> Took { get; set; }

        internal Action<object, float, float> Dragged { get; set; }

        internal Action<object> Dropped { get; set; }

        internal object Held => _held;

        internal IReadOnlyList<StageDot> Dots => _dots;

        /// <summary>How many bodies stand on it.</summary>
        internal int Bodies => _bodies.Count;

        internal void Clear3D()
        {
            _bodies.Clear();
            _dots.Clear();
            _lines.Clear();
            MarkDirtyRepaint();
        }

        /// <summary>`picturePlaces` and `picture` may be null; then it has one colour.</summary>
        internal void Add(Plain.Vector3[] places, IReadOnlyList<int> triangles, IReadOnlyList<Plain.Vector2> picturePlaces, Texture picture, Color color) => _bodies.Add((places, triangles, picturePlaces, picture, color));

        internal void Add(StageDot dot) => _dots.Add(dot);

        internal void Line(Plain.Vector3 from, Plain.Vector3 to) => _lines.Add((from, to));

        private void OnDown(PointerDownEvent down)
        {
            if (down.button > 1) return;
            _held = down.button == 0 ? At(down.localPosition) : null;
            _turns = _held == null;
            _last = down.localPosition;
            this.CapturePointer(down.pointerId);
            down.StopPropagation();
            if (_held != null) Took?.Invoke(_held);
        }

        private void OnMove(PointerMoveEvent move)
        {
            if (_held == null && !_turns) return;
            var by = (Vector2)move.localPosition - _last;
            _last = move.localPosition;
            if (_turns) Camera.Turn(by.x, by.y);
            else Dragged?.Invoke(_held, by.x, by.y);
            MarkDirtyRepaint();
        }

        private void OnUp(PointerUpEvent up)
        {
            if (this.HasPointerCapture(up.pointerId)) this.ReleasePointer(up.pointerId);
            LetGo();
        }

        private void LetGo()
        {
            var held = _held;
            _held = null;
            _turns = false;
            if (held != null) Dropped?.Invoke(held);
        }

        /// <summary>The nearest to the eye of the points under the mouse.</summary>
        private object At(Vector2 mouse)
        {
            object found = null;
            var (near, best) = (float.MaxValue, Reach);
            foreach (var dot in _dots)
            {
                if (dot.What == null) continue;
                var at = Camera.Show(dot.At);
                var far = Vector2.Distance(mouse, new Vector2(at.X, at.Y));
                if (far > Reach || far > best + 3f || far > best - 3f && at.Z >= near) continue;
                (found, near, best) = (dot.What, at.Z, far);
            }

            return found;
        }

        private void Draw(MeshGenerationContext context)
        {
            var (positions, colors, indices) = (new List<Vector2>(), new List<Color>(), new List<ushort>());
            for (var i = -4; i <= 4; i++)
            {
                Strip(new Plain.Vector3(i * .2f, 0f, -.8f), new Plain.Vector3(i * .2f, 0f, .8f), 1f, Ground);
                Strip(new Plain.Vector3(-.8f, 0f, i * .2f), new Plain.Vector3(.8f, 0f, i * .2f), 1f, Ground);
            }

            Flush();
            foreach (var body in _bodies) Draw(context, new StageBody(Camera, body.Places, body.Triangles), body.PicturePlaces, body.Picture, body.Color);
            foreach (var (from, to) in _lines) Strip(from, to, 1.5f, new Color(1f, 1f, 1f, .7f));
            foreach (var dot in _dots)
            {
                var at = Camera.Show(dot.At);
                Round(new Vector2(at.X, at.Y), dot.Wide + 1.5f, new Color(0f, 0f, 0f, .7f));
                Round(new Vector2(at.X, at.Y), dot.Wide, ReferenceEquals(dot.What, _held) || dot.What != null && dot.What.Equals(_held) ? Color.white : dot.Color);
            }

            Flush();

            void Strip(Plain.Vector3 from, Plain.Vector3 to, float wide, Color color)
            {
                var (a, b) = (Camera.Show(from), Camera.Show(to));
                var (one, other) = (new Vector2(a.X, a.Y), new Vector2(b.X, b.Y));
                var way = other - one;
                if (way.sqrMagnitude < .01f) return;
                way = way.normalized * wide / 2f;
                var side = new Vector2(way.y, -way.x);
                Fan(color, one + side, other + side, other - side, one - side);
            }

            void Round(Vector2 middle, float wide, Color color)
            {
                var ring = new Vector2[12];
                for (var i = 0; i < ring.Length; i++) ring[i] = middle + wide * new Vector2(Mathf.Cos(i * Mathf.PI / 6f), Mathf.Sin(i * Mathf.PI / 6f));
                Fan(color, ring);
            }

            // Clockwise, with y down.
            void Fan(Color color, params Vector2[] corners)
            {
                var first = positions.Count;
                foreach (var corner in corners)
                {
                    positions.Add(corner);
                    colors.Add(color);
                }

                for (var i = 2; i < corners.Length; i++)
                {
                    indices.Add((ushort)first);
                    indices.Add((ushort)(first + i - 1));
                    indices.Add((ushort)(first + i));
                }
            }

            void Flush()
            {
                if (indices.Count > 0)
                {
                    var data = context.Allocate(positions.Count, indices.Count);
                    for (var i = 0; i < positions.Count; i++) data.SetNextVertex(new Vertex { position = new Vector3(positions[i].x, positions[i].y, Vertex.nearZ), tint = colors[i] });
                    data.SetAllIndices(indices.ToArray());
                }

                positions.Clear();
                colors.Clear();
                indices.Clear();
            }
        }

        private static void Draw(MeshGenerationContext context, StageBody body, IReadOnlyList<Plain.Vector2> picturePlaces, Texture picture, Color color)
        {
            if (body.Triangles.Count == 0 || body.Corners.Length > ushort.MaxValue) return;
            var painted = picture && picturePlaces != null;
            var data = context.Allocate(body.Corners.Length, body.Triangles.Count, painted ? picture : null);
            var region = data.uvRegion;
            for (var v = 0; v < body.Corners.Length; v++)
            {
                var light = body.Light[v];
                var vertex = new Vertex { position = new Vector3(body.Corners[v].X, body.Corners[v].Y, Vertex.nearZ), tint = new Color(color.r * light, color.g * light, color.b * light, color.a) };
                if (painted)
                {
                    // Interface pictures don't repeat, but the picture places of a model may go on outside of 0 to 1.
                    var (u, w) = (picturePlaces[v].X, picturePlaces[v].Y);
                    if (u < 0f || u > 1f) u -= Mathf.Floor(u);
                    if (w < 0f || w > 1f) w -= Mathf.Floor(w);
                    vertex.uv = new Vector2(region.x + u * region.width, region.y + w * region.height);
                }

                data.SetNextVertex(vertex);
            }

            var indices = new ushort[body.Triangles.Count];
            for (var i = 0; i < indices.Length; i++) indices[i] = (ushort)body.Triangles[i];
            data.SetAllIndices(indices);
        }
    }
}
