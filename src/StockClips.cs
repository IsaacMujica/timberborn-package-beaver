using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Timberborn.BaseComponentSystem;
using UnityEngine;
using UnityEngine.Rendering;
using Plain = System.Numerics;

namespace BeaverKit
{
    /// <summary>The body of one kind of beaver or bot as the game draws it.</summary>
    internal sealed class StockBody
    {
        internal const string Adult = "BeaverAdult", Kit = "BeaverChild", Bot = "Bot";

        internal readonly string Kind;
        internal readonly Plain.Vector3[] Rest;
        internal readonly int[] Triangles;
        internal readonly Plain.Vector2[] PicturePlaces;
        internal readonly Texture Picture;
        internal readonly IReadOnlyList<string> Names;
        private readonly Func<string, Task<ClipRead>> _read;
        private readonly Dictionary<string, Task<ClipRead>> _clips = new Dictionary<string, Task<ClipRead>>();

        private StockBody(string kind, Mesh mesh, Texture picture, IReadOnlyList<string> names, Func<StockBody, string, Task<ClipRead>> read)
        {
            (Kind, Picture, Names) = (kind, picture, names);
            Rest = mesh.vertices.Select(GlbKind.To).ToArray();
            Triangles = mesh.triangles;
            PicturePlaces = mesh.uv.Select(place => new Plain.Vector2(place.x, place.y)).ToArray();
            _read = name => read(this, name);
        }

        internal static string KindOf(BaseComponent one) => Life.IsBot(one) ? Bot : Life.IsKit(one) ? Kit : Adult;

        /// <summary>From any one of its kind that lives in this town.</summary>
        internal static StockBody Of(BaseComponent beaver)
        {
            var hidden = MadeClip.Hidden.Get();
            var kind = KindOf(beaver);
            var rest = kind == Bot ? "Bot_A-Pose" : kind + "_A-pose";
            var control = beaver.AllComponents.Single(hidden.Control.IsInstanceOfType);
            var animator = (Component)hidden.AnimatorOf.GetValue(control);
            var part = animator.GetComponentsInChildren(hidden.BodyUpdater, true).FirstOrDefault(one => hidden.ClipsOf(one)?.Contains(rest) == true) ?? throw new WorkshopException("This " + kind + " has no pose at rest, so another mod has given it a body of its own.");
            var clips = (IDictionary)hidden.BodyClips.GetValue(part);
            var mesh = part.GetComponent<MeshFilter>().sharedMesh;
            var flat = clips[rest];
            var pictures = MadeClip.Hidden.Entered(clips).ToDictionary(one => one.Name, one => one.Clip);
            var states = hidden.StatesOf.GetValue(control);
            return new StockBody(kind, mesh, part.GetComponent<Renderer>().sharedMaterial.GetTexture("_BaseMap"), pictures.Keys.Where(name => !name.EndsWith("ose") && !BentClips.Has(name)).OrderBy(name => name, StringComparer.Ordinal).ToList(), (body, name) =>
            {
                if (!pictures.TryGetValue(name, out var clip)) throw new WorkshopException("There is no animation " + name);
                float speed;
                try
                {
                    speed = hidden.SpeedOf(states, name);
                }
                catch (InvalidOperationException)
                {
                    // An animation that the game has but never plays.
                    speed = 1f;
                }

                return Read(body, hidden.Offsets(clip), hidden.Rotations(clip), hidden.Rotations(flat), speed);
            });
        }

        /// <summary>The graphics card answers some frames later.</summary>
        internal Task<ClipRead> Clip(string name) => _clips.TryGetValue(name, out var clip) ? clip : _clips[name] = _read(name);

        private static Task<ClipRead> Read(StockBody body, Texture moved, Texture turned, Texture flat, float speed)
        {
            var done = new TaskCompletionSource<ClipRead>(TaskCreationOptions.RunContinuationsAsynchronously);
            var answers = new ushort[3][];
            var left = 3;
            Ask(moved, 0);
            Ask(turned, 1);
            Ask(flat, 2);
            return done.Task;

            void Ask(Texture picture, int place) => AsyncGPUReadback.Request(picture, 0, request =>
            {
                if (request.hasError)
                {
                    done.TrySetException(new WorkshopException("The graphics card gave no picture back."));
                    return;
                }

                answers[place] = request.GetData<ushort>().ToArray();
                if (--left > 0) return;
                Task.Run(() =>
                {
                    try
                    {
                        var ways = Numbers(answers[0]).Select(one => new Plain.Vector3(one.X, one.Y, one.Z)).ToArray();
                        done.TrySetResult(new ClipRead(body.Rest, Turns(answers[2]).Take(body.Rest.Length).ToArray(), ways, Turns(answers[1]), body.Triangles, speed));
                    }
                    catch (Exception error)
                    {
                        done.TrySetException(error);
                    }
                });
            });
        }

        private static Plain.Quaternion[] Turns(ushort[] halves) => Numbers(halves).Select(one => Plain.Quaternion.Normalize(new Plain.Quaternion(one.X, one.Y, one.Z, one.W))).ToArray();

        private static IEnumerable<Plain.Vector4> Numbers(ushort[] halves)
        {
            for (var i = 0; i + 3 < halves.Length; i += 4) yield return new Plain.Vector4(Halves.ToFloat(halves[i]), Halves.ToFloat(halves[i + 1]), Halves.ToFloat(halves[i + 2]), Halves.ToFloat(halves[i + 3]));
        }
    }
}
