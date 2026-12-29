using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Runtime.CompilerServices;
using BeaverKit;

/// <summary>The practice body stands in for the game's beaver: its own animations are read as moved corners only, and copied to other shapes.</summary>
internal static class CopyChecks
{
    private static readonly Dictionary<Joint, string> Bones = new Dictionary<Joint, string>
    {
        [Joint.Hip] = "hips", [Joint.Waist] = "chest", [Joint.Neck] = "head", [Joint.TailRoot] = "tail", [Joint.TailMiddle] = "tail.end",
        [Joint.ShoulderPlus] = "arm.R", [Joint.ElbowPlus] = "forearm.R", [Joint.WristPlus] = "hand.R", [Joint.ThighPlus] = "thigh.R", [Joint.KneePlus] = "shin.R", [Joint.AnklePlus] = "foot.R"
    };

    internal static IEnumerable<(string Name, Func<bool> Good)> All()
    {
        var model = GlbFile.Read(File.ReadAllBytes(Path.Combine(Here(), "models", "PracticeBody.glb")));
        var rest = model.Corners.ToArray();
        var points = new Vector3[Limbs.Joints];
        foreach (var (joint, bone) in Bones) points[(int)joint] = model.Bones.Single(one => one.Name == bone).Head;
        points[(int)Joint.Nose] = new Vector3(0, .455f, .17f);
        points[(int)Joint.TailEnd] = new Vector3(0, .03f, -.5f);
        points[(int)Joint.FingersPlus] = new Vector3(.2f, .22f, .11f);
        points[(int)Joint.ToesPlus] = new Vector3(.12f, .022f, .05f);
        for (var i = (int)Joint.ShoulderPlus; i <= (int)Joint.ToesPlus; i++) points[i + 8] = points[i] * new Vector3(-1, 1, 1);
        // The game has 58 animations that move everything. Three aren't enough to tell the limbs apart, so many small turns of all bones stand in for them.
        var frames = Turned(model, 240).ToArray();
        var walk = model.Clips.Single(clip => clip.Name == "walk").Corners;
        var game = Limbs.Search(rest, frames, points);
        var flat = model.Normals.Select(normal => NewBody.FlatOf(normal, Vector3.UnitX)).ToArray();
        NewBody Body(Func<Vector3, Vector3> shape) => new NewBody(rest.Select(shape).ToArray(), flat, points.Select(shape).ToArray(), NewBody.SharesOf(rest.Select(shape).ToArray(), model.Triangles, points.Select(shape).ToArray()));
        var same = Body(corner => corner);

        yield return ("copy: the limbs are found in moved corners alone", () =>
        {
            var right = Enumerable.Range(0, rest.Length).Count(v => model.Held[v].Any(held => held.Share > .15f && Bones.TryGetValue(Limbs.All[game.LimbOf[v]].From, out var bone)
                ? model.Bones[held.Bone].Name == bone : held.Share > .15f && model.Bones[held.Bone].Name.EndsWith(".L")));
            return right > .93f * rest.Length;
        });
        yield return ("copy: a leg that turns 26 degrees turns 26 degrees on another body", () =>
        {
            var fit = Limbs.Fit(game, walk[6]);
            return Math.Abs(Degrees(fit[(int)Limb.ThighPlus].Turn) - 26f) < 4f && Math.Abs(Degrees(fit[(int)Limb.ThighMinus].Turn) - 26f) < 4f && Degrees(fit[(int)Limb.Pelvis].Turn) < 2f;
        });
        yield return ("copy: on the same shape the animation stays the same", () =>
        {
            var made = new BodyCopy(game, same).Make(walk).Places;
            return made.Length == walk.Length && made.SelectMany((frame, f) => frame.Select((place, v) => Vector3.Distance(place, walk[f][v]))).Average() < .008f;
        });
        yield return ("copy: other shapes keep a foot on the ground and stay whole", () => new Func<Vector3, Vector3>[]
        {
            one => one * 1.7f, one => one * new Vector3(1.4f, .8f, 1.2f), one => one * new Vector3(.8f, 1.5f, .9f), one => one.Z < -.17f ? one with { Z = -.17f + (one.Z + .17f) * 2f } : one
        }.All(shape =>
        {
            var body = Body(shape);
            var made = new BodyCopy(game, body).Make(walk).Places;
            var low = made.Select((frame, f) => frame.Min(place => place.Y) - walk[f].Min(place => place.Y)).ToArray();
            return low.All(y => Math.Abs(y) < .04f * body.Height) && MoveScore.StretchOf(body.Rest, made, model.Triangles) < 2.6f;
        }));
        yield return ("copy: corners in the same place never come apart", () =>
        {
            var made = new BodyCopy(game, same).Make(walk).Places;
            return Enumerable.Range(0, rest.Length).GroupBy(v => rest[v]).Where(spot => spot.Count() > 1).All(spot => made.All(frame => spot.All(v => Vector3.Distance(frame[v], frame[spot.First()]) < 1e-5f)));
        });
        yield return ("copy: the game's way to write a surface", () => flat.Select((turn, v) => Vector3.Distance(Vector3.Transform(-Vector3.UnitX, turn), Vector3.Normalize(model.Normals[v]))).Max() < 1e-4f
            && Vector3.Distance(Vector3.Transform(-Vector3.UnitZ, NewBody.FlatOf(Vector3.UnitY, Vector3.UnitX)), Vector3.UnitX) < 1e-5f);
        yield return ("copy: surfaces turn with their limb", () =>
        {
            var turned = new BodyCopy(game, same).Make(walk).Turned;
            var normals = model.Clips.Single(clip => clip.Name == "walk").Normals;
            return turned.SelectMany((frame, f) => frame.Select((turn, v) => Vector3.Dot(Vector3.Transform(-Vector3.UnitX, turn), normals[f][v]))).Average() > .985f;
        });
        yield return ("copy: swimming isn't pulled to the ground", () =>
        {
            var deep = walk.Select(frame => frame.Select(place => place - new Vector3(0, .3f, 0)).ToArray()).ToArray();
            return new BodyCopy(game, same).Make(deep).Places.All(frame => frame.Min(place => place.Y) < -.25f);
        });
        foreach (var one in Makers(game, walk, model.Triangles)) yield return one;
        yield return ("copy: a missing limb doesn't matter", () =>
        {
            // No tail: all corners behind it go to the hips.
            var keep = Enumerable.Range(0, rest.Length).Where(v => game.LimbOf[v] < (int)Limb.Tail).ToArray();
            var place = keep.Select((v, i) => (v, i)).ToDictionary(one => one.v, one => one.i);
            var skin = Enumerable.Range(0, model.Triangles.Count / 3).Where(t => Enumerable.Range(0, 3).All(k => place.ContainsKey(model.Triangles[3 * t + k]))).SelectMany(t => Enumerable.Range(0, 3).Select(k => place[model.Triangles[3 * t + k]])).ToArray();
            var short_ = keep.Select(v => rest[v]).ToArray();
            var all = new BodyCopy(game, new NewBody(short_, keep.Select(v => flat[v]).ToArray(), points, NewBody.SharesOf(short_, skin, points))).Make(walk);
            var (made, turned) = (all.Places, all.Turned);
            return made.All(frame => frame.All(one => !float.IsNaN(one.X))) && turned.All(frame => frame.All(one => Math.Abs(one.Length() - 1f) < 1e-3f));
        });
    }

    /// <summary>Bodies made from files, with the practice body in the place of the game's.</summary>
    private static IEnumerable<(string, Func<bool>)> Makers(MovedBody game, Vector3[][] walk, List<int> skin)
    {
        GlbModel File_(string name) => GlbFile.Read(File.ReadAllBytes(Path.Combine(Here(), "models", name)));
        (NewBody Body, string Notes) Make(GlbModel model, string file = null) { var maker = new BodyMaker(model, game, skin, file == null ? null : BodyFile.Read(file)); var body = maker.Make(); return (body, string.Join("\n", maker.Notes)); }
        GlbModel Changed(Func<Vector3, Vector3> move)
        {
            var model = File_("PracticeBody.glb");
            for (var v = 0; v < model.Corners.Count; v++) (model.Corners[v], model.Normals[v]) = (move(model.Corners[v]), Vector3.Normalize(move(model.Normals[v]) - move(Vector3.Zero)));
            foreach (var bone in model.Bones) bone.Head = move(bone.Head);
            return model;
        }

        void Rename(GlbModel model, params string[] names) { for (var i = 0; i < names.Length; i += 2) model.Bones.Single(bone => bone.Name == names[i]).Name = names[i + 1]; }
        float Off(NewBody one, NewBody other) => one.Points.Zip(other.Points, Vector3.Distance).Max();

        var (plain, notes) = Make(File_("PracticeBody.glb"));
        yield return ("bodies: the skeleton gives the joints and the limbs", () => notes.Contains("forearm.L = forearm left") && plain.LimbOf.Distinct().Count() == Limbs.Count && plain.LimbOf.Zip(game.LimbOf, (one, other) => one == other ? 1f : 0f).Average() > .8f);
        yield return ("bodies: names of other programs are known", () =>
        {
            var other = File_("PracticeBody.glb");
            Rename(other, "hips", "mixamorig:Hips", "chest", "mixamorig:Spine", "head", "mixamorig:Head", "arm.L", "mixamorig:LeftArm", "forearm.L", "mixamorig:LeftForeArm", "hand.L", "mixamorig:LeftHand", "thigh.L", "mixamorig:LeftUpLeg", "shin.L", "mixamorig:LeftLeg", "foot.L", "mixamorig:LeftFoot",
                "arm.R", "R_upper_arm", "forearm.R", "R_lower_arm", "hand.R", "R_Paw", "thigh.R", "Leg_R", "shin.R", "Leg2_R", "foot.R", "Paw_R", "tail", "Tail1", "tail.end", "Tail2");
            return Make(other).Body.LimbOf.SequenceEqual(plain.LimbOf);
        });
        yield return ("bodies: without a skeleton the joints are guessed", () =>
        {
            var bare = File_("PracticeBody.glb");
            bare.Bones.RemoveRange(1, bare.Bones.Count - 1);
            var (body, says) = Make(bare);
            // The same body measured twice, so the guess has to give the game's joints back.
            return says.Contains("guessed") && body.Points.Zip(game.Seen, Vector3.Distance).Max() < .02f && new BodyCopy(game, body).Make(walk).Places.All(frame => frame.All(place => !float.IsNaN(place.X)));
        });
        yield return ("bodies: names that say nothing count as no skeleton", () => { var odd = File_("PracticeBody.glb"); foreach (var bone in odd.Bones) bone.Name = "x"; return Make(odd).Notes.Contains("say nothing"); });
        yield return ("bodies: one that looks backwards is turned round", () => { var (body, says) = Make(Changed(one => one * new Vector3(-1, 1, -1))); return says.Contains("backwards") && Off(body, plain) < .001f && body.LimbOf.SequenceEqual(plain.LimbOf); });
        yield return ("bodies: too large, and above the ground", () => { var (body, says) = Make(Changed(one => one * 20f + new Vector3(0, 7, 0))); return says.Contains("tiles high") && Math.Abs(body.Height - BodyMaker.AdultHeight) < .001f && Math.Abs(body.Rest.Min(one => one.Y)) < .03f; });
        yield return ("bodies: a joint that the modder put right, on both sides", () =>
        {
            var elbow = new Vector3(.14f, .31f, .03f);
            var body = Make(File_("PracticeBody.glb"), "{ 'joints': { 'Elbow': [0.14, 0.31, 0.03] } }").Body;
            return body.Points[(int)Joint.ElbowPlus] == elbow && body.Points[(int)Joint.ElbowMinus] == elbow * new Vector3(-1, 1, 1);
        });
        yield return ("bodies: boxes without knees and elbows move and stay boxes", () =>
        {
            var boxes = File_("boxes.glb");
            var body = Make(boxes).Body;
            var made = new BodyCopy(game, body).Make(walk).Places;
            return made.All(frame => Enumerable.Range(0, boxes.Triangles.Count / 3).All(t => Math.Abs(Vector3.Distance(frame[boxes.Triangles[3 * t]], frame[boxes.Triangles[3 * t + 1]]) - Vector3.Distance(body.Rest[boxes.Triangles[3 * t]], body.Rest[boxes.Triangles[3 * t + 1]])) < 1e-4f))
                && made.All(frame => Math.Abs(frame.Min(place => place.Y)) < .05f);
        });
        // More than a beaver has.
        GlbModel With(params (string Bone, string On, Vector3 Head, Vector3 Tip)[] parts)
        {
            var model = File_("PracticeBody.glb");
            foreach (var (name, on, head, tip) in parts)
            {
                model.Bones.Add(new GlbBone { Name = name, Parent = model.Bones.FindIndex(bone => bone.Name == on), Head = head });
                var first = model.Corners.Count;
                var side = Vector3.Normalize(Vector3.Cross(tip - head, new Vector3(.1f, 1, .2f))) * .02f;
                foreach (var place in new[] { head - side, head + side, tip - side, tip + side })
                {
                    model.Corners.Add(place); model.Normals.Add(Vector3.UnitY); model.PicturePlaces.Add(default); model.Colors.Add(Vector4.One); model.Held.Add(new[] { (model.Bones.Count - 1, 1f) });
                }

                model.Triangles.AddRange(new[] { first, first + 1, first + 2, first + 2, first + 1, first + 3 });
            }

            return model;
        }

        Vector3[][] Play(NewBody body, string clip, out Copied made) { made = new BodyCopy(game, body).Make(walk); ExtraParts.Move(body, clip, true, made); return made.Places; }
        var own = plain.Rest.Length;
        var wings = With(("wing.R", "chest", new Vector3(.08f, .36f, -.06f), new Vector3(.3f, .42f, -.08f)), ("wing.R.2", "wing.R", new Vector3(.3f, .42f, -.08f), new Vector3(.55f, .4f, -.1f)),
            ("wing.L", "chest", new Vector3(-.08f, .36f, -.06f), new Vector3(-.3f, .42f, -.08f)), ("wing.L.2", "wing.L", new Vector3(-.3f, .42f, -.08f), new Vector3(-.55f, .4f, -.1f)));
        yield return ("parts: wings leave the body as it is", () =>
        {
            var (body, says) = Make(wings);
            var (with, without) = (Play(body, "walk", out var made), new BodyCopy(game, plain).Make(walk).Places);
            return says.Contains("wing.R: an extra part on the chest, moves as Flap") && Off(body, plain) < .001f && with.Zip(without, (one, other) => other.Select((place, v) => Vector3.Distance(place, one[v])).Max()).Max() < 1e-4f
                && made.Turned.All(frame => frame.All(turn => Math.Abs(turn.Length() - 1f) < 1e-3f));
        });
        yield return ("parts: wings beat in the air on both sides alike, and are folded while walking", () =>
        {
            var body = Make(wings).Body;
            float Wide(Vector3[] frame) => frame[own + 6].X - frame[own + 14].X;
            var (air, ground) = (Play(body, "jumping", out _), Play(body, "walk", out _));
            var up = air.Select(frame => frame[own + 6].Y).ToArray();
            return up.Max() - up.Min() > .1f && air.Average(Wide) > .8f && ground.Average(Wide) < .6f && air.Average(frame => Math.Abs(frame[own + 6].Y - frame[own + 14].Y)) < .06f;
        });
        yield return ("parts: a second tail swings, and its end meets its beginning", () =>
        {
            var (body, says) = Make(With(("tail.b", "hips", new Vector3(.03f, .14f, -.2f), new Vector3(.08f, .2f, -.5f))));
            var places = Play(body, "walk", out _);
            var steps = places.Select((frame, f) => Vector3.Distance(frame[own + 2], places[(f + 1) % places.Length][own + 2])).ToArray();
            return says.Contains("tail.b: an extra part on the pelvis, moves as Sway") && steps.Max() > .001f && steps[steps.Length - 1] < 1.6f * steps.Take(steps.Length - 1).Max() && Vector3.Distance(places[0][own + 2], new Vector3(.08f, .2f, -.5f)) < .15f;
        });
        yield return ("parts: what hangs points down", () =>
        {
            var body = Make(With(("bell", "chest", new Vector3(0, .36f, .1f), new Vector3(0, .36f, .3f))), "{ 'Parts': { 'bell': 'hang' } }").Body;
            return Play(body, "walk", out _).All(frame => frame[own + 2].Y < frame[own].Y - .1f);
        });
        yield return ("parts: two more legs step with the leg of the other side", () =>
        {
            var (body, says) = Make(With(("leg.front.R", "hips", new Vector3(.1f, .16f, .06f), new Vector3(.12f, .02f, .06f)), ("leg.front.L", "hips", new Vector3(-.1f, .16f, .06f), new Vector3(-.12f, .02f, .06f))));
            var places = Play(body, "walk", out var made);
            var turned = made.Turns.Select(frame => Vector3.Transform(new Vector3(.02f, -.14f, 0), frame[(int)Limb.ThighMinus]).Z).ToArray();
            return says.Contains("leg.front.R: an extra part on the pelvis, moves as Step") && Off(body, plain) < .001f && places.Select((frame, f) => Math.Abs(frame[own + 2].Z - frame[own].Z - turned[f])).Max() < .01f;
        });
        yield return ("parts: a bone can be named in the text file", () =>
        {
            var odd = File_("PracticeBody.glb");
            Rename(odd, "head", "Bone.003");
            return Make(odd, "{ 'Parts': { 'bone.003': 'Head' } }").Body.LimbOf.SequenceEqual(plain.LimbOf);
        });
        foreach (var (file, word) in new[] { ("{ 'Jionts': {} }", "Jionts"), ("{ 'Joints': { 'Elbo': [0,0,0] } }", "Shoulder"), ("{ 'Joints': { 'Elbow': [0,0] } }", "three numbers"), ("{ 'Parts': { 'nothing': 'sway' } }", "only hips"), ("{ 'Parts': { 'tail': 'wiggle' } }", "Sway"), ("{ 'Height': 9 }", "between"), ("{ oh", "can't be read"), ("{ 'Hat': { 'Size': 0 } }", "Size") })
            yield return ($"parts: a wrong text file gets a clear word, {file}", () => { try { Make(File_("PracticeBody.glb"), file); return false; } catch (GlbException error) { return error.Message.Contains(word); } });
        yield return ("parts: a height that the modder wants", () => Math.Abs(Make(File_("PracticeBody.glb"), "{ 'Height': 0.4 }").Body.Height - .4f) < .002f);
        yield return ("kits: smaller, with a bigger head and a shorter tail, and on the ground", () =>
        {
            var kit = plain.AsKit();
            float Part(NewBody body, Limb limb) { var z = body.Rest.Where((_, v) => body.LimbOf[v] == (int)limb).ToArray(); return z.Max(one => one.Z) - z.Min(one => one.Z); }
            var made = new BodyCopy(game, kit).Make(walk).Places;
            return kit.Height / plain.Height is > .6f and < .68f && Part(kit, Limb.Head) / Part(plain, Limb.Head) > .68f && Part(kit, Limb.Paddle) / Part(plain, Limb.Paddle) < .5f && made.All(frame => Math.Abs(frame.Min(place => place.Y)) < .03f);
        });

        // Hats and tools.
        (Vector3 Place, Quaternion Turn, float Size)[] Hung(NewBody body, string part, Vector3 at, string file = null)
        {
            var (motion, copy) = (new GameMotion(game, walk), new BodyCopy(game, body).Make(walk));
            var hangers = new Hangers(game, body, file == null ? new BodyFile() : BodyFile.Read(file));
            var limb = (int)(part == Hangers.Back ? Limb.Chest : Limb.Head);
            return walk.Select((_, f) => hangers.Where(part, Vector3.Transform(at, motion.Fits[f][limb].Turn) + motion.Fits[f][limb].Shift, motion.Fits[f][limb].Turn, motion.Fits[f], copy.Joints[f], copy.Turns[f])).ToArray();
        }

        var hatAt = new Vector3(0, .53f, .07f);
        yield return ("hats: on the same body they stay where the game has them", () => { var motion = new GameMotion(game, walk); return Hung(plain, Hangers.Head, hatAt).Select((one, f) => Vector3.Distance(one.Place, Vector3.Transform(hatAt, motion.Fits[f][2].Turn) + motion.Fits[f][2].Shift)).Max() < .03f; });
        yield return ("hats: on a head twice as large they sit on top and are twice as large", () =>
        {
            var neck = plain.Points[(int)Joint.Neck];
            var big = Make(Changed2("head", neck, 2f)).Body;
            var head = big.Rest.Where((_, v) => big.LimbOf[v] == (int)Limb.Head).Max(one => one.Y);
            var hat = Hung(big, Hangers.Head, hatAt);
            return hat.All(one => Math.Abs(one.Size - 2f) < .35f) && hat.All(one => one.Place.Y > head - .08f && one.Place.Y < head + .12f);
        });
        yield return ("hats: they go where the model has an empty thing for them", () =>
        {
            var model = File_("PracticeBody.glb");
            model.Spots[Hangers.Head] = new Vector3(0, .6f, .1f);
            var body = Make(model).Body;
            var copy = new BodyCopy(game, body).Make(walk);
            return Vector3.Distance(body.Spots[Hangers.Head], new Vector3(0, .6f, .1f)) < .03f && Hung(body, Hangers.Head, hatAt).Select((one, f) => Vector3.Distance(one.Place, copy.Joints[f][2] + Vector3.Transform(body.Spots[Hangers.Head] - body.Points[(int)Joint.Neck], copy.Turns[f][2]))).Max() < 1e-4f;
        });
        yield return ("hats: the text file moves them", () => Hung(plain, Hangers.Head, hatAt, "{ 'Hat': { 'Position': [0, 0.1, 0], 'Size': 1.5 } }").Zip(Hung(plain, Hangers.Head, hatAt), (one, other) => Math.Abs(Vector3.Distance(one.Place, other.Place) - .1f) < 1e-4f && Math.Abs(one.Size / other.Size - 1.5f) < 1e-4f).All(good => good));
        yield return ("tools: between the hands, also with long arms", () =>
        {
            var body = Make(Changed(one => Math.Abs(one.X) > .1f && one.Y > .15f ? one with { X = one.X * 1.6f } : one)).Body;
            var (motion, copy) = (new GameMotion(game, walk), new BodyCopy(game, body).Make(walk));
            var hangers = new Hangers(game, body, new BodyFile());
            return walk.Select((_, f) =>
            {
                var place = hangers.Where(Hangers.Hands, new Vector3(0, .22f, .1f), Quaternion.Identity, motion.Fits[f], copy.Joints[f], copy.Turns[f]).Place;
                var hands = copy.Joints[f][(int)Limb.HandPlus] + copy.Joints[f][(int)Limb.HandMinus];
                return Math.Abs(place.X - hands.X / 2f) < .06f && Math.Abs(place.Y - hands.Y / 2f) < .1f;
            }).All(good => good);
        });
        GlbModel Changed2(string bone, Vector3 around, float size)
        {
            var model = File_("PracticeBody.glb");
            var own_ = model.Bones.FindIndex(one => one.Name == bone);
            for (var v = 0; v < model.Corners.Count; v++) model.Corners[v] += (size - 1f) * model.Held[v].Where(held => held.Bone == own_).Sum(held => held.Share) * (model.Corners[v] - around);
            return model;
        }

        // As the mod does it, from the pictures of the game's clips to those of ours.
        ushort[] Clip(Vector3[][] frames) => Halves.Pictures(plain.Rest, frames, frames.Select(frame => frame.Select(_ => Quaternion.Identity).ToArray()).ToArray()).Offsets;
        var practice = File_("PracticeBody.glb");
        for (var v = 0; v < plain.Rest.Length; v++) if (plain.Rest[v] != practice.Corners[v]) practice.Corners[v] = plain.Rest[v];
        var read = new Lazy<GameRead>(() => new GameRead(practice.Corners.ToArray(), skin.ToArray(), new Dictionary<string, ushort[]> { ["BeaverAdult_A-pose"] = Clip(new[] { plain.Rest }), ["BeaverAdult_idle"] = Clip(Turned(practice, 240).ToArray()), ["BeaverAdult_walk"] = Clip(walk), ["BeaverAdult_walk_log"] = Clip(walk) }, "BeaverAdult"));
        byte[] Bytes(string name) => File.ReadAllBytes(Path.Combine(Here(), "models", name));
        yield return ("whole: a file becomes a body with all animations", () =>
        {
            var body = new ModelBody(Bytes("boxes.glb"), null, read.Value, false);
            var move = body.Make("BeaverAdult_walk_log", true);
            return body.Names.Contains("BeaverAdult_walk_log") && move.Frames == walk.Length && move.Offsets.Length == move.Frames * body.Body.Rest.Length * 4 && move.Joints.Length == move.Frames && move.Offsets.All(half => !float.IsNaN(Halves.ToFloat(half)));
        });
        yield return ("whole: a pose that was bent out of a game's animation is copied like that one", () =>
        {
            var body = new ModelBody(Bytes("boxes.glb"), null, read.Value, false);
            const string pose = "BeaverAdult_BeaverKitMy.Sleepy.walk";
            BentClips.Add(pose, "BeaverAdult_walk", walk.SelectMany(frame => frame.Select((place, v) => place - plain.Rest[v])).ToArray());
            try
            {
                var (bent, stock) = (body.Make(pose, true), body.Make("BeaverAdult_walk", true));
                var far = bent.Offsets.Zip(stock.Offsets, (one, other) => Math.Abs(Halves.ToFloat(one) - Halves.ToFloat(other))).Max();
                return far < .002f && body.Game.Motions.ContainsKey(pose) && BentClips.StockOf(pose) == "BeaverAdult_walk" && BentClips.StockOf("BeaverAdult_run") == "BeaverAdult_run";
            }
            finally
            {
                BentClips.Remove(pose);
            }
        });
        yield return ("guide: its text file is good, and it names every word, joint and part", () =>
        {
            var guide = File.ReadAllText(Path.Combine(Here(), "..", "docs", "MODELS.md"));
            var file = BodyFile.Read(guide.Split("```json")[1].Split("```")[0]);
            var words = new[] { "Turned", "Height", "Joints", "Parts", "Hat", "Backpack", "Hands", "Chance" }.Concat(Enum.GetNames(typeof(Joint)).Where(name => !name.EndsWith("Minus")).Select(name => name.Replace("Plus", "")))
                .Concat(Enum.GetNames(typeof(PartMove)).Where(name => name != "Step")).ToList();
            var missing = words.Where(word => !guide.Contains("`" + word + "`")).ToList();
            if (missing.Count > 0) throw new Exception("not in the guide: " + string.Join(", ", missing));
            return file.Joints.Count == 2 && file.Limbs.Count == 1 && file.Moves.Count == 2 && file.Chance == .25f;
        });
        yield return ("whole: the file's own animations come first, all others are copied", () =>
        {
            var body = new ModelBody(Bytes("PracticeBody.glb"), null, read.Value, false);
            var name = ClipNames.Best("BeaverAdult_walk", body.Names);
            var move = body.Make(name, true);
            var frames = Halves.Places(move.Offsets, body.Body.Rest);
            return name == "Own_walk" && body.IsOwn(name) && ClipNames.Best("BeaverAdult_walk_log", body.Names) == "BeaverAdult_walk_log" && frames.Zip(walk, (one, other) => one.Zip(other, Vector3.Distance).Max()).Max() < .03f
                && move.Joints.Select((joints, f) => Vector3.Distance(joints[(int)Limb.Head], new BodyCopy(game, plain).Make(walk).Joints[f][(int)Limb.Head])).Max() < .05f;
        });
        yield return ("whole: names of animations that people write are known", () => new[] { ("Walk", "walk"), ("Otter_walk", "walk"), ("Sleep", "sleeping"), ("sit", "sitting"), ("Dance", "dancing"), ("swim", "swimming"), ("Walk log", "walk_log"), ("running", "run"), ("wag", "wag"), ("Otter_wag", "Otter_wag") }
            .All(one => ModelBody.KnownAs(one.Item1, "BeaverAdult_walk", "BeaverAdult_walk_log", "BeaverAdult_sleeping", "BeaverAdult_sitting", "BeaverAdult_dancing", "BeaverAdult_swimming", "BeaverAdult_run") == one.Item2));
        yield return ("whole: two mods with a model of the same name keep their own", () =>
        {
            var root = Path.Combine(Path.GetTempPath(), "mods-" + Guid.NewGuid());
            var mods = new[] { "A", "B", "C" }.Select(id => new ModFolder("Mod." + id, "Mod " + id, Path.Combine(root, id))).ToList();
            foreach (var mod in mods) Directory.CreateDirectory(Path.Combine(mod.Folder, "BeaverModels"));
            try
            {
                const string otter = "BeaverModels/Otter.glb";
                foreach (var mod in mods.Take(2)) File.WriteAllText(Path.Combine(mod.Folder, otter), "");
                string At(int mod) => Path.GetFullPath(Path.Combine(mods[mod].Folder, otter));
                return GlbBodies.FilesOf(mods, GlbBodies.Of("Mod.A", otter)).SequenceEqual(new[] { At(0) }) && GlbBodies.FilesOf(mods, GlbBodies.Of("Mod.B", otter)).SequenceEqual(new[] { At(1) })
                    && GlbBodies.FilesOf(mods, otter).SequenceEqual(new[] { At(0), At(1) }) && !GlbBodies.FilesOf(mods, GlbBodies.Of("Mod.C", otter)).Any()
                    && GlbBodies.Of(mods, new[] { "Mod A" }, otter) == GlbBodies.Of("Mod.A", otter) && GlbBodies.Of(mods, new[] { "Mod C" }, otter) == otter && GlbBodies.Of(mods, new[] { "Mod A" }, "../B/" + otter) == "../B/" + otter
                    && !GlbBodies.FilesOf(mods, "../A/" + otter).Any() && !GlbBodies.FilesOf(mods, "Mod.B|../A/" + otter).Any() && !GlbBodies.FilesOf(mods, null).Any();
            }
            finally
            {
                Directory.Delete(root, true);
            }
        });
        yield return ("whole: models are found in their folder, kits with and without a file of their own", () =>
        {
            var folder = Path.Combine(Path.GetTempPath(), "models-" + Guid.NewGuid());
            Directory.CreateDirectory(Path.Combine(folder, "BeaverModels"));
            try
            {
                foreach (var file in new[] { "Otter.glb", "Mole.glb", "Mole.kit.glb", "Mole.body.json", "notes.txt" }) File.WriteAllText(Path.Combine(folder, "BeaverModels", file), "");
                return GlbBodies.In(folder).SequenceEqual(new[] { ("Mole", "BeaverModels/Mole.glb", "BeaverModels/Mole.kit.glb"), ("Otter", "BeaverModels/Otter.glb", "BeaverModels/Otter.glb") });
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        });
        yield return ("whole: a kit out of the adults' file", () => { var body = new ModelBody(Bytes("PracticeBody.glb"), null, read.Value, true); return body.Names.All(name => !body.IsOwn(name)) && body.Body.Height < .4f && body.Make("BeaverAdult_walk", true).Frames == walk.Length; });
        yield return ("moves: an animation of another mod isn't saved, the game's own are", () => AddedMoves.IsStock("Dancing") && AddedMoves.IsStock(AddedMoves.Standing) && AddedMoves.Saved("Dancing") == "Dancing" && !AddedMoves.IsStock("Juggling") && AddedMoves.Saved("Juggling") == "Juggling");
        yield return ("pictures: numbers of 16 bits are the same as .NET's", () => Enumerable.Range(0, 65536).All(i => { var (ours, theirs) = (Halves.ToFloat((ushort)i), (float)BitConverter.UInt16BitsToHalf((ushort)i)); return float.IsNaN(theirs) || float.IsInfinity(theirs) || ours == theirs && Halves.FromFloat(ours) == i; })
            && Enumerable.Range(0, 100000).All(i => { var number = (float)(Math.Sin(i * 12.9898) * Math.Pow(10, i % 9 - 5)); return Halves.FromFloat(number) == BitConverter.HalfToUInt16Bits((Half)number); }));
        yield return ("pictures: a clip comes back from them as it went in", () =>
        {
            var made = new BodyCopy(game, plain).Make(walk);
            var (offsets, rotations) = Halves.Pictures(plain.Rest, made.Places, made.Turned);
            var back = Halves.Places(offsets, plain.Rest);
            return rotations.Length == offsets.Length && back.Length == walk.Length && back.Zip(made.Places, (one, other) => one.Zip(other, Vector3.Distance).Max()).Max() < 5e-4f;
        });
        yield return ("bodies: a flat thing gets a clear word", () => { try { var flat = File_("boxes.glb"); for (var v = 0; v < flat.Corners.Count; v++) flat.Corners[v] *= new Vector3(1, 0, 1); Make(flat); return false; } catch (GlbException error) { return error.Message.Contains("flat"); } });
    }

    internal static IEnumerable<Vector3[]> Turned(GlbModel model, int count)
    {
        var chance = new Random(7);
        for (var f = 0; f < count; f++)
        {
            var (turns, heads) = (new Quaternion[model.Bones.Count], new Vector3[model.Bones.Count]);
            for (var i = 0; i < turns.Length; i++)
            {
                var bone = model.Bones[i];
                var own = Quaternion.CreateFromYawPitchRoll(Some(), Some(), Some());
                turns[i] = bone.Parent < 0 ? own : turns[bone.Parent] * own;
                heads[i] = bone.Parent < 0 ? bone.Head : heads[bone.Parent] + Vector3.Transform(bone.Head - model.Bones[bone.Parent].Head, turns[bone.Parent]);
            }

            yield return model.Corners.Select((corner, v) => model.Held[v].Aggregate(Vector3.Zero, (sum, held) => sum + held.Share * (heads[held.Bone] + Vector3.Transform(corner - model.Bones[held.Bone].Head, turns[held.Bone])))).ToArray();
        }

        float Some() => ((float)chance.NextDouble() - .5f) * 1.1f;
    }

    internal static float Degrees(Quaternion turn) => 2f * MathF.Acos(Math.Clamp(Math.Abs(turn.W), 0f, 1f)) * 180f / MathF.PI;

    internal static string Here([CallerFilePath] string here = null) => Path.GetDirectoryName(here);
}
