using System;
using System.Collections.Generic;
using System.Numerics;

namespace BeaverKit
{
    /// <summary>
    /// The camera of the workshop's small stage. It looks at the body from any side and tells where each point is in the picture, and back again when a point is
    /// dragged. The body looks to +z, +y is up; in the picture y goes down. All plain numbers.
    /// </summary>
    internal sealed class StageCamera
    {
        internal const float Nearest = .2f, Farthest = 4f;

        /// <summary>In degrees. 0 looks into the face, 90 from the beaver's +x side.</summary>
        internal float Around = 35f, Above = 12f;

        /// <summary>How many tiles of the world are as high as the picture.</summary>
        internal float High = .85f;

        internal Vector3 Middle = new Vector3(0f, .27f, 0f);
        internal Vector2 Size = new Vector2(400f, 400f);

        private (Vector3 Right, Vector3 Up, Vector3 Ahead) Axes
        {
            get
            {
                var (around, above) = (Around * MathF.PI / 180f, Above * MathF.PI / 180f);
                // From the beaver to the eye.
                var eye = new Vector3(MathF.Sin(around) * MathF.Cos(above), MathF.Sin(above), MathF.Cos(around) * MathF.Cos(above));
                var right = new Vector3(-MathF.Cos(around), 0f, MathF.Sin(around));
                // The game's space has its hands the other way round than the usual one, so this product points up.
                return (right, Vector3.Cross(eye * -1f, right), eye * -1f);
            }
        }

        /// <summary>x and y in the picture, z how far away it is. Without a vanishing point, so that a dragged point stays under the mouse.</summary>
        internal Vector3 Show(Vector3 place)
        {
            var (right, up, ahead) = Axes;
            var from = place - Middle;
            var size = Size.Y / High;
            return new Vector3(Size.X / 2f + Vector3.Dot(from, right) * size, Size.Y / 2f - Vector3.Dot(from, up) * size, Vector3.Dot(from, ahead));
        }

        /// <summary>How far a point goes in the world, in the plane of the picture, when it goes so far in the picture.</summary>
        internal Vector3 Way(float x, float y)
        {
            var (right, up, _) = Axes;
            return (right * x - up * y) * (High / Size.Y);
        }

        internal void Turn(float x, float y)
        {
            Around = (Around + x * .5f) % 360f;
            Above = Math.Clamp(Above + y * .5f, -20f, 89f);
        }

        internal void Zoom(float steps) => High = Math.Clamp(High * MathF.Pow(1.12f, steps), Nearest, Farthest);
    }

    /// <summary>One body on the stage, ready to be drawn: its corners in the picture, how light each one is, and its triangles from the farthest to the nearest.</summary>
    internal sealed class StageBody
    {
        internal readonly Vector3[] Corners;
        internal readonly float[] Light;
        /// <summary>Only those that show their front.</summary>
        internal readonly List<int> Triangles = new List<int>();

        private static readonly Vector3 Lamp = Vector3.Normalize(new Vector3(-.4f, -.8f, -.6f));

        internal StageBody(StageCamera camera, Vector3[] places, IReadOnlyList<int> triangles)
        {
            Corners = new Vector3[places.Length];
            for (var v = 0; v < places.Length; v++) Corners[v] = camera.Show(places[v]);
            var ways = new Vector3[places.Length];
            var seen = new List<(float Far, int First)>();
            for (var t = 0; t + 2 < triangles.Count; t += 3)
            {
                var (a, b, c) = (Corners[triangles[t]], Corners[triangles[t + 1]], Corners[triangles[t + 2]]);
                var way = Vector3.Cross(b - a, c - a);
                for (var k = 0; k < 3; k++) ways[triangles[t + k]] += way;
                // Clockwise is the front, as in the game.
                if (way.Z > 0f) seen.Add((a.Z + b.Z + c.Z, t));
            }

            seen.Sort((one, other) => other.Far.CompareTo(one.Far));
            foreach (var (_, first) in seen) for (var k = 0; k < 3; k++) Triangles.Add(triangles[first + k]);
            Light = new float[places.Length];
            for (var v = 0; v < Light.Length; v++)
            {
                // In the picture, not in the world: the lamp stays with the camera. A corner's z counts in tiles and the others in pixels.
                var way = ways[v] * new Vector3(1f, 1f, camera.High / camera.Size.Y);
                Light[v] = way.LengthSquared() < 1e-12f ? .8f : .55f + .45f * Math.Max(0f, Vector3.Dot(Vector3.Normalize(new Vector3(-way.X, -way.Y, -way.Z)), Lamp));
            }
        }
    }
}
