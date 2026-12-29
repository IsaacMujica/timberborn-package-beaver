using System;
using System.Collections.Generic;
using System.Linq;
using Timberborn.CoreUI;
using Timberborn.SingletonSystem;
using Timberborn.UILayoutSystem;
using UnityEngine;
using UnityEngine.UIElements;
using Plain = System.Numerics;

namespace BeaverKit
{
    /// <summary>
    /// The window of the workshop, opened from the game's developer panel. It floats above the town, which stays in use: a beaver can be selected while it is open.
    /// While it is closed nothing of it runs.
    /// </summary>
    public sealed class WorkshopWindow : IUpdatableSingleton, IUnloadableSingleton
    {
        internal const string ModelTab = "Model", MovesTab = "Animations", PoseTab = "New animation";
        private const float StageSize = 420f, Side = 450f, FramesPerSecond = 24f, Beside = .32f;

        private static readonly string[] Froms = { "Standing", "Walking", "Sitting", "Floating" }, Ages = { "Everybody", "Adult", "Kit", "Bot" }, Ons = { "Chest", "Mouth", "Brow", "Ground", "Free" };
        private static readonly Color New = new Color(.85f, .8f, .72f), Old = new Color(1f, 1f, 1f, 1f);

        private readonly Workshop _workshop;
        private readonly UILayout _layout;
        private readonly VisualElementInitializer _initializer;
        private readonly Dictionary<string, Label> _rows = new Dictionary<string, Label>();
        private VisualElement _window, _right, _below;
        private StageView _stage;
        private Label _message, _count, _mod;
        private Pull _line;
        private string _tab = ModelTab, _shown;
        private readonly Dictionary<string, Label> _tabs = new Dictionary<string, Label>();
        private Picker _mods;
        private int _news = -1;
        private float _clock, _nextLook, _at;
        private bool _plays = true, _stageOld = true;
        private Grip? _grip;
        private (string Text, FilePose Pose, string Problem) _pose;
        private PoseFrame _frame;
        private string _when = MomentRule.WakesUp;
        private float _chance = .3f, _hours = 6f;

        public WorkshopWindow(Workshop workshop, UILayout layout, VisualElementInitializer initializer)
        {
            _workshop = workshop;
            _layout = layout;
            _initializer = initializer;
        }

        internal bool IsOpen { get; private set; }

        // For the test mod.
        internal StageView Stage => _stage;

        internal bool Plays { get => _plays; set => (_plays, _stageOld) = (value, true); }

        internal float At { get => _at; set => (_at, _stageOld) = (value, true); }

        internal VisualElement Root => _window;

        internal string Tab
        {
            get => _tab;
            set
            {
                if (_tab == value) return;
                _tab = value;
                foreach (var (one, button) in _tabs) Parts.Choose(button, one == value);
                _stageOld = true;
                _clock = 0f;
            }
        }

        public void Unload() => IsOpen = false;

        internal void Toggle()
        {
            if (IsOpen) Close();
            else Open();
        }

        internal void Open()
        {
            if (_window == null) Make();
            IsOpen = true;
            _window.Show(true);
            (_stageOld, _shown) = (true, null);
        }

        internal void Close()
        {
            IsOpen = false;
            Unfocus();
            _window.Show(false);
        }

        /// <summary>While somebody types, the game takes no keys. That must end with the typing.</summary>
        private void Unfocus() => (_window.panel?.focusController?.focusedElement as VisualElement)?.Blur();

        public void UpdateSingleton()
        {
            if (!IsOpen) return;
            try
            {
                Go();
            }
            catch (Exception error)
            {
                // Better no window than no town.
                Log.Problem("the beaver workshop was closed after an error: " + error);
                Close();
            }
        }

        private void Go()
        {
            _workshop.Update();
            if (Time.unscaledTime >= _nextLook)
            {
                _nextLook = Time.unscaledTime + .5f;
                _workshop.LookAtFiles();
            }

            if (_news != _workshop.News)
            {
                _news = _workshop.News;
                _stageOld = true;
                if (_workshop.Mod != null) _mods.Text = _workshop.Mod.Name;
                Refresh();
            }

            // The right side is written anew only when something else is on it.
            var now = $"{_tab}|{_workshop.Mod?.Folder}|{_workshop.Path}|{_workshop.Kit}|{_workshop.Model?.GetHashCode()}|{_workshop.IsWorking}|{_workshop.Draft?.GetHashCode()}|{(_tab == PoseTab ? Times() : "")}";
            if (now != _shown)
            {
                _shown = now;
                Fill();
            }

            Animate();
        }

        private string Times() => _workshop.Draft == null ? "" : string.Join(" ", _workshop.Draft.Times) + _workshop.Draft.From + _workshop.Draft.Age + _workshop.Draft.Repeats;

        private void Make()
        {
            _window = Parts.Window(StageSize + Side + 34f);
            var title = Parts.Row(Parts.Text("Beaver workshop", 17f), new VisualElement { style = { flexGrow = 1f } }, Parts.Button("Close", Close));
            Draggable(title);
            _window.Add(title);
            var name = Parts.Field("", 170f);
            _mods = new Picker(250f, () => _workshop.Mods.Select(mod => mod.Name).Distinct().ToList(), picked =>
            {
                if (_workshop.Mods.FirstOrDefault(mod => mod.Name == picked) is { } mod) _workshop.Choose(mod);
            }) { Text = "Choose your mod" };
            var top = Parts.Row(_mods, Parts.Text("or make a new one called"), name, Parts.Button("Make it", () =>
            {
                Unfocus();
                _workshop.NewMod(name.value);
            }));
            top.style.alignItems = Align.FlexStart;
            _window.Add(top);
            _tabs.Clear();
            foreach (var tab in new[] { ModelTab, MovesTab, PoseTab }) _tabs[tab] = Parts.Button(tab, () => Tab = tab, 130f);
            _window.Add(Parts.Row(_tabs.Values.ToArray<VisualElement>()));
            Parts.Choose(_tabs[_tab], true);
            var middle = new VisualElement { style = { flexDirection = FlexDirection.Row } };
            var left = new VisualElement { style = { width = StageSize } };
            _stage = new StageView(StageSize) { Took = Took, Dragged = Dragged, Dropped = Dropped };
            left.Add(_stage);
            left.Add(Parts.Row(Parts.Button("Play or stop", () => _plays = !_plays), Parts.Button("From the front", () => Look(0f)), Parts.Button("From the side", () => Look(90f)), Parts.Button("From behind", () => Look(180f))));
            left.Add(Parts.Text("Drag beside the beaver to turn it. The wheel makes it larger.", 12f, Parts.Quiet));
            middle.Add(left);
            _right = new ScrollView { style = { width = Side, maxHeight = StageSize + 70f, marginLeft = 10f } };
            middle.Add(_right);
            _window.Add(middle);
            _message = Parts.Text("Choose one of your mods, or make one. Nothing in the town changes before you press a button for it.");
            _window.Add(_message);
            _initializer.InitializeVisualElement(_window);
            _layout.AddAbsoluteItem(_window);

            void Look(float around)
            {
                (_stage.Camera.Around, _stage.Camera.Above) = (around, 8f);
                _stageOld = true;
            }
        }

        /// <summary>The whole window follows its first line.</summary>
        private void Draggable(VisualElement title)
        {
            var held = false;
            title.RegisterCallback<PointerDownEvent>(down =>
            {
                // Its button has the mouse for itself.
                if (down.target is Label { pickingMode: PickingMode.Position } label && label.text == "Close") return;
                held = true;
                title.CapturePointer(down.pointerId);
            });
            title.RegisterCallback<PointerMoveEvent>(move =>
            {
                if (!held) return;
                var room = _window.parent.layout;
                _window.style.left = Mathf.Clamp(_window.resolvedStyle.left + move.deltaPosition.x, 0f, Mathf.Max(0f, room.width - 200f));
                _window.style.top = Mathf.Clamp(_window.resolvedStyle.top + move.deltaPosition.y, 0f, Mathf.Max(0f, room.height - 60f));
            });
            title.RegisterCallback<PointerUpEvent>(up => title.ReleasePointer(up.pointerId));
            title.RegisterCallback<PointerCaptureOutEvent>(_ => held = false);
        }

        // The right side

        private void Refresh()
        {
            _message.text = _workshop.IsWorking ? "Working on the model..." : _workshop.Message;
            _message.style.color = _workshop.IsBad ? Parts.Bad : Parts.Plain;
            if (_tab != MovesTab) return;
            foreach (var (name, row) in _rows) Paint(name, row);
            if (_count != null) _count.text = Counted();
            FillBelow();
        }

        private void Fill()
        {
            if (_window.panel?.focusController?.focusedElement is VisualElement typing && _right.Contains(typing)) typing.Blur();
            _right.Clear();
            _rows.Clear();
            (_count, _mod, _below, _line) = (null, null, null, null);
            _stageOld = true;
            _pose = default;
            if (_workshop.Mod == null)
            {
                _right.Add(Parts.Heading("How it works"));
                _right.Add(Parts.Text("1. Choose your mod above, or type a name and make a new one. A new one starts with a simple practice body.\n\n2. Open its .glb file in Blender, change it and save it there again. The new model appears here and on your beavers about a second later.\n\n3. Look at each of the game's animations on it. Green ones fit, yellow ones are worth a look, red ones need a repair.\n\n4. Or make a new animation: drag the hands, the head and the tail, and choose when beavers do it."));
            }
            else if (_tab == ModelTab) FillModel();
            else if (_tab == MovesTab) FillMoves();
            else FillPose();
            // Each only once: the game hangs its sounds and scroll bars on them.
            foreach (var part in _right.Children()) _initializer.InitializeVisualElement(part);
        }

        private bool HasModel()
        {
            if (_workshop.Model != null) return true;
            _right.Add(Parts.Text(_workshop.IsWorking ? "Working on the model..." : _workshop.Path == null ? $"This mod has no model. Put a .glb file into its folder {GlbBodies.Folder}." : "This model can't be shown. The reason is written below. Put it right and save the file; it is read again by itself."));
            return false;
        }

        private void FillModel()
        {
            _right.Add(new Picker(300f, () => _workshop.Models, path => _workshop.Open(path, _workshop.Of)) { Text = _workshop.Path ?? "Choose a model" });
            if (!HasModel()) return;
            var (model, file) = (_workshop.Model, _workshop.File);
            var whose = new[] { ("Adult", StockBody.Adult), ("Kit", StockBody.Kit), ("Bot", StockBody.Bot) }.Select(one =>
            {
                var button = Parts.Button(one.Item1, () => _workshop.Open(_workshop.Path, one.Item2), 90f);
                Parts.Choose(button, _workshop.Of == one.Item2);
                return button;
            }).ToArray();
            _right.Add(Parts.Row(whose));
            var corners = model.Model.Corners.Count;
            _right.Add(Parts.Text($"{corners} corners. The game's beaver has 877."));
            if (corners > 3 * 877) _right.Add(Parts.Text("That is many more. A town can have hundreds of beavers, so make the model simpler if you can (in Blender: the Decimate modifier).", 13f, Parts.Look));
            foreach (var note in model.Notes) _right.Add(Parts.Text("• " + note, 13f, Parts.Quiet));
            _right.Add(Parts.Heading("Where it bends"));
            _right.Add(Parts.Text(_workshop.Kit ? "The kit is made from the adult. Move the points there." : "Drag a point to where the body should bend. The same point on the other side goes with it. Look from the front and from the side."));
            if (!_workshop.Kit) _right.Add(Parts.Button("Guess all points again", () => _workshop.Change(one => one.Joints.Clear())));
            _right.Add(Parts.Heading("Size"));
            _right.Add(new Pull("Height", .2f, 1.2f, file.Height ?? model.Body.Height, 170f, value => $"{value:0.00} tiles", null, value => _workshop.Change(one =>
            {
                // The points are places on the body, so they grow with it.
                foreach (var joint in one.Joints.Keys.ToList()) one.Joints[joint] *= value / (one.Height ?? model.Body.Height);
                one.Height = value;
            })));
            _right.Add(Parts.Button("It looks backwards: turn it round", () => _workshop.Change(one => one.Turned = !(one.Turned ?? model.Notes.Any(note => note.Contains("turned round"))))));
            _right.Add(Parts.Heading("Who has it"));
            _right.Add(new Pull("Of 100", 0f, 1f, file.Chance, 170f, value => $"{value * 100f:0} beavers", null, value => _workshop.Change(one => one.Chance = value)));
            SaveAndTry();
        }

        private void SaveAndTry()
        {
            _right.Add(Parts.Heading("Save and try"));
            _right.Add(Parts.Row(Parts.Button("Save", () => _workshop.Save()), Parts.Button("On the selected beaver", () => _workshop.PutOn(1)), Parts.Button("On ten beavers", () => _workshop.PutOn(10)), Parts.Button("Take it off again", _workshop.TakeOff)));
        }

        private string Counted()
        {
            var all = _workshop.Scores.Values.ToList();
            int Of(Fits fits) => all.Count(one => one?.Fits == fits);
            return $"{Of(Fits.Good)} fit, {Of(Fits.Look)} are worth a look, {Of(Fits.Bad)} need a repair" + (all.Count < _workshop.MoveNames.Count ? $". Looking at {_workshop.MoveNames.Count - all.Count} more..." : ".");
        }

        private void FillMoves()
        {
            if (!HasModel()) return;
            _right.Add(_count = Parts.Text(Counted()));
            var list = new ScrollView { style = { height = 215f } };
            foreach (var name in _workshop.MoveNames)
            {
                var row = Parts.Button("", () =>
                {
                    _clock = 0f;
                    _workshop.Play(name);
                });
                row.style.marginTop = row.style.marginBottom = 0f;
                row.style.unityTextAlign = TextAnchor.MiddleLeft;
                _rows[name] = row;
                Paint(name, row);
                list.Add(row);
            }

            _right.Add(list);
            _right.Add(_below = new VisualElement());
            _repairs = null;
            FillBelow();
            SaveAndTry();
        }

        private void Paint(string name, Label row)
        {
            var known = _workshop.Scores.TryGetValue(name, out var score);
            row.text = Workshop.Word(name) + (!known ? "" : score == null ? ": your own animation" : score.Value.Fits == Fits.Good ? "" : ": " + score.Value.Why);
            row.style.color = !known ? Parts.Quiet : score == null ? Color.white : score.Value.Fits switch { Fits.Good => Parts.Good, Fits.Look => Parts.Look, _ => Parts.Bad };
            Parts.Choose(row, name == _workshop.Move);
        }

        // For which animation the sliders are there.
        private string _repairs;

        private void FillBelow()
        {
            if (_below == null || _repairs == (_workshop.Move ?? "")) return;
            _repairs = _workshop.Move ?? "";
            _below.Clear();
            if (_workshop.Move is not { } name)
            {
                _below.Add(Parts.Text("Click an animation to see it. The game's own beaver stands beside yours."));
                return;
            }

            _below.Add(Parts.Heading("Repair " + Workshop.Word(name)));
            if (_workshop.Model.IsOwn(_workshop.Model.Best(name)))
            {
                _below.Add(Parts.Text("This one comes out of your file. Change it in Blender."));
                return;
            }

            Add("Arms swing", 0f, 2f, one => one.Arms, (one, value) => new Repair(value, one.Height, one.Hands), value => $"{value * 100f:0} %");
            Add("Higher", -.3f, .3f, one => one.Height, (one, value) => new Repair(one.Arms, value, one.Hands), value => $"{value:0.00} tiles");
            Add("Hands apart", -.2f, .2f, one => one.Hands, (one, value) => new Repair(one.Arms, one.Height, value), value => $"{value:0.00}");
            _below.Add(Parts.Button("Take the repair away", () =>
            {
                _workshop.Fix(name, Repair.None, true);
                _repairs = null;
                FillBelow();
            }));

            void Add(string label, float least, float most, Func<Repair, float> get, Func<Repair, float, Repair> with, Func<float, string> write) =>
                _below.Add(new Pull(label, least, most, get(_workshop.RepairOf(name)), 170f, write, value => _workshop.Fix(name, with(_workshop.RepairOf(name), Round(value)), false), value => _workshop.Fix(name, with(_workshop.RepairOf(name), Round(value)), true)));

            static float Round(float value) => Mathf.Round(value * 100f) / 100f;
        }

        private void FillPose()
        {
            var name = Parts.Field("", 150f);
            _right.Add(new Picker(330f, () => _workshop.PosesOfMod, _workshop.OpenPose) { Text = _workshop.PosePath ?? "Open an animation of this mod" });
            _right.Add(Parts.Row(Parts.Text("or a new one called"), name, Parts.Button("Make it", () =>
            {
                _at = 0f;
                _grip = null;
                Unfocus();
                _workshop.NewPose(name.value);
            })));
            if (_workshop.Draft is not { } draft) return;
            _right.Add(Parts.Heading(draft.Id));
            _right.Add(Parts.Row(Named("It starts from", Froms, draft.From, value => draft.Say("From", value)), Named("Played by", Ages, draft.Age ?? Ages[0], value => draft.Say("Age", value == Ages[0] ? null : value))));
            _right.Add(new Pull("Takes", FilePose.Shortest, FilePose.Longest, draft.Seconds, 200f, value => $"{value:0.0} s", null, value => Do(() => draft.Say("Seconds", Mathf.Round(value * 10f) / 10f))));
            _right.Add(Parts.Button(draft.Repeats ? "It goes on and on. Play it once instead" : "It plays once. Let it go on and on instead", () => Do(() => draft.Say("Repeats", draft.Repeats ? (object)null : true))));

            _right.Add(Parts.Heading("Time"));
            _right.Add(_line = new Pull("Now at", 0f, 1f, _at, 250f, value => $"{value * draft.Seconds:0.0} s", value =>
            {
                _plays = false;
                _at = Snapped(value);
                _stageOld = true;
            }));
            foreach (var time in draft.Times)
                _line.Track.Add(new VisualElement { pickingMode = PickingMode.Ignore, style = { position = Position.Absolute, left = 3f + time * 238f, top = 3f, width = 4f, height = 11f, backgroundColor = Parts.Good } });
            _right.Add(Parts.Row(Parts.Button("Add a position here", () => Do(() => draft.AddKey(_at))), Parts.Button("Take this position out", () => Do(() =>
            {
                if (!draft.RemoveKey(_at)) _workshop.Say("There is no position at this time, or it is the only one. The green marks show where they are.", true);
            }))));
            _right.Add(Parts.Text("Green marks are positions; in between, the beaver moves from one to the next. Stop it, go to a time and drag a part: a position is made there.", 12f, Parts.Quiet));
            _right.Add(_below = new VisualElement());
            FillGrip();
            _right.Add(Parts.Row(Parts.Button("Undo", () => Do(draft.Undo)), Parts.Button("Again", () => Do(draft.Redo))));

            _right.Add(Parts.Heading("When they do it"));
            _right.Add(Named("Moment", WorkshopFiles.Whens, _when, value => _when = value));
            _right.Add(new Pull("Chance", .01f, 1f, _chance, 170f, value => $"{value * 100f:0} %", value => _chance = value));
            _right.Add(new Pull("At most every", 0f, 48f, _hours, 170f, value => $"{value:0} hours", value => _hours = Mathf.Round(value)));
            _right.Add(Parts.Button("Save the moment", () => _workshop.SaveMoment(_when, _chance, _hours)));

            _right.Add(Parts.Heading("Save and try"));
            _right.Add(Parts.Row(Parts.Button("Save", _workshop.SavePose), Parts.Button("On the selected one", () => _workshop.PlayPose(1)), Parts.Button("On ten", () => _workshop.PlayPose(10)), Parts.Button("Stop", _workshop.StopPose)));

            VisualElement Named(string label, IReadOnlyList<string> all, string now, Action<string> picked)
            {
                var both = new VisualElement();
                both.Add(Parts.Text(label, 12f, Parts.Quiet));
                both.Add(new Picker(190f, () => all, value => Do(() => picked(value))) { Text = now });
                return both;
            }
        }

        /// <summary>A change to the pose, shown at once.</summary>
        private void Do(Action act)
        {
            act();
            _stageOld = true;
            FillGrip();
        }

        private void FillGrip()
        {
            if (_below == null || _tab != PoseTab || _workshop.Draft is not { } draft) return;
            _below.Clear();
            if (_grip is not { } grip) return;
            _below.Add(Parts.Heading(Named(grip)));
            if (grip is Grip.RightHand or Grip.LeftHand)
            {
                var row = new VisualElement[Ons.Length];
                var now = draft.HeldOn(_at, grip);
                for (var i = 0; i < Ons.Length; i++)
                {
                    var on = Ons[i];
                    row[i] = Parts.Button(on, () => Do(() => Hold(grip, on)));
                    Parts.Choose(row[i], on == now);
                }

                _below.Add(Parts.Text("The hand goes with this part of the beaver. Free: it does what the game's animation does.", 12f, Parts.Quiet));
                _below.Add(Parts.Row(row));
            }

            if (draft.Has(_at, grip)) _below.Add(Parts.Button("Let it out of this position", () => Do(() => draft.Forget(_at, grip))));
        }

        private static string Named(Grip grip) => grip switch { Grip.RightHand => "Right hand", Grip.LeftHand => "Left hand", Grip.RightFoot => "Right foot", Grip.LeftFoot => "Left foot", Grip.Move => "The whole beaver", _ => grip.ToString() };

        /// <summary>The hand stays where it is, only what it goes with changes.</summary>
        private void Hold(Grip hand, string on)
        {
            if (_frame == null) return;
            _workshop.Draft.Hold(_at, hand, on, on == "Free" ? Plain.Vector3.Zero : _frame.HandAt(hand, on, _frame.Grips[hand]));
        }

        private float Snapped(float at) => _workshop.Draft.Times.Where(time => Mathf.Abs(time - at) < PoseDraft.Near).Select(time => (float?)time).FirstOrDefault() ?? at;

        // The stage

        private void Animate()
        {
            var frame = (int)(_clock * FramesPerSecond);
            if (_plays && _stage.Held == null) _clock += Time.unscaledDeltaTime;
            if (!_stageOld && (!_plays || _stage.Held != null || frame == (int)(_clock * FramesPerSecond))) return;
            _stageOld = false;
            _stage.Clear3D();
            if (_tab == PoseTab) DrawPose();
            else if (_workshop.Model != null) DrawModel((int)(_clock * FramesPerSecond));
        }

        private void DrawModel(int frame)
        {
            var model = _workshop.Model;
            var playing = _tab == MovesTab ? _workshop.Playing : null;
            var places = playing != null ? playing.Places[frame % playing.Places.Length] : model.Body.Rest;
            if (_tab == MovesTab)
            {
                places = places.Select(place => place + new Plain.Vector3(Beside, 0f, 0f)).ToArray();
                _workshop.Try(() =>
                {
                    var stock = _workshop.Stock(_workshop.Of);
                    var theirs = _workshop.Move != null && stock.Names.Contains(_workshop.Move) ? stock.Clip(_workshop.Move) : null;
                    var old = theirs?.IsCompleted == true && theirs.GetAwaiter().GetResult() is var clip ? clip.Frame(frame % clip.Frames / (float)clip.Frames) : stock.Rest;
                    _stage.Add(old.Select(place => place - new Plain.Vector3(Beside, 0f, 0f)).ToArray(), stock.Triangles, stock.PicturePlaces, stock.Picture, Old);
                });
            }

            var painted = _workshop.Picture && model.Model.HasPicturePlaces;
            _stage.Add(places, model.Model.Triangles, painted ? model.Model.PicturePlaces : null, painted ? _workshop.Picture : null, painted ? Color.white : New);
            if (_tab != ModelTab || _workshop.Kit) return;
            foreach (var limb in Limbs.All) _stage.Line(_workshop.JointAt(limb.From), _workshop.JointAt(limb.To));
            foreach (Joint joint in Enum.GetValues(typeof(Joint))) _stage.Add(new StageDot(joint, _workshop.JointAt(joint), joint < Joint.ShoulderPlus ? Parts.Look : Parts.Good, 5f));
        }

        private void DrawPose()
        {
            if (_workshop.Draft is not { } draft) return;
            if (_pose.Text != draft.Text)
            {
                var pose = draft.ReadToShow(out var problem);
                _pose = (draft.Text, pose, problem);
                if (problem != null) _workshop.Say(problem, true);
                else if (_workshop.IsBad) _workshop.Say("");
            }

            if (_pose.Pose is not { } now) return;
            if (_plays)
            {
                _at = _clock / now.Seconds % 1f;
                if (_line != null) _line.Value = _at;
            }

            _workshop.Try(() =>
            {
                var kind = draft.Age switch { "Bot" => StockBody.Bot, "Kit" => StockBody.Kit, _ => StockBody.Adult };
                var stock = _workshop.Stock(kind);
                var clip = stock.Clip(kind + "_" + now.Pose.Stock);
                if (!clip.IsCompleted)
                {
                    // The graphics card hasn't answered yet, so the next frame tries again.
                    _stageOld = true;
                    return;
                }

                _frame = PoseFrame.Of(now, clip.GetAwaiter().GetResult(), _at) ?? throw new WorkshopException("This body has no hands, head or tail that the workshop knows.");
                _stage.Add(_frame.Places, stock.Triangles, stock.PicturePlaces, stock.Picture, Old);
                if (_plays) return;
                foreach (var (grip, place) in _frame.Grips) _stage.Add(new StageDot(grip, place, grip == _grip ? Color.white : grip is Grip.Move ? Parts.Look : Parts.Good));
            });
        }

        private void Took(object what)
        {
            if (what is not Grip grip || _workshop.Draft is not { } draft) return;
            _grip = grip;
            draft.Begin();
            FillGrip();
        }

        private void Dragged(object what, float x, float y)
        {
            _stageOld = true;
            var by = _stage.Camera.Way(x, y);
            if (what is Joint joint)
            {
                _workshop.MoveJoint(joint, by);
                return;
            }

            if (what is not Grip grip || _workshop.Draft is not { } draft || _frame == null) return;
            if (grip is Grip.RightHand or Grip.LeftHand)
            {
                var on = draft.HeldOn(_at, grip);
                if (on == null || on == "Free") on = "Chest";
                draft.Hold(_at, grip, on, _frame.HandAt(grip, on, _frame.Grips[grip] + by));
            }
            else draft.Set(_at, grip, _frame.Dragged(grip, name => draft.Get(_at, grip, name), by, by.X, by.Y));
        }

        private void Dropped(object what)
        {
            if (what is Joint) _workshop.Change(_ => { });
            else if (_workshop.Draft is { } draft)
            {
                draft.End();
                Do(() => { });
            }
        }
    }
}
