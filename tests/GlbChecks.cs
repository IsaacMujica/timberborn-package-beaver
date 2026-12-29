using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Text;
using BeaverKit;
using Newtonsoft.Json.Linq;

/// <summary>Models that modders save. PracticeBody.glb is ours, saved by Blender; boxes.glb is saved with the exporter that Blockbench uses.</summary>
internal static class GlbChecks
{
    private static byte[] File_(string name, [CallerFilePath] string here = null) => File.ReadAllBytes(Path.Combine(Path.GetDirectoryName(here), "models", name));

    internal static IEnumerable<(string Name, Func<bool> Good)> All()
    {
        var body = GlbFile.Read(File_("PracticeBody.glb"));
        var boxes = GlbFile.Read(File_("boxes.glb"));
        yield return (".glb: the practice body has all its parts", () => body.Bones.Count == 17 && body.Clips.Select(clip => clip.Name).OrderBy(name => name).SequenceEqual(new[] { "idle", "walk", "wave" }) && body.Picture?[1] == 'P' && body.HasPicturePlaces);
        yield return (".glb: an animation that ends as it began repeats without a stop", () => body.Clips.Single(clip => clip.Name == "walk").Corners.Length == 24);
        yield return (".glb: it looks along z, stands on the ground and its left is at minus x", () =>
        {
            Vector3 At(string name) => body.Bones.Single(bone => bone.Name == name).Head;
            return At("head").Z > At("tail").Z && At("hand.L").X < 0 && At("hand.R").X > 0 && Math.Abs(body.Corners.Min(corner => corner.Y)) < .01f && body.Corners.Max(corner => corner.Y) is > .45f and < .55f;
        });
        yield return (".glb: surfaces face outwards", () => Outwards(body) > .98f && Outwards(boxes) > .98f);
        yield return (".glb: every corner is held whole, by at most four bones", () => body.Held.Concat(boxes.Held).All(held => held.Length is > 0 and <= 4 && Math.Abs(held.Sum(one => one.Share) - 1f) < 1e-4f) && body.Held.Count == body.Corners.Count);
        yield return (".glb: groups of boxes without a skeleton become limbs", () =>
        {
            var tail = boxes.Bones.Single(bone => bone.Name == "tail");
            return boxes.Bones[tail.Parent].Name == "body" && boxes.Clips.Single().Corners.Length == 24 && boxes.Picture == null && boxes.Colors[0] != Vector4.One;
        });
        yield return (".glb: only the leg swings when only the leg is animated", () =>
        {
            var clip = boxes.Clips.Single().Corners;
            var leg = boxes.Bones.FindIndex(bone => bone.Name == "left_leg");
            bool Leg(int v) => boxes.Held[v][0].Bone == leg || boxes.Bones[boxes.Held[v][0].Bone].Parent == leg;
            return Enumerable.Range(0, boxes.Corners.Count).All(v => Leg(v) || Vector3.Distance(clip[0][v], clip[6][v]) < 1e-5f) && Enumerable.Range(0, boxes.Corners.Count).Any(v => Leg(v) && Vector3.Distance(clip[0][v], clip[6][v]) > .02f);
        });

        foreach (var (name, file, says) in new (string, Func<byte[]>, string)[]
        {
            ("another kind of file", () => Encoding.UTF8.GetBytes("this is only a line of text"), "no .glb file"),
            ("half a file", () => File_("PracticeBody.glb").Take(20000).ToArray(), "ends too early"),
            ("a compressed shape", () => Changed(json => json["extensionsRequired"] = new JArray("KHR_draco_mesh_compression")), "Compression"),
            ("no shape", () => Changed(json => { foreach (var node in json["nodes"]) ((JObject)node).Remove("mesh"); }), "no shape"),
            ("two pictures", () => Changed(json => { json["materials"] = new JArray(json["materials"][0], json["materials"][0].DeepClone()); json["materials"][1]["pbrMetallicRoughness"]["baseColorTexture"]["index"] = 1; json["textures"] = new JArray(new JObject { ["source"] = 0 }, new JObject { ["source"] = 1 }); }), "2 pictures"),
            ("a picture beside the file", () => Changed(json => json["images"] = new JArray(new JObject { ["uri"] = "fur.png" })), "isn't inside"),
            ("numbers that point behind the end", () => Changed(json => json["bufferViews"][0]["byteLength"] = 99999999), "ends too early"),
            ("a part that hangs on itself", () => Changed(json => json["nodes"][(int)json["scenes"][0]["nodes"][0]]["children"] = new JArray(json["scenes"][0]["nodes"][0])), "circle"),
            ("a wrong number of a part", () => Changed(json => json["meshes"][0]["primitives"][0]["indices"] = 999), "can't be read")
        }) yield return (".glb: a clear word about " + name, () => { try { GlbFile.Read(file()); return false; } catch (GlbException error) { return error.Message.Contains(says); } });
    }

    private static float Outwards(GlbModel model)
    {
        var good = 0;
        for (var t = 0; t < model.Triangles.Count; t += 3)
        {
            var (a, b, c) = (model.Triangles[t], model.Triangles[t + 1], model.Triangles[t + 2]);
            if (Vector3.Dot(Vector3.Cross(model.Corners[b] - model.Corners[a], model.Corners[c] - model.Corners[a]), model.Normals[a] + model.Normals[b] + model.Normals[c]) > 0) good++;
        }

        return good * 3f / model.Triangles.Count;
    }

    /// <summary>The practice body with its description changed.</summary>
    internal static byte[] Changed(Action<JObject> change)
    {
        var file = File_("PracticeBody.glb");
        var length = BitConverter.ToInt32(file, 12);
        var json = JObject.Parse(Encoding.UTF8.GetString(file, 20, length));
        change(json);
        var text = json.ToString();
        var bytes = Encoding.UTF8.GetBytes(text + new string(' ', (4 - Encoding.UTF8.GetByteCount(text) % 4) % 4));
        return file.Take(12).Concat(BitConverter.GetBytes(bytes.Length)).Concat(file.Skip(16).Take(4)).Concat(bytes).Concat(file.Skip(20 + length)).ToArray();
    }
}
