using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text.RegularExpressions;

namespace BeaverKit
{
    /// <summary>
    /// Makes a body that the game's animations can move out of a modder's model. Joints and limbs come from the skeleton when the model has one, by the names and
    /// the places of its bones, and are guessed otherwise. What was done and what looks odd goes to the notes, for the modder to read.
    /// </summary>
    internal sealed class BodyMaker
    {
        /// <summary>As high as the game's adults. A model of another size than a beaver is made this high.</summary>
        internal const float AdultHeight = .53f;
        private const float Lowest = .25f, Highest = 1.2f;

        private static readonly (Regex Name, Limb Limb)[] Names = new[]
        {
            ("tail", Limb.Tail), ("fore ?arm|lower ?arm|elbow", Limb.ForearmPlus), ("hand|wrist|finger|thumb|front ?paw", Limb.HandPlus), ("shoulder|clavicle|collar", Limb.Chest), ("arm|front ?leg", Limb.ArmPlus),
            ("foot|feet|ankle|toe|heel|paw", Limb.FootPlus), ("shin|calf|lower ?leg|knee", Limb.ShinPlus), ("thigh|up(per)? ?leg|leg", Limb.ThighPlus),
            ("neck|head|skull|nose|snout|jaw|mouth|teeth|tooth|ear|eye", Limb.Head), ("chest|spine|torso|rib|breast|upper ?body", Limb.Chest), ("hip|pelvis|root|body|base|waist|belly", Limb.Pelvis)
        }.Select(one => (new Regex(one.Item1), one.Item2)).ToArray();

        private static readonly (Regex Name, PartMove Move)[] Extra = new[]
        {
            ("wing", PartMove.Flap), ("antenna|feeler|whisker|hair|mane|fin|crest|plume|feather", PartMove.Sway), ("scarf|ribbon|cape|cloak|tentacle|rope|chain|tassel|braid|trunk", PartMove.Hang)
        }.Select(one => (new Regex($@"\b({one.Item1})s?\b"), one.Item2)).ToArray();

        internal readonly List<string> Notes = new List<string>();
        private readonly GlbModel _model;
        private readonly BodyMeasures _gameSize;
        private readonly Vector3[] _gamePoints;
        private readonly float _gameHeight;
        private Vector3[] _rest, _heads;
        private Limb[] _limbOf;
        private readonly BodyFile _file;
        // For each bone the bone where its extra part begins, or -1, and how that part moves.
        private int[] _partOf;
        private readonly Dictionary<int, PartMove> _moves = new Dictionary<int, PartMove>();
        // The limbs of bones by their own names, before what isn't the beaver's was taken out.
        private Limb[] _likeOf;

        /// <summary>`file` is what the modder has put right, or null.</summary>
        internal BodyMaker(GlbModel model, MovedBody game, IReadOnlyList<int> gameTriangles, BodyFile file = null)
        {
            _model = model;
            _file = file ?? new BodyFile();
            _gameSize = new BodyMeasures(game.Rest, gameTriangles);
            _gamePoints = game.Seen;
            _gameHeight = game.Height;
        }

        /// <summary>From the file's space to the space of the made body, for the file's own animations and extra parts.</summary>
        internal Func<Vector3, Vector3> Place { get; private set; }

        internal Func<Vector3, Vector3> Direction { get; private set; }

        internal NewBody Make()
        {
            var corrected = _file.Joints;
            foreach (var name in _file.Limbs.Keys.Concat(_file.Moves.Keys)) if (!_model.Bones.Any(bone => string.Equals(bone.Name, name, StringComparison.OrdinalIgnoreCase)))
                throw new GlbException($"its .body.json names the part \"{name}\", but the model has only {string.Join(", ", _model.Bones.Select(bone => bone.Name))}");
            _partOf = Enumerable.Repeat(-1, _model.Bones.Count).ToArray();
            var hasBones = _model.Bones.Count > 1 && ReadBones();
            Settle(_file.Turned, hasBones);
            if (hasBones) FindMoreLimbs();
            var extras = hasBones ? ExtrasOf() : new List<ExtraPart>();
            Vector3[] guess = null;
            try
            {
                guess = Guess(extras);
            }
            catch (GlbException error) when (hasBones || !_file.Copy)
            {
                // The skeleton says enough, or nothing is copied anyway. The trunk is then taken to stand like the game's.
                Notes.Add("the shape couldn't be measured, only the skeleton counts: " + error.Message);
                guess = _gamePoints.Select(point => point * (Limbs.HeightOf(_rest) / _gameHeight)).ToArray();
            }

            var points = guess.ToArray();
            if (hasBones) FromBones(points);
            foreach (var (joint, place) in corrected) Correct(points, guess, joint, place);
            var shares = hasBones ? SharesOfBones() : !_file.Copy ? InOnePiece() : NewBody.SharesOf(_rest, _model.Triangles, points);
            Notes.Add(hasBones ? "limbs from the skeleton: " + string.Join(", ", _model.Bones.Select((bone, i) => $"{bone.Name} = {Say(_limbOf[i])}")) : _file.Copy ? "no skeleton in the file, so the joints are guessed" : "only its own animations play");

            // The trunk's stance is measured the same way in both bodies; the pivots of a skeleton may sit anywhere in it.
            var stance = points.ToArray();
            foreach (var joint in new[] { Joint.Hip, Joint.Waist, Joint.Neck, Joint.Nose }) if (!corrected.ContainsKey(joint)) stance[(int)joint] = guess[(int)joint];
            var flat = _model.Normals.Zip(TangentsOf(), (normal, tangent) => NewBody.FlatOf(Direction(normal), tangent)).ToArray();
            foreach (var part in extras) Notes.Add($"{part.Name}: an extra part on the {Say(part.On)}, moves as {part.Move}");
            return new NewBody(_rest, flat, points, shares, stance, extras) { Spots = _model.Spots.ToDictionary(spot => spot.Key, spot => Place(spot.Value)) };
        }

        private Vector3[] Guess(List<ExtraPart> extras)
        {
            try
            {
                return Measured(extras).Guess(_gameSize, _gamePoints);
            }
            catch (GlbException) when (extras.Count > 0)
            {
                // Wings that hold much of the back leave a hole in it, so then all of the body is measured.
                return new BodyMeasures(_rest, _model.Triangles).Guess(_gameSize, _gamePoints);
            }
        }

        /// <summary>The body without its wings and other parts, which would look like arms or a wide belly.</summary>
        private BodyMeasures Measured(List<ExtraPart> extras)
        {
            // Blender gives a little of every bone to corners far from it, so only what the part really holds counts.
            var apart = new HashSet<int>(extras.SelectMany(part => part.Held.Where(one => one.Value.Sum(held => held.Share) > .5f).Select(one => one.Key)));
            if (apart.Count == 0) return new BodyMeasures(_rest, _model.Triangles);
            var places = new int[_rest.Length];
            var kept = new List<Vector3>();
            for (var v = 0; v < places.Length; v++)
            {
                places[v] = kept.Count;
                if (!apart.Contains(v)) kept.Add(_rest[v]);
            }

            var triangles = new List<int>();
            for (var t = 0; t + 2 < _model.Triangles.Count; t += 3)
            {
                var corners = new[] { _model.Triangles[t], _model.Triangles[t + 1], _model.Triangles[t + 2] };
                if (!corners.Any(apart.Contains)) triangles.AddRange(corners.Select(v => places[v]));
            }

            return new BodyMeasures(kept.ToArray(), triangles);
        }

        /// <summary>A joint on one side stands for the other side too.</summary>
        private static void Correct(Vector3[] points, Vector3[] guess, Joint joint, Vector3 place)
        {
            points[(int)joint] = guess[(int)joint] = place;
            if (joint < Joint.ShoulderPlus) return;
            var other = (int)joint + (joint < Joint.ShoulderMinus ? 8 : -8);
            points[other] = guess[other] = place * new Vector3(-1f, 1f, 1f);
        }

        // The place

        private void Settle(bool? turned, bool hasBones)
        {
            var corners = _model.Corners;
            if (turned == null && hasBones)
            {
                float? Mean(Limb limb) => Enumerable.Range(0, _limbOf.Length).Where(i => _limbOf[i] == limb && _partOf[i] < 0).Select(i => (float?)_model.Bones[i].Head.Z).Average();
                var (front, back) = (Mean(Limb.Head), Mean(Limb.Tail) ?? Mean(Limb.Pelvis));
                turned = front != null && back != null && front < back - .02f * Limbs.HeightOf(corners.ToArray());
                if (turned == true) Notes.Add("the model looked backwards and was turned round");
            }

            var sign = turned == true ? -1f : 1f;
            var height = Limbs.HeightOf(corners.Where((_, v) => !hasBones || _partOf[Main(v)] < 0).DefaultIfEmpty(corners[0]).ToArray());
            var size = 1f;
            if (height <= 0f) throw new GlbException("the body is flat");
            if (_file.Height is { } wanted) size = wanted / height;
            else if (height < Lowest || height > Highest)
            {
                size = AdultHeight / height;
                Notes.Add($"the model is {height:0.##} tiles high, so it was made {AdultHeight} high like a beaver");
            }

            var middle = (corners.Max(corner => corner.X) + corners.Min(corner => corner.X)) / 2f;
            // Something small on one side only, like a satchel, mustn't push the body aside.
            if (Math.Abs(middle) < .08f * height) middle = 0f;
            else Notes.Add("the model stood beside the middle and was moved there");
            var ground = Ground(hasBones);
            Place = corner => new Vector3(sign * (corner.X - middle), corner.Y - ground, sign * corner.Z) * size;
            Direction = way => new Vector3(sign * way.X, way.Y, sign * way.Z);
            _rest = corners.Select(Place).ToArray();
            _heads = _model.Bones.Select(bone => Place(bone.Head)).ToArray();
            // Turning round swaps the sides.
            if (hasBones) for (var i = 0; i < _limbOf.Length; i++) _limbOf[i] = OnSide(_limbOf[i], SideOf(i));
        }

        /// <summary>The soles. A tail may hang lower.</summary>
        private float Ground(bool hasBones)
        {
            if (hasBones)
            {
                var feet = Enumerable.Range(0, _model.Corners.Count).Where(v => _partOf[Main(v)] < 0 && _limbOf[Main(v)] is Limb.FootPlus or Limb.FootMinus or Limb.ShinPlus or Limb.ShinMinus or Limb.ThighPlus or Limb.ThighMinus).Select(v => _model.Corners[v].Y).ToList();
                if (feet.Count > 0) return feet.Min();
            }

            return _model.Corners.Min(corner => corner.Y);
        }

        private int Main(int corner)
        {
            var held = _model.Held[corner];
            var best = held[0];
            foreach (var one in held) if (one.Share > best.Share) best = one;
            return best.Bone;
        }

        // The skeleton

        /// <summary>False when the bones say nothing about a body.</summary>
        private bool ReadBones()
        {
            var found = new Limb?[_model.Bones.Count];
            for (var i = 0; i < found.Length; i++)
            {
                var parent = _model.Bones[i].Parent;
                Limb? above = parent < 0 ? null : found[parent];
                var name = Words(_model.Bones[i].Name);
                Limb? own = null;
                foreach (var (known, limb) in Names) if (own == null && known.IsMatch(name)) own = limb;
                // A bone of an extra part belongs to it down to its tips, whatever its name, unless the modder says which limb it is.
                var said = _file.Limbs.TryGetValue(_model.Bones[i].Name, out var wanted);
                PartMove? move = _file.Moves.TryGetValue(_model.Bones[i].Name, out var asked) ? asked : null;
                foreach (var (known, usual) in Extra) if (move == null && !said && parent >= 0 && known.IsMatch(name)) move = usual;
                if (move != null && (asked == move || _partOf[Math.Max(parent, 0)] < 0))
                {
                    _partOf[i] = i;
                    _moves[i] = move.Value;
                }
                else if (!said && parent >= 0) _partOf[i] = _partOf[parent];

                if (_partOf[i] >= 0)
                {
                    found[i] = above;
                    continue;
                }

                if (said)
                {
                    found[i] = wanted;
                    continue;
                }

                // "Paw" at the end of an arm is a hand, and the "Leg" below an "UpLeg" is a shin.
                if (own == Limb.FootPlus && above is Limb.ArmPlus or Limb.ForearmPlus or Limb.HandPlus && own != null) own = Limb.HandPlus;
                if (own == Limb.ThighPlus && above is Limb.ThighPlus or Limb.ShinPlus && own != null) own = Limb.ShinPlus;
                if (own == Limb.ArmPlus && above == Limb.ArmPlus) own = Limb.ForearmPlus;
                // Something that hangs on a limb and only sounds like the trunk, such as "base", goes with its limb.
                if (own == Limb.Pelvis && above != null && above != Limb.Pelvis) own = above;
                found[i] = own ?? above;
            }

            if (!found.Any(limb => limb is Limb.Head or Limb.ArmPlus or Limb.ThighPlus or Limb.FootPlus))
            {
                Notes.Add("the names of the bones say nothing about a body, so the joints are guessed. Names such as hips, chest, head, arm, forearm, hand, thigh, shin, foot and tail are known");
                return false;
            }

            _limbOf = found.Select(limb => limb ?? Limb.Pelvis).ToArray();
            _likeOf = _limbOf.ToArray();
            // More tails than one: the first is the beaver's, the others swing on their own.
            int FirstOf(int bone)
            {
                while (_model.Bones[bone].Parent is var parent && parent >= 0 && _limbOf[parent] is Limb.Tail or Limb.Paddle && parent >= 0) bone = parent;
                return bone;
            }

            var tails = Enumerable.Range(0, _limbOf.Length).Where(i => _limbOf[i] == Limb.Tail && _partOf[i] < 0).Select(FirstOf).Distinct().ToList();
            var firstTail = tails.Count > 0 ? tails[0] : -1;
            foreach (var other in tails.Skip(1)) TakeOut(other, PartMove.Sway, i => _limbOf[i] is Limb.Tail or Limb.Paddle);
            // The second half of a long tail is its end.
            var tail = Enumerable.Range(0, _limbOf.Length).Where(i => _limbOf[i] == Limb.Tail && _partOf[i] < 0 && FirstOf(i) == firstTail && !_file.Limbs.ContainsKey(_model.Bones[i].Name) && _model.Bones[i].Name.IndexOf("cube", StringComparison.OrdinalIgnoreCase) < 0).ToList();
            foreach (var i in tail.Skip((tail.Count + 1) / 2)) _limbOf[i] = Limb.Paddle;
            for (var i = 0; i < _limbOf.Length; i++) if (_limbOf[i] == Limb.Tail && !tail.Contains(i) && _model.Bones[i].Parent >= 0) _limbOf[i] = _limbOf[_model.Bones[i].Parent];
            return true;
        }

        /// <summary>Makes an extra part of a bone and all that hangs on it.</summary>
        private void TakeOut(int first, PartMove move, Func<int, bool> with)
        {
            _moves[first] = move;
            for (var i = first; i < _partOf.Length; i++) if (_partOf[i] < 0 && (i == first || _partOf[_model.Bones[i].Parent < 0 ? i : _model.Bones[i].Parent] == first && with(i))) _partOf[i] = first;
            var on = _model.Bones[first].Parent < 0 ? Limb.Pelvis : _limbOf[_model.Bones[first].Parent];
            for (var i = first; i < _partOf.Length; i++) if (_partOf[i] == first) _limbOf[i] = on;
        }

        /// <summary>
        /// A body with six legs or four arms. The hindmost legs and the highest arms are the beaver's. Each other leg steps with the leg of the other side, as animals
        /// with many legs do, and each other arm with the arm of its own side.
        /// </summary>
        private void FindMoreLimbs()
        {
            foreach (var plain in new[] { Limb.ThighPlus, Limb.ArmPlus })
            {
                foreach (var side in new[] { 1, -1 })
                {
                    var limb = OnSide(plain, side);
                    var first = Enumerable.Range(0, _limbOf.Length).Where(i => _limbOf[i] == limb && _partOf[i] < 0 && _likeOf[i] is var own && (own == Limb.ThighPlus || own == Limb.ArmPlus) && (_model.Bones[i].Parent < 0 || _limbOf[_model.Bones[i].Parent] != limb))
                        .OrderBy(i => plain == Limb.ThighPlus ? _heads[i].Z : -_heads[i].Y).ToList();
                    var chain = 0;
                    foreach (var more in first.Skip(1))
                    {
                        chain++;
                        for (var i = more; i < _likeOf.Length; i++) if (i == more || IsBelow(i, more)) _likeOf[i] = OnSide(_limbOf[i], plain == Limb.ArmPlus || chain % 2 == 0 ? side : -side);
                        TakeOut(more, PartMove.Step, _ => true);
                    }
                }
            }
        }

        private bool IsBelow(int bone, int above)
        {
            for (var i = _model.Bones[bone].Parent; i >= 0; i = _model.Bones[i].Parent) if (i == above) return true;
            return false;
        }

        private List<ExtraPart> ExtrasOf()
        {
            var parts = new List<ExtraPart>();
            foreach (var (first, move) in _moves.OrderBy(one => one.Key))
            {
                var bones = Enumerable.Range(0, _partOf.Length).Where(i => _partOf[i] == first).ToList();
                var part = new ExtraPart
                {
                    Name = _model.Bones[first].Name, Move = move, On = _limbOf[first], Parents = bones.Select(i => i == first ? -1 : bones.IndexOf(_model.Bones[i].Parent)).ToArray(), Heads = bones.Select(i => _heads[i]).ToArray(),
                    Like = move == PartMove.Step ? bones.Select(i => _likeOf[i]).ToArray() : null
                };
                for (var v = 0; v < _rest.Length; v++)
                {
                    var held = _model.Held[v].Where(one => one.Share > 0f && _partOf[one.Bone] == first).Select(one => (bones.IndexOf(one.Bone), one.Share)).ToList();
                    if (held.Count > 0) part.Held[v] = held;
                }

                if (part.Held.Count == 0) continue;
                // A bone ends where the next begins, and the last one where its corners do.
                part.Tips = bones.Select((bone, b) =>
                {
                    var next = Array.IndexOf(part.Parents, b);
                    if (next >= 0 && Vector3.Distance(part.Heads[next], part.Heads[b]) > .005f) return part.Heads[next];
                    var own = part.Held.Where(one => one.Value.Any(held => held.Bone == b)).Select(one => _rest[one.Key]).ToList();
                    return own.Count == 0 ? part.Heads[b] - .05f * Vector3.UnitY : own.OrderByDescending(place => Vector3.Distance(place, part.Heads[b])).First();
                }).ToArray();
                parts.Add(part);
            }

            return parts;
        }

        /// <summary>"mixamorig:LeftForeArm", "fore_arm.L" and "Forearm L" all become words in small letters.</summary>
        private static string Words(string name) => Regex.Replace(Regex.Replace(name.Substring(name.LastIndexOf(':') + 1), "(?<=[a-z])(?=[A-Z])", " "), "[^A-Za-z]+", " ").ToLowerInvariant();

        /// <summary>By its place, never by its name: left and right are mixed up too often.</summary>
        private int SideOf(int bone)
        {
            for (var i = bone; i >= 0; i = _model.Bones[i].Parent) if (Math.Abs(_heads[i].X) > .01f * AdultHeight) return Math.Sign(_heads[i].X);
            var x = Enumerable.Range(0, _rest.Length).Where(v => Main(v) == bone).Select(v => _rest[v].X).DefaultIfEmpty(1f).Average();
            return x < 0f ? -1 : 1;
        }

        private static Limb OnSide(Limb limb, int side)
        {
            var plain = limb is >= Limb.ArmMinus and <= Limb.FootMinus ? limb - 6 : limb;
            return side < 0 && plain is >= Limb.ArmPlus and <= Limb.FootPlus ? plain + 6 : plain;
        }

        /// <summary>Puts the joints where the bones begin. What the skeleton doesn't have stays guessed.</summary>
        private void FromBones(Vector3[] points)
        {
            for (var limb = 1; limb < Limbs.Count; limb++)
            {
                var first = Enumerable.Range(0, _limbOf.Length).Where(i => (int)_limbOf[i] == limb && _partOf[i] < 0 && (_model.Bones[i].Parent < 0 || (int)_limbOf[_model.Bones[i].Parent] != limb)).ToList();
                if (first.Count > 0) points[(int)Limbs.All[limb].From] = _heads[first[0]];
            }

            // Where a limb ends: twice as far as its middle.
            foreach (var limb in new[] { Limb.HandPlus, Limb.HandMinus })
            {
                var own = Enumerable.Range(0, _rest.Length).Where(v => _limbOf[Main(v)] == limb && _partOf[Main(v)] < 0).Select(v => _rest[v]).ToList();
                if (own.Count == 0) continue;
                var from = points[(int)Limbs.All[(int)limb].From];
                points[(int)Limbs.All[(int)limb].To] = from + 2f * (own.Aggregate(Vector3.Zero, (sum, one) => sum + one) / own.Count - from);
            }
        }

        private float[][] InOnePiece()
        {
            var shares = Limbs.NewTable(_rest.Length);
            for (var v = 0; v < _rest.Length; v++) shares[(int)Limb.Pelvis][v] = 1f;
            return shares;
        }

        private float[][] SharesOfBones()
        {
            var shares = Limbs.NewTable(_rest.Length);
            for (var v = 0; v < _rest.Length; v++) foreach (var (bone, share) in _model.Held[v]) shares[(int)_limbOf[bone]][v] += share;
            return shares;
        }

        private static string Say(Limb limb) => limb.ToString().Replace("Plus", " right").Replace("Minus", " left").ToLowerInvariant();

        /// <summary>Along the picture's u, as the game's own bodies have it.</summary>
        private Vector3[] TangentsOf()
        {
            var tangents = new Vector3[_rest.Length];
            for (var t = 0; t + 2 < _model.Triangles.Count; t += 3)
            {
                var (a, b, c) = (_model.Triangles[t], _model.Triangles[t + 1], _model.Triangles[t + 2]);
                var (one, two) = (_rest[b] - _rest[a], _rest[c] - _rest[a]);
                var (u, v) = (_model.PicturePlaces[b] - _model.PicturePlaces[a], _model.PicturePlaces[c] - _model.PicturePlaces[a]);
                var area = u.X * v.Y - v.X * u.Y;
                if (Math.Abs(area) < 1e-12f) continue;
                var way = (one * v.Y - two * u.Y) / area;
                if (way.LengthSquared() < 1e-12f || float.IsNaN(way.X)) continue;
                way = Vector3.Normalize(way);
                tangents[a] += way;
                tangents[b] += way;
                tangents[c] += way;
            }

            return tangents;
        }
    }
}
