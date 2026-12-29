using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using Newtonsoft.Json.Linq;

namespace BeaverKit
{
    /// <summary>
    /// Reads a model from a .glb file, the format that Blender and Blockbench save: its shape, its picture, its skeleton and its own animations.
    /// Everything comes out in the game's space (y up, looking along z, x mirrored) and plain numbers, so no part of this needs Unity.
    /// Every fault throws <see cref="GlbException"/> with a text that a modder can act on.
    /// </summary>
    internal sealed class GlbFile
    {
        internal const float FramesPerSecond = 24f;
        private const uint Magic = 0x46546C67, JsonPart = 0x4E4F534A, BinaryPart = 0x004E4942;
        private const int Triangles = 4;

        private readonly JObject _json;
        private readonly byte[] _file;
        private readonly int _binaryAt, _binaryLength;
        private readonly Dictionary<int, float[][]> _numbers = new Dictionary<int, float[][]>();
        private Node[] _nodes;
        private int[] _order;

        private GlbFile(byte[] file)
        {
            _file = file;
            if (file.Length < 20 || BitConverter.ToUInt32(file, 0) != Magic) throw new GlbException("this is no .glb file. In Blender choose File, Export, glTF 2.0 with the format \"glTF Binary (.glb)\"");
            if (BitConverter.ToUInt32(file, 4) != 2) throw new GlbException("the file has an old format, only glTF 2.0 is read");
            for (long at = 12; at + 8 <= file.Length;)
            {
                long length = BitConverter.ToUInt32(file, (int)at);
                var kind = BitConverter.ToUInt32(file, (int)at + 4);
                at += 8;
                if (at + length > file.Length) throw new GlbException("the file ends too early, export or copy it again");
                if (kind == JsonPart && _json == null) _json = JObject.Parse(Encoding.UTF8.GetString(file, (int)at, (int)length));
                else if (kind == BinaryPart && _binaryLength == 0) (_binaryAt, _binaryLength) = ((int)at, (int)length);
                at += length;
            }

            if (_json == null) throw new GlbException("the file has no description of a model in it");
        }

        internal static GlbModel Read(byte[] file)
        {
            try
            {
                return new GlbFile(file).Read();
            }
            catch (Exception error) when (!(error is GlbException))
            {
                throw new GlbException("the file can't be read: " + error.Message, error);
            }
        }

        private GlbModel Read()
        {
            foreach (var needed in List(_json, "extensionsRequired").Select(one => (string)one))
            {
                if (needed == "KHR_draco_mesh_compression" || needed == "EXT_meshopt_compression") throw new GlbException("the shape is compressed. Turn off Compression in the export window and save again");
                if (needed == "KHR_texture_basisu" || needed == "EXT_texture_webp") throw new GlbException("the picture must be a PNG or a JPEG");
                if (needed == "KHR_mesh_quantization" || needed.StartsWith("KHR_materials_") || needed == "KHR_texture_transform") continue;
                throw new GlbException($"the file needs {needed}, which Package Beaver doesn't know");
            }

            ReadNodes();
            var world = Worlds(_nodes.Select(node => node.Rest).ToArray());
            var model = new GlbModel();
            var parts = ReadShapes(world, model);
            if (model.Corners.Count == 0) throw new GlbException("the file has no shape in it. Select the body before you export, or turn off \"Selected Objects\"");
            KeepBones(model, world, parts);
            KeepSpots(model, world);
            ReadAnimations(model, world, parts);
            ReadPicture(model);
            return model;
        }

        // The parts of the scene

        private void ReadNodes()
        {
            var all = List(_json, "nodes");
            _nodes = all.Select((node, i) => new Node { Name = (string)node["name"] ?? "part " + i, Rest = Pose.Of((JObject)node), Mesh = (int?)node["mesh"] ?? -1, Skin = (int?)node["skin"] ?? -1 }).ToArray();
            for (var i = 0; i < all.Count; i++)
            {
                foreach (var child in List((JObject)all[i], "children"))
                {
                    if (_nodes[(int)child].Parent >= 0) throw new GlbException($"{_nodes[(int)child].Name} hangs on two things");
                    _nodes[(int)child].Parent = i;
                }
            }

            // Parents before children. A file says nothing about the order.
            var order = new List<int>();
            var known = new HashSet<int> { -1 };
            while (order.Count < _nodes.Length)
            {
                var before = order.Count;
                for (var i = 0; i < _nodes.Length; i++) if (!known.Contains(i) && known.Contains(_nodes[i].Parent)) { known.Add(i); order.Add(i); }
                if (order.Count == before) throw new GlbException("the parts of the file hang on each other in a circle");
            }

            _order = order.ToArray();
            // Only what the shown scene holds. Blender may write several.
            var scenes = List(_json, "scenes");
            if (scenes.Count == 0) return;
            var shown = new HashSet<int>(List((JObject)scenes[(int?)_json["scene"] ?? 0], "nodes").Select(one => (int)one));
            foreach (var i in _order)
            {
                if (_nodes[i].Parent >= 0 && shown.Contains(_nodes[i].Parent)) shown.Add(i);
                if (!shown.Contains(i)) _nodes[i].Mesh = -1;
            }
        }

        private Matrix4x4[] Worlds(Pose[] poses)
        {
            var world = new Matrix4x4[_nodes.Length];
            foreach (var i in _order) world[i] = _nodes[i].Parent < 0 ? poses[i].Matrix : poses[i].Matrix * world[_nodes[i].Parent];
            return world;
        }

        // The shape

        /// <summary>A shape as it was drawn, before its limbs moved it. A part without a skeleton hangs on the one thing that holds it.</summary>
        private sealed class Part
        {
            internal Vector3[] Corners, Normals;
            /// <summary>For each corner up to four places in Holders.</summary>
            internal (int Holder, float Share)[][] Held;
            internal int[] Holders;
            /// <summary>From the space of the shape to the space of each holder.</summary>
            internal Matrix4x4[] Into;
            internal int First;
        }

        private List<Part> ReadShapes(Matrix4x4[] world, GlbModel model)
        {
            var parts = new List<Part>();
            var meshes = List(_json, "meshes");
            for (var i = 0; i < _nodes.Length; i++)
            {
                if (_nodes[i].Mesh < 0) continue;
                foreach (var piece in List((JObject)meshes[_nodes[i].Mesh], "primitives").Cast<JObject>())
                {
                    if (((int?)piece["mode"] ?? Triangles) != Triangles) continue;
                    if (piece["extensions"]?["KHR_draco_mesh_compression"] != null) throw new GlbException("the shape is compressed. Turn off Compression in the export window and save again");
                    var has = (JObject)piece["attributes"];
                    if (has?["POSITION"] == null) continue;
                    var corners = Numbers((int)has["POSITION"]);
                    var part = new Part { First = model.Corners.Count, Corners = corners.Select(Vector).ToArray() };
                    var triangles = piece["indices"] != null ? Numbers((int)piece["indices"]).Select(one => (int)one[0]).ToArray() : Enumerable.Range(0, corners.Length).ToArray();
                    if (triangles.Any(corner => corner >= corners.Length)) throw new GlbException($"a surface of {_nodes[i].Name} uses a corner that doesn't exist");
                    part.Normals = has["NORMAL"] != null ? Numbers((int)has["NORMAL"]).Select(Vector).ToArray() : NormalsOf(part.Corners, triangles);
                    Hold(part, i, has);
                    parts.Add(part);

                    var (rest, turned) = Moved(part, world);
                    model.Corners.AddRange(rest);
                    model.Normals.AddRange(turned);
                    var picture = has["TEXCOORD_0"] != null ? Numbers((int)has["TEXCOORD_0"]).Select(one => new Vector2(one[0], 1f - one[1])).ToArray() : new Vector2[corners.Length];
                    model.PicturePlaces.AddRange(picture);
                    model.HasPicturePlaces |= has["TEXCOORD_0"] != null;
                    var paint = PaintOf((int?)piece["material"] ?? -1);
                    model.Colors.AddRange(has["COLOR_0"] != null ? Numbers((int)has["COLOR_0"]).Select(one => paint * new Vector4(one[0], one[1], one[2], one.Length > 3 ? one[3] : 1f)) : Enumerable.Repeat(paint, corners.Length));
                    // Mirroring x turns every surface inside out, so its corners go the other way round. A part that its maker mirrored is turned already.
                    if (part.Holders.Length == 1 && world[part.Holders[0]].GetDeterminant() < 0f) for (var t = 0; t + 2 < triangles.Length; t += 3) (triangles[t + 1], triangles[t + 2]) = (triangles[t + 2], triangles[t + 1]);
                    for (var t = 0; t + 2 < triangles.Length; t += 3) model.Triangles.AddRange(new[] { part.First + triangles[t], part.First + triangles[t + 2], part.First + triangles[t + 1] });
                }
            }

            return parts;
        }

        private void Hold(Part part, int node, JObject has)
        {
            var skin = _nodes[node].Skin >= 0 ? (JObject)List(_json, "skins")[_nodes[node].Skin] : null;
            if (skin == null || has["JOINTS_0"] == null || has["WEIGHTS_0"] == null)
            {
                part.Holders = new[] { node };
                part.Into = new[] { Matrix4x4.Identity };
                part.Held = Enumerable.Repeat(new[] { (0, 1f) }, part.Corners.Length).ToArray();
                return;
            }

            part.Holders = List(skin, "joints").Select(one => (int)one).ToArray();
            part.Into = skin["inverseBindMatrices"] != null ? Numbers((int)skin["inverseBindMatrices"]).Select(Matrix).ToArray() : Enumerable.Repeat(Matrix4x4.Identity, part.Holders.Length).ToArray();
            var held = Enumerable.Range(0, part.Corners.Length).Select(_ => new List<(int, float)>()).ToArray();
            for (var set = 0; has["JOINTS_" + set] != null && has["WEIGHTS_" + set] != null; set++)
            {
                var (bones, shares) = (Numbers((int)has["JOINTS_" + set]), Numbers((int)has["WEIGHTS_" + set]));
                for (var v = 0; v < held.Length; v++) for (var k = 0; k < 4; k++) if (shares[v][k] > 0f) held[v].Add(((int)bones[v][k], shares[v][k]));
            }

            part.Held = held.Select((all, v) =>
            {
                var best = all.OrderByDescending(one => one.Item2).Take(4).ToArray();
                var sum = best.Sum(one => one.Item2);
                // Blender lets a corner belong to no bone. It then stays with the first one.
                return sum <= 0f ? new[] { (0, 1f) } : best.Select(one => (one.Item1, one.Item2 / sum)).ToArray();
            }).ToArray();
        }

        /// <summary>The corners and the direction of the surface at one moment, in the game's space.</summary>
        private static (Vector3[] Corners, Vector3[] Normals) Moved(Part part, Matrix4x4[] world)
        {
            var move = part.Holders.Select((holder, i) => part.Into[i] * world[holder]).ToArray();
            var (corners, normals) = (new Vector3[part.Corners.Length], new Vector3[part.Corners.Length]);
            for (var v = 0; v < corners.Length; v++)
            {
                Vector3 place = default, normal = default;
                foreach (var (holder, share) in part.Held[v])
                {
                    place += Vector3.Transform(part.Corners[v], move[holder]) * share;
                    normal += Vector3.TransformNormal(part.Normals[v], move[holder]) * share;
                }

                corners[v] = Mirror(place);
                normals[v] = normal.LengthSquared() > 1e-12f ? Mirror(Vector3.Normalize(normal)) : Vector3.UnitY;
            }

            return (corners, normals);
        }

        private static Vector3[] NormalsOf(Vector3[] corners, int[] triangles)
        {
            var normals = new Vector3[corners.Length];
            for (var t = 0; t + 2 < triangles.Length; t += 3)
            {
                var (a, b, c) = (triangles[t], triangles[t + 1], triangles[t + 2]);
                var normal = Vector3.Cross(corners[b] - corners[a], corners[c] - corners[a]);
                normals[a] += normal;
                normals[b] += normal;
                normals[c] += normal;
            }

            return normals;
        }

        // The skeleton

        /// <summary>The bones are the things that hold a corner, and all between them. A Blockbench model without a skin has its groups instead.</summary>
        private void KeepBones(GlbModel model, Matrix4x4[] world, List<Part> parts)
        {
            var skinned = parts.SelectMany(part => part.Held.Length > 0 && (part.Holders.Length > 1 || _nodes[part.Holders[0]].Mesh < 0) ? part.Holders : Array.Empty<int>()).ToList();
            var used = new HashSet<int>(skinned.Count > 0 ? skinned : _nodes.Select((_, i) => i));
            foreach (var part in parts) used.UnionWith(part.Held.SelectMany(held => held).Select(one => part.Holders[one.Holder]).Distinct());
            var places = new Dictionary<int, int>();
            foreach (var i in _order)
            {
                if (!used.Contains(i)) continue;
                var parent = _nodes[i].Parent;
                while (parent >= 0 && !places.ContainsKey(parent)) parent = _nodes[parent].Parent;
                places[i] = model.Bones.Count;
                model.Bones.Add(new GlbBone { Name = _nodes[i].Name, Parent = parent < 0 ? -1 : places[parent], Head = Mirror(world[i].Translation) });
            }

            foreach (var part in parts) model.Held.AddRange(part.Held.Select(held => held.Select(one => (places[part.Holders[one.Holder]], one.Share)).ToArray()));
        }

        /// <summary>Empty things, or bones that hold nothing, with one of these names tell where hats and tools go. They have the same names in the game's own bodies.</summary>
        private void KeepSpots(GlbModel model, Matrix4x4[] world)
        {
            for (var i = 0; i < _nodes.Length; i++)
            {
                if (_nodes[i].Mesh >= 0) continue;
                var name = _nodes[i].Name.Split('.')[0].ToLowerInvariant();
                var spot = name switch
                {
                    "#head" or "hat" => Hangers.Head,
                    "#teeth" => Hangers.Teeth,
                    "#backpack" or "backpack" => Hangers.Back,
                    "#carriedinhands" or "tools" => Hangers.Hands,
                    _ => null
                };
                if (spot != null) model.Spots[spot] = Mirror(world[i].Translation);
            }
        }

        // The animations

        private void ReadAnimations(GlbModel model, Matrix4x4[] rest, List<Part> parts)
        {
            var number = 0;
            foreach (var animation in List(_json, "animations").Cast<JObject>())
            {
                var tracks = new List<Track>();
                var samplers = List(animation, "samplers");
                foreach (var channel in List(animation, "channels"))
                {
                    var node = (int?)channel["target"]?["node"] ?? -1;
                    var path = (string)channel["target"]?["path"];
                    if (node < 0 || path != "translation" && path != "rotation" && path != "scale") continue;
                    var sampler = (JObject)samplers[(int)channel["sampler"]];
                    var track = new Track(node, path, (string)sampler["interpolation"] ?? "LINEAR", Numbers((int)sampler["input"]).Select(one => one[0]).ToArray(), Numbers((int)sampler["output"]));
                    if (track.Times.Length > 0) tracks.Add(track);
                }

                number++;
                if (tracks.Count == 0) continue;
                // Blender starts at the first frame of its time line, which is seldom 0.
                var (start, end) = (tracks.Min(track => track.Times[0]), tracks.Max(track => track.Times[^1]));
                var count = Math.Max(1, (int)Math.Round((end - start) * FramesPerSecond) + 1);
                var clip = new GlbClip { Name = (string)animation["name"] ?? "animation " + number, Corners = new Vector3[count][], Normals = new Vector3[count][] };
                for (var frame = 0; frame < count; frame++)
                {
                    var poses = _nodes.Select(node => node.Rest).ToArray();
                    foreach (var track in tracks) track.Put(ref poses[track.Node], start + Math.Min(end - start, frame / FramesPerSecond));
                    var world = Worlds(poses);
                    var moved = parts.Select(part => Moved(part, world)).ToList();
                    clip.Corners[frame] = moved.SelectMany(one => one.Corners).ToArray();
                    clip.Normals[frame] = moved.SelectMany(one => one.Normals).ToArray();
                }

                // An animation that ends as it began shows that moment twice when it repeats.
                if (count > 2 && !clip.Corners[0].Where((corner, v) => Vector3.DistanceSquared(corner, clip.Corners[count - 1][v]) > 1e-8f).Any())
                {
                    clip.Corners = clip.Corners.Take(count - 1).ToArray();
                    clip.Normals = clip.Normals.Take(count - 1).ToArray();
                }

                model.Clips.Add(clip);
            }
        }

        private sealed class Track
        {
            internal readonly int Node;
            internal readonly float[] Times;
            private readonly string _path, _way;
            private readonly float[][] _values;

            internal Track(int node, string path, string way, float[] times, float[][] values)
            {
                (Node, _path, _way, Times, _values) = (node, path, way, times, values);
                if (values.Length < times.Length * (way == "CUBICSPLINE" ? 3 : 1)) throw new GlbException("an animation has fewer values than moments");
            }

            internal void Put(ref Pose pose, float time)
            {
                var value = At(time);
                if (_path == "translation") pose.Place = Vector(value);
                else if (_path == "scale") pose.Size = Vector(value);
                else pose.Turn = Quaternion.Normalize(new Quaternion(value[0], value[1], value[2], value[3]));
            }

            private float[] At(float time)
            {
                var next = Array.BinarySearch(Times, time);
                if (next < 0) next = ~next;
                var cubic = _way == "CUBICSPLINE";
                float[] Value(int i) => _values[cubic ? i * 3 + 1 : i];
                if (next == 0) return Value(0);
                if (next >= Times.Length) return Value(Times.Length - 1);
                if (Times[next] == time) return Value(next);
                var (from, to) = (Value(next - 1), Value(next));
                if (_way == "STEP") return from;
                var length = Times[next] - Times[next - 1];
                var t = (time - Times[next - 1]) / length;
                if (cubic)
                {
                    var (leaving, coming) = (_values[(next - 1) * 3 + 2], _values[next * 3]);
                    var (t2, t3) = (t * t, t * t * t);
                    return from.Select((a, i) => (2 * t3 - 3 * t2 + 1) * a + (t3 - 2 * t2 + t) * length * leaving[i] + (3 * t2 - 2 * t3) * to[i] + (t3 - t2) * length * coming[i]).ToArray();
                }

                if (_path != "rotation") return from.Select((a, i) => a + (to[i] - a) * t).ToArray();
                var turn = Quaternion.Slerp(new Quaternion(from[0], from[1], from[2], from[3]), new Quaternion(to[0], to[1], to[2], to[3]), t);
                return new[] { turn.X, turn.Y, turn.Z, turn.W };
            }
        }

        // The picture

        private Vector4 PaintOf(int material)
        {
            var paint = material < 0 ? null : List(_json, "materials")[material]["pbrMetallicRoughness"]?["baseColorFactor"];
            return paint == null ? Vector4.One : new Vector4((float)paint[0], (float)paint[1], (float)paint[2], (float)paint[3]);
        }

        /// <summary>A body has one picture, like the game's beavers.</summary>
        private void ReadPicture(GlbModel model)
        {
            var pictures = List(_json, "materials").Select(one => (int?)one["pbrMetallicRoughness"]?["baseColorTexture"]?["index"]).Where(one => one != null)
                .Select(one => (int?)List(_json, "textures")[one.Value]["source"]).Where(one => one != null).Select(one => one.Value).Distinct().ToList();
            if (pictures.Count == 0) return;
            if (pictures.Count > 1) throw new GlbException($"the model uses {pictures.Count} pictures. A body has one, so put them together into one picture first");
            var picture = (JObject)List(_json, "images")[pictures[0]];
            if (picture["bufferView"] != null)
            {
                var (at, length, _) = View((int)picture["bufferView"]);
                model.Picture = new byte[length];
                Array.Copy(_file, at, model.Picture, 0, length);
            }
            else if (((string)picture["uri"])?.StartsWith("data:") == true) model.Picture = Convert.FromBase64String(((string)picture["uri"]).Substring(((string)picture["uri"]).IndexOf(',') + 1));
            else throw new GlbException("the picture isn't inside the file. Export as \"glTF Binary (.glb)\", which packs it in");
            var known = model.Picture.Length > 8 && (model.Picture[0] == 0x89 && model.Picture[1] == 'P' || model.Picture[0] == 0xFF && model.Picture[1] == 0xD8);
            if (!known) throw new GlbException("the picture must be a PNG or a JPEG");
        }

        // The numbers

        private (int At, int Length, int Step) View(int index)
        {
            var view = (JObject)List(_json, "bufferViews")[index];
            var buffer = (JObject)List(_json, "buffers")[(int)view["buffer"]];
            if (buffer["uri"] != null || (int)view["buffer"] != 0) throw new GlbException("a part of the model is in another file. Export as \"glTF Binary (.glb)\", which packs everything into one");
            var (at, length) = ((int?)view["byteOffset"] ?? 0, (int)view["byteLength"]);
            if (at < 0 || length < 0 || (long)at + length > _binaryLength) throw new GlbException("the file ends too early, export or copy it again");
            return (_binaryAt + at, length, (int?)view["byteStride"] ?? 0);
        }

        private float[][] Numbers(int index)
        {
            if (_numbers.TryGetValue(index, out var known)) return known;
            var about = (JObject)List(_json, "accessors")[index];
            var width = (string)about["type"] switch { "SCALAR" => 1, "VEC2" => 2, "VEC3" => 3, "VEC4" => 4, "MAT4" => 16, var other => throw new GlbException("numbers of the kind " + other + " aren't read") };
            var (kind, count, whole) = ((int)about["componentType"], (int)about["count"], (bool?)about["normalized"] ?? false);
            var numbers = new float[count][];
            if (about["bufferView"] != null) Fill(numbers, (int)about["bufferView"], (int?)about["byteOffset"] ?? 0, kind, width, whole);
            else for (var i = 0; i < count; i++) numbers[i] = new float[width];
            if (about["sparse"] is JObject sparse)
            {
                var places = new float[(int)sparse["count"]][];
                var values = new float[places.Length][];
                Fill(places, (int)sparse["indices"]["bufferView"], (int?)sparse["indices"]["byteOffset"] ?? 0, (int)sparse["indices"]["componentType"], 1, false);
                Fill(values, (int)sparse["values"]["bufferView"], (int?)sparse["values"]["byteOffset"] ?? 0, kind, width, whole);
                for (var i = 0; i < places.Length; i++) numbers[(int)places[i][0]] = values[i];
            }

            return _numbers[index] = numbers;
        }

        private void Fill(float[][] numbers, int viewIndex, int offset, int kind, int width, bool whole)
        {
            var (start, length, step) = View(viewIndex);
            var size = kind switch { 5120 => 1, 5121 => 1, 5122 => 2, 5123 => 2, 5125 => 4, 5126 => 4, _ => throw new GlbException("the file holds a kind of number that isn't known") };
            if (step == 0) step = size * width;
            if (numbers.Length > 0 && offset + (long)step * (numbers.Length - 1) + size * width > length) throw new GlbException("the file ends too early, export or copy it again");
            for (var i = 0; i < numbers.Length; i++)
            {
                var one = numbers[i] = new float[width];
                for (var k = 0; k < width; k++)
                {
                    var at = start + offset + i * step + k * size;
                    one[k] = kind switch
                    {
                        5120 => whole ? Math.Max((sbyte)_file[at] / 127f, -1f) : (sbyte)_file[at],
                        5121 => whole ? _file[at] / 255f : _file[at],
                        5122 => whole ? Math.Max(BitConverter.ToInt16(_file, at) / 32767f, -1f) : BitConverter.ToInt16(_file, at),
                        5123 => whole ? BitConverter.ToUInt16(_file, at) / 65535f : BitConverter.ToUInt16(_file, at),
                        5125 => BitConverter.ToUInt32(_file, at),
                        _ => BitConverter.ToSingle(_file, at)
                    };
                    if (float.IsNaN(one[k]) || float.IsInfinity(one[k])) throw new GlbException("the file holds a number that is none. In Blender apply the scale of the body (Ctrl+A, Scale) and export again");
                }
            }
        }

        private static JArray List(JObject of, string name) => of[name] as JArray ?? new JArray();

        private static Vector3 Vector(float[] one) => new Vector3(one[0], one[1], one[2]);

        private static Vector3 Mirror(Vector3 one) => new Vector3(-one.X, one.Y, one.Z);

        /// <summary>A glTF matrix stands in columns, and these multiply from the left. Both together leave the numbers in their order.</summary>
        private static Matrix4x4 Matrix(float[] m) => new Matrix4x4(m[0], m[1], m[2], m[3], m[4], m[5], m[6], m[7], m[8], m[9], m[10], m[11], m[12], m[13], m[14], m[15]);

        private sealed class Node
        {
            internal string Name;
            internal Pose Rest;
            internal int Parent = -1, Mesh, Skin;
        }

        private struct Pose
        {
            internal Vector3 Place, Size;
            internal Quaternion Turn;

            internal Matrix4x4 Matrix => Matrix4x4.CreateScale(Size) * Matrix4x4.CreateFromQuaternion(Turn) * Matrix4x4.CreateTranslation(Place);

            internal static Pose Of(JObject node)
            {
                float[] Get(string name) => (node[name] as JArray)?.Select(one => (float)one).ToArray();
                var pose = new Pose { Size = Vector3.One, Turn = Quaternion.Identity };
                if (Get("matrix") is { } matrix)
                {
                    if (!Matrix4x4.Decompose(Matrix(matrix), out pose.Size, out pose.Turn, out pose.Place)) throw new GlbException($"{(string)node["name"]} is bent in a way that can't be read. In Blender apply its scale (Ctrl+A, Scale)");
                    return pose;
                }

                if (Get("translation") is { } place) pose.Place = Vector(place);
                if (Get("rotation") is { } turn) pose.Turn = Quaternion.Normalize(new Quaternion(turn[0], turn[1], turn[2], turn[3]));
                if (Get("scale") is { } size) pose.Size = Vector(size);
                return pose;
            }
        }
    }

    internal sealed class GlbException : Exception
    {
        internal GlbException(string message, Exception cause = null) : base(message, cause)
        {
        }
    }

    /// <summary>What a .glb file holds. All lists of corners have the same order.</summary>
    internal sealed class GlbModel
    {
        internal readonly List<Vector3> Corners = new List<Vector3>(), Normals = new List<Vector3>();
        internal readonly List<Vector2> PicturePlaces = new List<Vector2>();
        internal readonly List<Vector4> Colors = new List<Vector4>();
        internal readonly List<int> Triangles = new List<int>();
        internal readonly List<GlbBone> Bones = new List<GlbBone>();
        /// <summary>For each corner the bones that move it and how much.</summary>
        internal readonly List<(int Bone, float Share)[]> Held = new List<(int, float)[]>();
        internal readonly List<GlbClip> Clips = new List<GlbClip>();
        /// <summary>Where the maker of the model wants hats, backpacks and tools.</summary>
        internal readonly Dictionary<string, Vector3> Spots = new Dictionary<string, Vector3>();
        internal bool HasPicturePlaces;
        /// <summary>A whole PNG or JPEG, or null.</summary>
        internal byte[] Picture;
    }

    internal sealed class GlbBone
    {
        internal string Name;
        /// <summary>-1 for the first.</summary>
        internal int Parent;
        /// <summary>Where it turns.</summary>
        internal Vector3 Head;
    }

    /// <summary>One animation, frame by frame, 24 a second.</summary>
    internal sealed class GlbClip
    {
        internal string Name;
        internal Vector3[][] Corners, Normals;
    }
}
