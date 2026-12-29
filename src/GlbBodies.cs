using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Timberborn.BaseComponentSystem;
using Timberborn.Modding;
using Timberborn.SingletonSystem;
using Timberborn.TimbermeshAnimations;
using UnityEngine;
using UnityEngine.Rendering;
using Plain = System.Numerics;

namespace BeaverKit
{
    /// <summary>
    /// Bodies out of .glb files. The game's animations are read back from the graphics card once and copied to each model, one animation at a time, when a beaver
    /// first plays it. Everything heavy runs on another thread; until it is done a beaver keeps the body that it has.
    /// </summary>
    public sealed class GlbBodies : IUnloadableSingleton
    {
        /// <summary>A model of this mod with one small surface. Its shape and its animations are put in later.</summary>
        internal const string Blank = "BeaverKit/BeaverKit.BlankBody.blueprint";
        internal const string Folder = "BeaverModels";
        private const string Ending = ".glb";
        private const string OfKits = ".kit";
        // No file and no mod can have it in its name.
        private const char Mark = '|';

        private readonly ModRepository _mods;
        private readonly Dictionary<string, GameBody> _game = new Dictionary<string, GameBody>();
        private readonly Dictionary<(string Path, string Of), GlbKind> _kinds = new Dictionary<(string, string), GlbKind>();

        // Made at the workshop since the game was started, so the game doesn't know them yet.
        private readonly List<ModFolder> _more = new List<ModFolder>();
        private readonly HashSet<string> _told = new HashSet<string>();

        public GlbBodies(ModRepository mods) => _mods = mods;

        internal void AddFolder(string id, string name, string folder) => _more.Add(new ModFolder(id, name, folder));

        private IEnumerable<ModFolder> Folders => _mods.EnabledMods.Select(mod => new ModFolder(mod.Manifest.Id, mod.DisplayName, mod.ModDirectory.Path)).Concat(_more);

        /// <summary>
        /// The path with its mod in front. Two mods may both have a BeaverModels/Otter.glb, and each keeps its own. A path alone is what a modder writes in code, where nobody knows whose it is.
        /// </summary>
        internal static string Of(string mod, string path) => mod + Mark + path;

        /// <summary>For a path in a look file: the mod of that file, when it has the model itself. Else the path stays, and it may be in another mod.</summary>
        internal string Of(IReadOnlyCollection<string> sources, string path) => Is(path) ? Of(Folders, sources, path) : path;

        internal static string Of(IEnumerable<ModFolder> mods, IReadOnlyCollection<string> sources, string path)
        {
            if (!IsInside(path)) return path;
            var own = mods.LastOrDefault(mod => sources.Contains(mod.Name) && File.Exists(Path.Combine(mod.Folder, path)));
            return own.Id == null ? path : Of(own.Id, path);
        }

        /// <summary>The file of a path with or without its mod, or null.</summary>
        internal string FileOf(string path) => FilesOf(Folders, path).LastOrDefault();

        internal static IEnumerable<string> FilesOf(IEnumerable<ModFolder> mods, string path)
        {
            if (!Is(path)) return Enumerable.Empty<string>();
            var at = path.IndexOf(Mark);
            var inside = path.Substring(at + 1);
            return IsInside(inside) ? mods.Where(mod => at < 0 || mod.Id == path.Substring(0, at)).Select(mod => Path.GetFullPath(Path.Combine(mod.Folder, inside))).Where(File.Exists) : Enumerable.Empty<string>();
        }

        private static bool IsInside(string path) => path.IndexOf(Mark) < 0 && !Path.IsPathRooted(path) && !path.Split('/', '\\').Contains("..");

        /// <summary>All that was made of this file is thrown away; the next beaver gets it anew. Nobody may wear it any more.</summary>
        internal void Forget(string path)
        {
            foreach (var key in _kinds.Keys.Where(key => key.Path == path).ToList())
            {
                _kinds[key].Dispose();
                _kinds.Remove(key);
            }
        }

        internal static bool Is(string path) => path != null && path.EndsWith(Ending, StringComparison.OrdinalIgnoreCase);

        /// <summary>The models in the folder of a mod, with their paths inside it. A kit without a file of its own is made from the adults' one.</summary>
        internal static IEnumerable<(string Name, string Adult, string Kit)> In(string mod)
        {
            var names = Directory.GetFiles(Path.Combine(mod, Folder)).Select(Path.GetFileName).Where(Is).OrderBy(name => name, StringComparer.Ordinal).ToList();
            foreach (var file in names)
            {
                var name = file.Substring(0, file.Length - Ending.Length);
                if (name.EndsWith(OfKits, StringComparison.OrdinalIgnoreCase)) continue;
                var kit = names.FirstOrDefault(one => string.Equals(one, name + OfKits + Ending, StringComparison.OrdinalIgnoreCase)) ?? file;
                yield return (name, $"{Folder}/{file}", $"{Folder}/{kit}");
            }
        }

        /// <summary>`asKit`: kits get the adults' file, so the kit is made from it.</summary>
        internal GlbKind Get(string path, bool asKit, BaseComponent beaver)
        {
            var of = StockBody.KindOf(beaver);
            if (_kinds.TryGetValue((path, of), out var kind)) return kind;
            var file = Find(path);
            return _kinds[(path, of)] = new GlbKind(path, file, GameOf(beaver), asKit);
        }

        /// <summary>The game's own animations. `beaver` is any one of that age or any bot, and only asked the first time.</summary>
        internal GameBody GameOf(BaseComponent beaver)
        {
            var of = StockBody.KindOf(beaver);
            if (!_game.TryGetValue(of, out var game)) _game[of] = game = new GameBody(beaver, of);
            return game;
        }

        /// <summary>The last mod counts, as for the game's own files.</summary>
        private string Find(string path)
        {
            if (!IsInside(path.Substring(path.IndexOf(Mark) + 1))) throw new InvalidOperationException($"{path} must be a path inside your mod");
            var files = FilesOf(Folders, path).Distinct().ToList();
            if (files.Count > 1 && _told.Add(path)) Log.Problem($"{path} is in more than one mod: {string.Join(", ", files)}. The last one counts. Give your model a name with your mod's name in it");
            return files.LastOrDefault() ?? throw new InvalidOperationException($"no mod has the file {path}. It starts in the folder of your mod, with big and small letters as they are");
        }

        public void Unload()
        {
            foreach (var kind in _kinds.Values) kind.Dispose();
            foreach (var game in _game.Values) game.Over = true;
            _kinds.Clear();
            _game.Clear();
        }
    }

    /// <summary>A mod with the folder of its files.</summary>
    internal readonly struct ModFolder
    {
        internal readonly string Id, Name, Folder;

        internal ModFolder(string id, string name, string folder) => (Id, Name, Folder) = (id, name, folder);
    }

    /// <summary>The game's adult, child or bot, with all its animations read back.</summary>
    internal sealed class GameBody
    {
        private readonly TaskCompletionSource<GameRead> _done = new TaskCompletionSource<GameRead>(TaskCreationOptions.RunContinuationsAsynchronously);
        internal bool Over;

        /// <summary>One of the game's own pictures. How the card reads between two frames is set in it, so ours are set alike.</summary>
        internal Texture Like { get; private set; }

        internal GameBody(BaseComponent beaver, string of)
        {
            try
            {
                if (!SystemInfo.supportsAsyncGPUReadback) throw new NotSupportedException("the graphics card can't give pictures back");
                Ask(beaver, of);
            }
            catch (Exception error)
            {
                _done.TrySetException(error);
            }
        }

        internal Task<GameRead> Ready => _done.Task;

        private void Ask(BaseComponent beaver, string of)
        {
            var hidden = MadeClip.Hidden.Get();
            var animator = (Component)BodyShop.Clips.LeaderOf(beaver);
            var start = of + "_";
            // Another mod may have hung more animated things on the beaver. The body is the part that can stand still.
            var part = animator.GetComponentsInChildren(hidden.BodyUpdater, true).FirstOrDefault(one => hidden.BodyClips.GetValue(one) is IDictionary has && has.Contains(start + "idle"))
                ?? throw new InvalidOperationException("another mod has given it a body of its own, which has no " + start + "idle");
            var mesh = part.GetComponent<MeshFilter>().sharedMesh;
            var (rest, triangles) = (mesh.vertices.Select(GlbKind.To).ToArray(), mesh.triangles);
            // Clips that another mod added are taken along when they are made for this body.
            var clips = MadeClip.Hidden.Entered((IDictionary)hidden.BodyClips.GetValue(part)).Select(one => (one.Name, Picture: hidden.Offsets(one.Clip))).Where(one => one.Picture && one.Picture.width == rest.Length).ToList();
            var pictures = new Dictionary<string, ushort[]>();
            var left = clips.Count;
            Like = clips[0].Picture;
            foreach (var (name, picture) in clips)
            {
                AsyncGPUReadback.Request(picture, 0, request =>
                {
                    if (Over || _done.Task.IsCompleted) return;
                    if (request.hasError)
                    {
                        _done.TrySetException(new InvalidOperationException("the graphics card gave no picture back"));
                        return;
                    }

                    pictures[name] = request.GetData<ushort>().ToArray();
                    if (--left == 0) Task.Run(() =>
                    {
                        try
                        {
                            _done.TrySetResult(new GameRead(rest, triangles, pictures, of));
                        }
                        catch (Exception error)
                        {
                            _done.TrySetException(error);
                        }
                    });
                });
            }
        }
    }

    /// <summary>One .glb file as a body for adults, for kits or for bots, shared by all that wear it.</summary>
    internal sealed class GlbKind : IDisposable
    {
        private readonly string _path;
        private readonly GameBody _game;
        private readonly Task<ModelBody> _work;
        private readonly Dictionary<string, (Task<MadeMove> Work, GlbMove Done)> _moves = new Dictionary<string, (Task<MadeMove>, GlbMove)>();
        private readonly List<UnityEngine.Object> _made = new List<UnityEngine.Object>();
        private Mesh _mesh;
        private Texture2D _picture;

        internal GlbKind(string path, string file, GameBody game, bool asKit)
        {
            (_path, _game) = (path, game);
            _work = Task.Run(async () =>
            {
                var text = Path.ChangeExtension(file, ".body.json");
                var (bytes, more) = (File.ReadAllBytes(file), File.Exists(text) ? File.ReadAllText(text) : null);
                return new ModelBody(bytes, more, await game.Ready, asKit);
            });
        }

        internal bool Done => _work.IsCompleted;

        /// <summary>Only when done. Throws when the file is wrong.</summary>
        internal ModelBody Body => _work.GetAwaiter().GetResult();

        /// <summary>The animation, or null while it is being made. The first call begins with that.</summary>
        internal GlbMove Move(string name, bool looped)
        {
            if (!_moves.TryGetValue(name, out var move)) _moves[name] = move = (Task.Run(() => Body.Make(name, looped)), null);
            if (move.Done != null || !move.Work.IsCompleted) return move.Done;
            var made = move.Work.GetAwaiter().GetResult();
            var done = new GlbMove(made, Picture(made, made.Offsets), Picture(made, made.Rotations), Body.IsOwn(name) ? made.Frames / 24f : (float?)null);
            // They are on the graphics card now.
            made.Offsets = made.Rotations = null;
            _moves[name] = (null, done);
            return done;
        }

        /// <summary>Puts the shape and the picture into a blank model.</summary>
        internal void Fill(GameObject thing, bool ownPicture)
        {
            var part = thing.GetComponentInChildren<MeshRenderer>(true);
            part.GetComponent<MeshFilter>().sharedMesh = _mesh ??= MakeMesh();
            var material = part.material;
            // The beaver's own maps are drawn for its shape, so a new shape would get its folds and its shine in the wrong places.
            material.SetTexture("_BumpMap", Plate("flat", new Color32(255, 128, 255, 128)));
            material.SetTexture("_MetallicGlossMap", Plate("dull", new Color32(0, 0, 0, 40)));
            material.SetTexture("_OcclusionMap", Plate("open", new Color32(255, 255, 255, 255)));
            if (ownPicture) return;
            _picture ??= MakePicture();
            material.SetTexture("_BaseMap", _picture);
        }

        public void Dispose()
        {
            foreach (var one in _made) UnityEngine.Object.Destroy(one);
            _made.Clear();
        }

        private readonly Dictionary<string, Texture2D> _plates = new Dictionary<string, Texture2D>();

        private Texture2D Plate(string name, Color32 color)
        {
            if (_plates.TryGetValue(name, out var plate)) return plate;
            plate = Keep(new Texture2D(1, 1, TextureFormat.RGBA32, false, true) { name = "BeaverKit." + name });
            plate.SetPixels32(new[] { color });
            plate.Apply(false, true);
            return _plates[name] = plate;
        }

        private Mesh MakeMesh()
        {
            var (model, body) = (Body.Model, Body.Body);
            foreach (var note in Body.Notes) Log.Write($"{_path}: {note}");
            var mesh = Keep(new Mesh { name = _path });
            mesh.SetVertices(body.Rest.Select(From).ToList());
            mesh.SetNormals(body.Flat.Select(turn => From(Plain.Vector3.Transform(-Plain.Vector3.UnitX, turn))).ToList());
            mesh.SetTangents(body.Flat.Select(turn => (Vector4)From(Plain.Vector3.Transform(-Plain.Vector3.UnitZ, turn)) + new Vector4(0, 0, 0, -1)).ToList());
            mesh.SetColors(Enumerable.Repeat(Color.white, body.Rest.Length).ToList());
            mesh.SetUVs(0, model.PicturePlaces.Select(place => new Vector2(place.X, place.Y)).ToList());
            mesh.SetUVs(1, new List<Vector2>(new Vector2[body.Rest.Length]));
            mesh.SetTriangles(model.Triangles, 0);
            mesh.RecalculateBounds();
            // The card moves the corners, so the game can't know how far they go. Lying down or with open wings it is wider than at rest.
            var bounds = mesh.bounds;
            bounds.Expand(bounds.size.magnitude);
            mesh.bounds = bounds;
            return mesh;
        }

        private Texture2D MakePicture()
        {
            var bytes = Body.Model.Picture;
            if (bytes == null) throw new InvalidOperationException("there is no picture in the file. Put one in it, or name one in BodyPicture");
            if (!Body.Model.HasPicturePlaces) throw new InvalidOperationException("the shape doesn't say where its picture goes (it has no UV map)");
            var picture = Keep(new Texture2D(2, 2, TextureFormat.RGBA32, true) { name = _path, anisoLevel = 4 });
            if (!picture.LoadImage(bytes, false)) throw new InvalidOperationException("its picture can't be read. A PNG or a JPEG is needed");
            if (picture.width % 4 == 0 && picture.height % 4 == 0) picture.Compress(true);
            picture.Apply(true, true);
            return picture;
        }

        private Texture2D Picture(MadeMove made, ushort[] halves)
        {
            var picture = Keep(new Texture2D(halves.Length / 4 / made.Frames, made.Frames, TextureFormat.RGBAHalf, false, true) { name = made.Name, filterMode = _game.Like.filterMode, wrapMode = _game.Like.wrapMode, anisoLevel = _game.Like.anisoLevel });
            picture.SetPixelData(halves, 0);
            picture.Apply(false, true);
            return picture;
        }

        private T Keep<T>(T one) where T : UnityEngine.Object
        {
            _made.Add(one);
            return one;
        }

        internal static Plain.Vector3 To(Vector3 one) => new Plain.Vector3(one.x, one.y, one.z);

        internal static Vector3 From(Plain.Vector3 one) => new Vector3(one.X, one.Y, one.Z);
    }

    internal sealed class GlbMove
    {
        internal readonly MadeMove Made;
        /// <summary>The game's own kind of clip, the same one for every beaver.</summary>
        internal readonly object Clip;
        /// <summary>Null for as long as the game's own takes.</summary>
        internal readonly float? Seconds;

        internal GlbMove(MadeMove made, Texture offsets, Texture rotations, float? seconds)
        {
            Made = made;
            Seconds = seconds;
            Clip = MadeClip.Hidden.Get().NewBodyClip(made.Name, made.Frames, offsets.width, offsets, rotations);
        }
    }

    /// <summary>The .glb body of one beaver: fills it when it is ready, gives it each animation as it comes, and carries hats and tools over to it.</summary>
    internal sealed class GlbWearer
    {
        private readonly GlbKind _kind;
        private readonly GameObject _thing;
        private readonly bool _ownPicture;
        private readonly Component _leader;
        private readonly List<Hung> _hung = new List<Hung>();
        private readonly HashSet<string> _has = new HashSet<string>();
        private GlbMove _now;
        private bool _looped, _filled;

        // For one frame at a time, so all beavers share them.
        private static readonly (Plain.Quaternion Turn, Plain.Vector3 Shift)[] Fit = new (Plain.Quaternion, Plain.Vector3)[Limbs.Count];
        private static readonly Plain.Vector3[] Joints = new Plain.Vector3[Limbs.Count];
        private static readonly Plain.Quaternion[] Turns = new Plain.Quaternion[Limbs.Count];

        internal GlbWearer(GlbKind kind, GameObject thing, IAnimator leader, bool kit, bool ownPicture)
        {
            (_kind, _thing, _leader, _ownPicture) = (kind, thing, (Component)leader, ownPicture);
            if (kit) return;
            foreach (var bone in _leader.GetComponentsInChildren(MadeClip.Hidden.Get().BoneUpdater, true)) if (Hangers.Knows(bone.name)) _hung.Add(new Hung(bone.transform));
        }

        /// <summary>Also when it went wrong; the next question then throws.</summary>
        internal bool Done => _kind.Done;

        internal string Best(string game) => _kind.Body.Best(game);

        /// <summary>The top of its head at rest, and how wide the head is beside that of the game's beaver.</summary>
        internal (Vector3 Top, float Wide) Head => (GlbKind.From(_kind.Body.Hangers.TopOfHead), _kind.Body.Hangers.HeadSize);

        internal GlbMove Move(string clip, bool looped) => _kind.Move(clip, looped);

        /// <summary>While it is still unseen, so that the game lights it and highlights it like the rest.</summary>
        internal void Fill()
        {
            if (_filled) return;
            _filled = true;
            _kind.Fill(_thing, _ownPicture);
        }

        internal void Play(IAnimator animator, GlbMove move, bool looped, float gameSeconds)
        {
            var hidden = MadeClip.Hidden.Get();
            if (_has.Add(move.Made.Name))
            {
                var part = ((Component)animator).GetComponentInChildren(hidden.BodyUpdater, true);
                ((IDictionary)hidden.BodyClips.GetValue(part))[move.Made.Name] = move.Clip;
                var entry = hidden.NewEntry(move.Made.Name, move.Seconds ?? gameSeconds);
                ((IDictionary)hidden.Entries.GetValue(animator))[move.Made.Name] = entry;
                ((IList)hidden.EntryList.GetValue(animator)).Add(entry);
            }

            animator.Play(move.Made.Name, looped);
            (_now, _looped) = (move, looped);
        }

        /// <summary>After the game has put its bones where its own body has them. `part` is how much of the animation is over, `game` the game's one, and `still` when both are as they were.</summary>
        internal void Hang(float part, string game, bool still)
        {
            if (_now == null) return;
            var body = _kind.Body;
            GameMotion motion = null;
            var (first, second, between) = (0, 0, 0f);
            var (from, to, along) = (0, 0, 0f);
            var known = 0;
            foreach (var one in _hung)
            {
                if (!one.Carries())
                {
                    // The next hat may come while nothing moves, and must not be taken for one that is in its place.
                    one.Back();
                    continue;
                }

                if (still && one.IsOurs)
                {
                    // The game puts its bones back in every frame, in a paused game too.
                    one.Again();
                    continue;
                }

                if (motion == null)
                {
                    if (!body.Game.Motions.TryGetValue(game, out motion)) return;
                    (first, second, between) = At(motion.Count);
                    (from, to, along) = At(_now.Made.Frames);
                }

                // Only the limb that carries it, or both hands. Working out all of them was most of the time that a hat cost.
                foreach (var i in Hangers.LimbsOf(one.Name))
                {
                    if ((known & 1 << i) != 0) continue;
                    known |= 1 << i;
                    Fit[i] = (Plain.Quaternion.Slerp(motion.Fits[first][i].Turn, motion.Fits[second][i].Turn, between), Plain.Vector3.Lerp(motion.Fits[first][i].Shift, motion.Fits[second][i].Shift, between));
                    Joints[i] = Plain.Vector3.Lerp(_now.Made.Joints[from][i], _now.Made.Joints[to][i], along);
                    Turns[i] = Plain.Quaternion.Slerp(_now.Made.Turns[from][i], _now.Made.Turns[to][i], along);
                }

                one.Look();
                var (place, turn, size) = body.Hangers.Where(one.Name, GlbKind.To(one.Place), new Plain.Quaternion(one.Turn.x, one.Turn.y, one.Turn.z, one.Turn.w), Fit, Joints, Turns);
                one.Put(GlbKind.From(place), new Quaternion(turn.X, turn.Y, turn.Z, turn.W), one.Size * size);
            }

            (int, int, float) At(int frames)
            {
                var at = Mathf.Clamp01(part) * (_looped ? frames : frames - 1);
                var first = Mathf.Min((int)at, frames - 1);
                return (_looped && (int)at >= frames ? 0 : first, _looped ? (first + 1) % frames : Mathf.Min(first + 1, frames - 1), at - (int)at);
            }
        }

        internal void LetGo()
        {
            foreach (var one in _hung) if (one.Bone) one.Back();
        }

        /// <summary>
        /// A bone of the game's body. The game doesn't write to it in every frame: not while it stands still, and not what stays the same all through an animation. So
        /// what we wrote ourselves must not be taken for the game's.
        /// </summary>
        private sealed class Hung
        {
            internal readonly Transform Bone;
            internal readonly string Name;
            internal Vector3 Place, Size;
            internal Quaternion Turn;
            private Vector3 _place, _size;
            private Quaternion _turn;
            private bool _ours;

            internal Hung(Transform bone) => (Bone, Name) = (bone, bone.name);

            internal bool IsOurs => _ours;

            /// <summary>The game keeps hats and bags that nobody wears on the bone, switched off.</summary>
            internal bool Carries()
            {
                for (var i = Bone.childCount - 1; i >= 0; i--) if (Bone.GetChild(i).gameObject.activeSelf) return true;
                return false;
            }

            internal void Look()
            {
                if (!_ours || Bone.localPosition != _place) Place = Bone.localPosition;
                if (!_ours || Bone.localRotation != _turn) Turn = Bone.localRotation;
                if (!_ours || Bone.localScale != _size) Size = Bone.localScale;
            }

            internal void Put(Vector3 place, Quaternion turn, Vector3 size)
            {
                Bone.SetLocalPositionAndRotation(place, turn);
                Bone.localScale = size;
                // Asked again, because the game keeps them in its own way.
                (_place, _turn, _size, _ours) = (Bone.localPosition, Bone.localRotation, Bone.localScale, true);
            }

            internal void Again()
            {
                if (Bone.localPosition != _place || Bone.localRotation != _turn) Bone.SetLocalPositionAndRotation(_place, _turn);
                if (Bone.localScale != _size) Bone.localScale = _size;
            }

            internal void Back()
            {
                if (!_ours) return;
                Look();
                Bone.SetLocalPositionAndRotation(Place, Turn);
                Bone.localScale = Size;
                _ours = false;
            }
        }
    }
}
