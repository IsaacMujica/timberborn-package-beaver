using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace BeaverKit
{
    /// <summary>A body made from a file, ready for any animation: the file's own ones and copies of all the game's. All plain numbers, for another thread.</summary>
    internal sealed class ModelBody
    {
        // What the game calls the first word doesn't matter, only that there is one.
        private const string Prefix = "Own_";

        internal readonly GlbModel Model;
        internal readonly NewBody Body;
        internal readonly Hangers Hangers;
        internal readonly IReadOnlyList<string> Notes, Names;
        internal readonly GameRead Game;
        /// <summary>What the modder has put right in it.</summary>
        internal readonly BodyFile File;
        private readonly BodyCopy _copy;
        private readonly BodyMaker _maker;
        private readonly MoveGroups _groups;
        // How much smaller its own animations are for a kit.
        private readonly float _size;
        private readonly Dictionary<string, GlbClip> _own = new Dictionary<string, GlbClip>();

        /// <summary>`asKit`: the file is an adult and a kit is made from it.</summary>
        internal ModelBody(byte[] glb, string text, GameRead game, bool asKit)
        {
            Model = GlbFile.Read(glb);
            if (Model.Corners.Count > MostCorners) throw new GlbException($"it has {Model.Corners.Count} corners. More than {MostCorners} don't fit; the game's beaver has 877");
            var file = text == null ? new BodyFile() : BodyFile.Read(text);
            Game = game;
            _maker = new BodyMaker(Model, game.Body, game.Triangles, file);
            File = file;
            var body = _maker.Make();
            _size = asKit && !file.Copy ? NewBody.KitSize : 1f;
            Body = !asKit ? body : file.Copy ? body.AsKit() : body.Smaller();
            _copy = new BodyCopy(game.Body, Body);
            Hangers = new Hangers(game.Body, Body, file);
            // The shape of a kit is made, so the file's own animations don't fit it.
            if (!asKit || !file.Copy) foreach (var clip in Model.Clips) _own[Prefix + Known(clip.Name, game.Motions.Keys)] = clip;
            if (!file.Copy && _own.Count == 0) throw new GlbException("its .body.json has \"Copy\": false, but there is no animation in the file. At least one called Stand is needed");
            Names = _own.Keys.Concat(file.Copy ? game.Motions.Keys : Enumerable.Empty<string>()).ToList();
            if (!file.Copy) _groups = new MoveGroups(_own.Keys.ToList());
            var notes = _maker.Notes.ToList();
            if (Model.Corners.Count > 3000) notes.Add($"it has {Model.Corners.Count} corners, the game's beaver 877. Each animation takes that much more room on the graphics card");
            if (_own.Count > 0) notes.Add("animations of its own: " + string.Join(", ", Model.Clips.Select(clip => $"{clip.Name} plays as {Known(clip.Name, game.Motions.Keys)}")));
            Notes = notes;
        }

        internal const int MostCorners = 16384;

        /// <summary>"Mouse_walk", "Walk" and "walking" all are the game's "walk"; a new name stays as it is.</summary>
        private static string Known(string name, IEnumerable<string> game)
        {
            var moves = game.Select(one => one.Substring(one.IndexOf('_') + 1)).ToList();
            foreach (var said in new[] { name.Replace(' ', '_'), name.Substring(name.IndexOf('_') + 1).Replace(' ', '_') })
            {
                if ((moves.FirstOrDefault(move => string.Equals(move, said, StringComparison.OrdinalIgnoreCase)) ?? moves.FirstOrDefault(move => Stem(move) == Stem(said))) is { } known) return known;
            }

            return name;
        }

        /// <summary>"sit" and "sitting", "dance" and "dancing" become the same.</summary>
        internal static string Stem(string move)
        {
            move = move.ToLowerInvariant();
            if (move.EndsWith("ing") && move.Length > 5) move = move.Substring(0, move.Length - 3);
            move = move.TrimEnd('e');
            return move.Length > 3 && move[move.Length - 1] == move[move.Length - 2] ? move.Substring(0, move.Length - 1) : move;
        }

        /// <summary>For the tests.</summary>
        internal static string KnownAs(string name, params string[] game) => Known(name, game);

        /// <summary>The animation of this body that plays when the game's beaver does `game`.</summary>
        internal string Best(string game) => _groups != null ? _groups.Best(BentClips.StockOf(game), game) : BentClips.Has(game) ? game : ClipNames.Best(game, Names);

        /// <summary>One animation with its corners, and how well it fits. `repair` instead of what the file says.</summary>
        internal (Copied Made, MoveScore Score) Try(string name, bool looped, Repair? repair = null)
        {
            var made = Copy(name, looped, repair ?? RepairOf(name));
            return (made, IsOwn(name) ? default : MoveScore.Of(Body, Model.Triangles, made, Game.MotionOf(name).Lowest, Body.Height / Game.Body.Height));
        }

        internal Repair RepairOf(string name) => File.Repairs.TryGetValue(BentClips.StockOf(name) is var stock ? stock.Substring(stock.IndexOf('_') + 1) : name, out var repair) ? repair : Repair.None;

        private Copied Copy(string name, bool looped, Repair repair)
        {
            if (_own.TryGetValue(name, out var clip)) return OfFile(clip);
            var made = _copy.Make(Game.MotionOf(name), repair);
            ExtraParts.Move(Body, BentClips.StockOf(name), looped, made);
            return made;
        }

        internal bool IsOwn(string name) => _own.ContainsKey(name);

        internal MadeMove Make(string name, bool looped)
        {
            var made = Copy(name, looped, RepairOf(name));
            var (offsets, rotations) = Halves.Pictures(Body.Rest, made.Places, made.Turned);
            return new MadeMove(name, made.Places.Length, offsets, rotations, made.Joints, made.Turns);
        }

        private Copied OfFile(GlbClip clip)
        {
            var places = clip.Corners.Select(frame => frame.Select(corner => _size * _maker.Place(corner)).ToArray()).ToArray();
            var turned = clip.Normals.Select(frame => frame.Select((normal, v) => Quaternion.Normalize(BodyCopy.Between(_maker.Direction(Model.Normals[v]), _maker.Direction(normal)) * Body.Flat[v])).ToArray()).ToArray();
            // Hats and tools need to know how the limbs went.
            var all = Enumerable.Repeat(1f, Body.Rest.Length).ToArray();
            var core = Enumerable.Range(0, Limbs.Count).Select(limb =>
            {
                for (; limb >= 0; limb = Limbs.All[limb].Parent)
                {
                    var own = Body.LimbOf.Select(one => one == limb ? 1f : 0f).ToArray();
                    if (own.Count(share => share > 0f) >= 4) return own;
                }

                return all;
            }).ToArray();
            var fits = places.Select(frame => Limbs.Fit(Body.Rest, frame, core)).ToArray();
            return new Copied
            {
                Places = places, Turned = turned, Turns = fits.Select(fit => fit.Select(one => one.Turn).ToArray()).ToArray(),
                Joints = fits.Select(fit => fit.Select((one, limb) => Vector3.Transform(Body.Points[(int)Limbs.All[limb].From], one.Turn) + one.Shift).ToArray()).ToArray()
            };
        }
    }

    /// <summary>The clips that MadeClip has bent out of the game's own, so that another body can do the same. The names begin with the kind of beaver.</summary>
    internal static class BentClips
    {
        private static readonly ConcurrentDictionary<string, (string Stock, Vector3[] Moved)> All = new ConcurrentDictionary<string, (string, Vector3[])>();

        /// <summary>`moved` is how far each corner is from its place at rest, frame after frame.</summary>
        internal static void Add(string name, string stock, Vector3[] moved) => All[name] = (stock, moved);

        internal static void Remove(string name) => All.TryRemove(name, out _);

        internal static bool Has(string name) => All.ContainsKey(name);

        /// <summary>The clip of the game that it was made from, or the name itself.</summary>
        internal static string StockOf(string name) => All.TryGetValue(name, out var clip) ? clip.Stock : name;

        internal static Vector3[][] FramesOf(string name, Vector3[] rest)
        {
            if (!All.TryGetValue(name, out var clip)) throw new InvalidOperationException("there is no animation " + name);
            return Enumerable.Range(0, clip.Moved.Length / rest.Length).Select(f => rest.Select((place, v) => place + clip.Moved[f * rest.Length + v]).ToArray()).ToArray();
        }
    }

    /// <summary>One animation of a made body, as the graphics card takes it.</summary>
    internal sealed class MadeMove
    {
        internal readonly string Name;
        internal readonly int Frames;
        internal ushort[] Offsets, Rotations;
        internal readonly Vector3[][] Joints;
        internal readonly Quaternion[][] Turns;

        internal MadeMove(string name, int frames, ushort[] offsets, ushort[] rotations, Vector3[][] joints, Quaternion[][] turns) =>
            (Name, Frames, Offsets, Rotations, Joints, Turns) = (name, frames, offsets, rotations, joints, turns);
    }

    /// <summary>All that is known of a body of the game: its limbs, and what they do in each of its animations.</summary>
    internal sealed class GameRead
    {
        /// <summary>Where the joints of the game's adult are at rest. Its child has them at .6 of that.</summary>
        private static readonly Vector3[] SeenMiddle = { new Vector3(0, .13f, -.12f), new Vector3(0, .26f, -.07f), new Vector3(0, .41f, .02f), new Vector3(0, .45f, .2f), new Vector3(0, .1f, -.21f), new Vector3(0, .045f, -.34f), new Vector3(0, .02f, -.55f) },
            SeenSide = { new Vector3(.09f, .37f, .02f), new Vector3(.165f, .3f, .01f), new Vector3(.2f, .25f, .06f), new Vector3(.225f, .2f, .1f), new Vector3(.09f, .17f, -.08f), new Vector3(.12f, .1f, -.03f), new Vector3(.12f, .035f, -.1f), new Vector3(.13f, .01f, .02f) };

        /// <summary>The bots of both factions have them at the same places.</summary>
        private static readonly Vector3[] BotMiddle = { new Vector3(0, .2f, 0), new Vector3(0, .29f, .02f), new Vector3(0, .455f, .13f), new Vector3(0, .46f, .29f), new Vector3(0, .17f, -.14f), new Vector3(0, .12f, -.24f), new Vector3(0, .05f, -.46f) },
            BotSide = { new Vector3(.12f, .37f, .072f), new Vector3(.193f, .317f, .073f), new Vector3(.262f, .245f, .077f), new Vector3(.298f, .198f, .083f), new Vector3(.145f, .2f, .043f), new Vector3(.145f, .11f, .04f), new Vector3(.145f, .05f, .01f), new Vector3(.145f, .014f, .16f) };

        internal readonly MovedBody Body;
        internal readonly int[] Triangles;
        /// <summary>The main thread reads it while another one adds poses.</summary>
        internal readonly ConcurrentDictionary<string, GameMotion> Motions = new ConcurrentDictionary<string, GameMotion>();

        /// <summary>`clips` are the pictures of the offsets, straight from the graphics card.</summary>
        internal GameRead(Vector3[] rest, int[] triangles, IReadOnlyDictionary<string, ushort[]> clips, string of)
        {
            Triangles = triangles;
            var frames = clips.ToDictionary(clip => clip.Key, clip => Halves.Places(clip.Value, rest));
            // The rest pose moves nothing, so it tells nothing.
            Body = Limbs.Search(rest, frames.Where(clip => !clip.Key.EndsWith("A-pose", StringComparison.OrdinalIgnoreCase)).SelectMany(clip => clip.Value).ToArray(), Seen(of), of == StockBody.Bot ? Limbs.Pieces(rest, triangles) : null);
            foreach (var (name, moved) in frames) Motions[name] = new GameMotion(Body, moved);
        }

        /// <summary>One of the game's animations, or a pose of Package Beaver, which is known only once a beaver has played it.</summary>
        internal GameMotion MotionOf(string name) => Motions.GetOrAdd(name, _ => new GameMotion(Body, BentClips.FramesOf(name, Body.Rest)));

        internal static Vector3[] Seen(string of) => of == StockBody.Bot ? Both(BotMiddle, BotSide, 1f) : Both(SeenMiddle, SeenSide, of == StockBody.Kit ? .6f : 1f);

        private static Vector3[] Both(Vector3[] middle, Vector3[] side, float size) => middle.Concat(side).Concat(side.Select(one => one * new Vector3(-1f, 1f, 1f))).Select(one => one * size).ToArray();
    }
}
