using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Timberborn.BaseComponentSystem;
using Timberborn.Modding;
using Timberborn.SelectionSystem;
using Timberborn.SingletonSystem;
using UnityEngine;
using Plain = System.Numerics;

namespace BeaverKit
{
    /// <summary>
    /// What the workshop knows and does, without its window. The model on its stage is worked out apart from the ones in the town, so that nothing there changes before
    /// it is saved or tried. Everything heavy runs on another thread.
    /// </summary>
    public sealed class Workshop : IUnloadableSingleton
    {
        private const string Owner = "LocalAI.BeaverKit.Workshop";
        private const string Version = "0.14.0.5", Game = "1.1.2.9";

        private readonly ModRepository _mods;
        private readonly LookBook _book;
        private readonly BodyShop _shop;
        private readonly GlbBodies _files;
        private readonly Poser _poser;
        private readonly EntitySelectionService _selection;
        private readonly List<WorkMod> _made = new List<WorkMod>();
        private readonly Dictionary<string, StockBody> _stocks = new Dictionary<string, StockBody>();
        private readonly FileWatch _watch = new FileWatch();
        private readonly List<BaseComponent> _wearers = new List<BaseComponent>();
        private readonly List<BaseComponent> _players = new List<BaseComponent>();
        private readonly ConcurrentQueue<(int Of, string Name, MoveScore? Score)> _scored = new ConcurrentQueue<(int, string, MoveScore?)>();
        private Task<ModelBody> _work;
        private Task<Copied> _playWork;
        private int _round, _tries;
        private Texture2D _picture;
        private byte[] _bytes;

        public Workshop(ModRepository mods, LookBook book, BodyShop shop, GlbBodies files, Poser poser, EntitySelectionService selection)
        {
            _mods = mods;
            _book = book;
            _shop = shop;
            _files = files;
            _poser = poser;
            _selection = selection;
        }

        /// <summary>Changes whenever the window has to be written anew.</summary>
        internal int News { get; private set; }

        /// <summary>The last thing that went wrong or right, in words for the person at the window.</summary>
        internal string Message { get; private set; } = "";

        internal bool IsBad { get; private set; }

        internal IReadOnlyList<WorkMod> Mods => _mods.UserMods.Where(mod => mod.Manifest.Id != ModStarter.Id).Select(mod => new WorkMod(mod.Manifest.Name, mod.Manifest.Id, mod.ModDirectory.Path)).Concat(_made).ToList();

        internal WorkMod Mod { get; private set; }

        // The model

        internal string Path { get; private set; }

        /// <summary>Whose animations the model does on the stage: the adult's, the kit's or the bot's.</summary>
        internal string Of { get; private set; } = StockBody.Adult;

        internal bool Kit => Of == StockBody.Kit;

        internal BodyFile File { get; private set; }

        internal bool IsChanged { get; private set; }

        /// <summary>Null while it is being worked out, and when something is wrong with it.</summary>
        internal ModelBody Model { get; private set; }

        internal Texture2D Picture => _picture;

        internal bool IsWorking => _work != null;

        /// <summary>By the game's names. Null for one that isn't copied, because the file has its own.</summary>
        internal Dictionary<string, MoveScore?> Scores { get; } = new Dictionary<string, MoveScore?>();

        internal string Move { get; private set; }

        /// <summary>The chosen animation on the model.</summary>
        internal Copied Playing { get; private set; }

        // The pose

        internal PoseDraft Draft { get; private set; }

        internal string PosePath { get; private set; }

        internal bool IsPoseChanged => Draft != null && Draft.Text != _savedPose;

        private string _savedPose;

        public void Unload() => Throw();

        internal void Say(string text, bool bad = false)
        {
            (Message, IsBad) = (text, bad);
            News++;
        }

        /// <summary>Does something that may go wrong because of a file or of what was typed, and tells it.</summary>
        internal bool Try(Action act)
        {
            try
            {
                act();
                return true;
            }
            catch (Exception error) when (error is WorkshopException || error is GlbException || error is IOException || error is UnauthorizedAccessException)
            {
                Say(error.Message, true);
                return false;
            }
            catch (Exception error)
            {
                // A file can be broken in a way that nobody thought of. The town goes on.
                Log.Problem("the beaver workshop: " + error);
                Say("That didn't work: " + error.Message, true);
                return false;
            }
        }

        // Mods and files

        internal void Choose(WorkMod mod)
        {
            Mod = mod;
            (Path, File, Draft, PosePath, _savedPose, IsChanged) = (null, null, null, null, null, false);
            Throw();
            if (WorkshopFiles.Models(mod.Folder).FirstOrDefault(path => !path.EndsWith(".kit.glb", StringComparison.OrdinalIgnoreCase)) is { } first) Open(first, StockBody.Adult);
            else Say($"{mod.Name} has no model yet. Put a .glb file into its folder {GlbBodies.Folder}, or make an animation.");
        }

        internal void NewMod(string name) => Try(() =>
        {
            var mods = System.IO.Path.Combine(Timberborn.PlatformUtilities.UserDataFolder.Folder, "Mods");
            var mod = WorkshopFiles.NewMod(mods, name, System.IO.Path.Combine(ModStarter.Folder, "starter", "PracticeBody.glb"), Version, Game);
            _made.Add(mod);
            _files.AddFolder(mod.Id, mod.Name, mod.Folder);
            _book.ReadModels(mod.Folder, mod.Id, mod.Name);
            Choose(mod);
            Say($"{mod.Name} is made, with the practice body in it: {mod.Folder}. Change that model in Blender and save it there. The game takes the mod as one of its own when it starts the next time.");
        });

        internal IReadOnlyList<string> Models => Mod == null ? Array.Empty<string>() : WorkshopFiles.Models(Mod.Folder);

        internal IReadOnlyList<string> PosesOfMod => Mod == null ? Array.Empty<string>() : WorkshopFiles.PosesIn(Mod.Folder);

        /// <summary>A few times a second while the window is open. A model that was saved in Blender is on the stage and in the town a moment later.</summary>
        internal void LookAtFiles()
        {
            if (Mod == null || Path == null) return;
            var (model, text) = (At(Path), At(WorkshopFiles.TextOf(Path)));
            var (newModel, newText) = (_watch.HasChanged(model), _watch.HasChanged(text));
            if (!newModel && !newText) return;
            Try(() =>
            {
                // Its own changes here win over a text file that somebody else wrote only when the text file is the same.
                if (newText)
                {
                    File = ReadText();
                    IsChanged = false;
                }

                Reload(true);
                InTown();
                Say($"{System.IO.Path.GetFileName(newModel ? model : text)} was saved, so it is read again.");
            });
        }

        private string At(string path) => System.IO.Path.Combine(Mod.Folder, path);

        private BodyFile ReadText() => System.IO.File.Exists(At(WorkshopFiles.TextOf(Path))) ? BodyFile.Read(System.IO.File.ReadAllText(At(WorkshopFiles.TextOf(Path)))) : new BodyFile();

        /// <summary>Beavers that wear it get the new one.</summary>
        private void InTown()
        {
            _book.ReadModels(Mod.Folder, Mod.Id, Mod.Name, true);
            _book.FileChanged(At(Path), _shop.Forget);
        }

        // The model on the stage

        internal void Open(string path, string of) => Try(() =>
        {
            if (path != Path)
            {
                Path = path;
                _watch.Seen(At(path));
                _watch.Seen(At(WorkshopFiles.TextOf(path)));
                File = new BodyFile();
                File = ReadText();
                IsChanged = false;
                Move = null;
            }

            Of = of;
            Message = "";
            Reload(true);
        });

        /// <summary>Works the model out again. `read` when the file itself is new.</summary>
        internal void Reload(bool read)
        {
            var beaver = One(Of);
            if (read) _bytes = System.IO.File.ReadAllBytes(At(Path));
            var (bytes, text, asKit) = (_bytes, File.Write(), Kit && !Path.EndsWith(".kit.glb", StringComparison.OrdinalIgnoreCase));
            var game = _files.GameOf(beaver).Ready;
            if (read) Throw();
            _round++;
            while (_scored.TryDequeue(out _)) { }
            Scores.Clear();
            Playing = null;
            _work = Task.Run(async () => new ModelBody(bytes, text, await game, asKit));
            News++;
        }

        private void Throw()
        {
            Model = null;
            _work = null;
            Playing = null;
            _playWork = null;
            if (_picture) UnityEngine.Object.Destroy(_picture);
            _picture = null;
            _round++;
        }

        /// <summary>Every frame while the window is open: takes over what the other threads have finished.</summary>
        internal void Update()
        {
            if (_work?.IsCompleted == true)
            {
                var work = _work;
                _work = null;
                Try(() =>
                {
                    Model = work.GetAwaiter().GetResult();
                    if (!_picture && Model.Model.Picture is { } bytes)
                    {
                        _picture = new Texture2D(2, 2);
                        if (!_picture.LoadImage(bytes, false)) throw new WorkshopException("The picture in the file can't be read. A PNG or a JPEG is needed.");
                    }

                    if (IsBad) Say("");
                    News++;
                    Judge();
                    if (Move != null) Play(Move);
                });
            }

            if (_playWork?.IsCompleted == true)
            {
                var work = _playWork;
                _playWork = null;
                Try(() => Playing = work.GetAwaiter().GetResult());
            }

            while (_scored.TryDequeue(out var one))
            {
                if (one.Of != _round) continue;
                Scores[one.Name] = one.Score;
                News++;
            }
        }

        private void Judge()
        {
            var (model, round) = (Model, _round);
            Task.Run(() =>
            {
                foreach (var name in Names(model))
                {
                    if (round != _round) return;
                    Score(model, round, name, null);
                }
            });
        }

        private void Score(ModelBody model, int round, string name, Repair? repair)
        {
            var own = model.Best(name);
            MoveScore? score = null;
            try
            {
                if (!model.IsOwn(own)) score = model.Try(own, true, repair).Score;
            }
            catch (Exception error)
            {
                // One that can't be made must not keep the others from being looked at.
                Log.Problem($"the beaver workshop, {name}: {error}");
                score = new MoveScore(float.PositiveInfinity, 0f);
            }

            _scored.Enqueue((round, name, score));
        }

        private static IEnumerable<string> Names(ModelBody model) => model.Game.Motions.Keys.Where(name => !name.EndsWith("ose") && !BentClips.Has(name)).OrderBy(name => name, StringComparer.OrdinalIgnoreCase);

        internal IReadOnlyList<string> MoveNames => Model == null ? Array.Empty<string>() : Names(Model).ToList();

        /// <summary>Puts one of the game's animations on the model's stage.</summary>
        internal void Play(string name)
        {
            if (Move != name) News++;
            Move = name;
            if (Model == null || name == null) return;
            var model = Model;
            _playWork = Task.Run(() => model.Try(model.Best(name), true).Made);
        }

        internal Repair RepairOf(string game) => File != null && File.Repairs.TryGetValue(Word(game), out var repair) ? repair : Repair.None;

        /// <summary>Changes how one animation is copied. It shows at once, and `done` also judges it again.</summary>
        internal void Fix(string game, Repair repair, bool done)
        {
            if (Model == null) return;
            if (repair.IsNone) File.Repairs.Remove(Word(game));
            else File.Repairs[Word(game)] = repair;
            IsChanged = true;
            var (model, round) = (Model, _round);
            // The one before may still be running; then this one waits for the next step of the mouse, or for its end.
            if (_playWork == null || done) _playWork = Task.Run(() => model.Try(model.Best(game), true, repair).Made);
            if (!done) return;
            Task.Run(() => Score(model, round, game, repair));
            // The model remembers what was in its file when it was made.
            model.File.Repairs.Remove(Word(game));
            if (!repair.IsNone) model.File.Repairs[Word(game)] = repair;
        }

        internal static string Word(string game) => game.Substring(game.IndexOf('_') + 1);

        internal void MoveJoint(Joint joint, Plain.Vector3 by)
        {
            var plus = joint >= Joint.ShoulderMinus ? joint - 8 : joint;
            if (joint >= Joint.ShoulderMinus) by.X = -by.X;
            // The middle stays in the middle.
            if (plus < Joint.ShoulderPlus) by.X = 0f;
            File.Joints[plus] = (File.Joints.TryGetValue(plus, out var at) ? at : Model.Body.Points[(int)plus]) + by;
            IsChanged = true;
        }

        /// <summary>Where a joint is now, with what was moved since the model was worked out.</summary>
        internal Plain.Vector3 JointAt(Joint joint)
        {
            var minus = joint >= Joint.ShoulderMinus;
            var plus = minus ? joint - 8 : joint;
            if (Kit && !Path.EndsWith(".kit.glb", StringComparison.OrdinalIgnoreCase) || !File.Joints.TryGetValue(plus, out var at)) return Model.Body.Points[(int)joint];
            return minus ? at * new Plain.Vector3(-1f, 1f, 1f) : at;
        }

        internal void Change(Action<BodyFile> change) => Try(() =>
        {
            change(File);
            IsChanged = true;
            Reload(false);
        });

        internal bool Save() => Mod != null && Path != null && Try(() =>
        {
            var text = WorkshopFiles.TextOf(Path);
            var written = File.Write();
            if (written.Trim() == "{\n}" || written.Trim() == "{}")
            {
                // Nothing is put right any more, so there is nothing to say. An old file is emptied, never deleted.
                if (System.IO.File.Exists(At(text))) WorkshopFiles.Write(Mod.Folder, text, "{}\n");
            }
            else WorkshopFiles.Write(Mod.Folder, text, written);
            _watch.Seen(At(text));
            IsChanged = false;
            InTown();
            Say($"Saved: {At(text)}");
        });

        // In the town

        private string LookId => $"{Mod.Id}.{System.IO.Path.GetFileNameWithoutExtension(Path.EndsWith(".kit.glb", StringComparison.OrdinalIgnoreCase) ? Path.Substring(0, Path.Length - 8) + ".glb" : Path)}";

        private string LookOf() => Of != StockBody.Bot && _book.Find(LookId) != null ? LookId
            : _book.With(At(Path)).FirstOrDefault(look => look.Bots == (Of == StockBody.Bot))?.Id ?? throw new WorkshopException(Of == StockBody.Bot ? "No bot can have this model yet. Name it as the Body of a kind of bot (docs/BOTS.md) and start the game again." : "The town doesn't know this model yet. Is the mod switched on? A new mod needs a restart of the game.");

        /// <summary>On the selected beaver, or on so many that are outside.</summary>
        internal int PutOn(int many) => Count(() =>
        {
            if (IsChanged && !Save()) return 0;
            var look = LookOf();
            var bots = Of == StockBody.Bot;
            var who = many == 1 ? new[] { bots ? Selected(StockBody.Bot) : Selected(StockBody.Adult, StockBody.Kit) }.ToList() : Life.Everybody.Where(one => Life.IsBot(one) == bots && one.GameObject.activeInHierarchy && !Looks.Has(one, look)).Take(many).ToList();
            foreach (var one in who) if (Looks.Pick(one, look)) _wearers.Add(one);
            Say(many == 1 ? bots ? "The selected bot has it on now." : "The selected beaver has it on now." : $"{who.Count} {(bots ? "bots" : "beavers")} have it on now.");
            return who.Count;
        });

        internal void TakeOff()
        {
            var looks = Path == null ? new List<string>() : _book.With(At(Path)).Select(one => one.Id).ToList();
            foreach (var one in _wearers) if (one) foreach (var look in looks) Looks.Take(one, look);
            Say($"{_wearers.Count(one => one)} have their own body back.");
            _wearers.Clear();
        }

        private int Count(Func<int> act)
        {
            var count = 0;
            Try(() => count = act());
            return count;
        }

        private BaseComponent Selected(params string[] kinds)
        {
            var selected = _selection.SelectedObject;
            var beaver = selected ? (BaseComponent)KitBeaver.Of(selected) : null;
            if (!beaver) throw new WorkshopException("Select a beaver in the town first. The window can stay open.");
            if (!kinds.Contains(StockBody.KindOf(beaver))) throw new WorkshopException("That isn't for this one: it is " + (Life.IsBot(beaver) ? "a bot." : Life.IsKit(beaver) ? "a kit." : "an adult."));
            return beaver;
        }

        private static BaseComponent One(string kind) => Life.Everybody.FirstOrDefault(one => StockBody.KindOf(one) == kind)
            ?? throw new WorkshopException($"The workshop reads the game's animations from a beaver in the town, and there is no {(kind == StockBody.Bot ? "bot" : kind == StockBody.Kit ? "kit" : "adult")} here.");

        /// <summary>The game's own body, to stand beside the new one and to be bent into a pose.</summary>
        internal StockBody Stock(string kind) => _stocks.TryGetValue(kind, out var stock) ? stock : _stocks[kind] = StockBody.Of(One(kind));

        // Poses

        internal void NewPose(string name) => Try(() =>
        {
            if (Mod == null) throw new WorkshopException("Choose a mod first, or make one.");
            if (WorkshopFiles.ProblemWithName(name) is { } problem) throw new WorkshopException(problem);
            var id = $"{Mod.Id}.{WorkshopFiles.OneWord(name)}";
            var path = WorkshopFiles.PoseFile(id);
            if (System.IO.File.Exists(At(path))) throw new WorkshopException($"There is an animation {id} already. Take another name.");
            Draft = PoseDraft.New(id);
            (PosePath, _savedPose) = (path, null);
            Say($"{id} is new. Drag a hand, a foot, the head, the body or the tail.");
        });

        internal void OpenPose(string path) => Try(() =>
        {
            Draft = PoseDraft.Open(System.IO.File.ReadAllText(At(path)));
            (PosePath, _savedPose) = (path, Draft.Text);
            Say(Draft.Read(out var problem) == null ? "The game would leave this file out: " + problem : "", problem != null);
        });

        internal void SavePose() => Try(() =>
        {
            if (Draft == null) return;
            if (Draft.Read(out var problem) == null) throw new WorkshopException("Not saved, because the game wouldn't take it: " + problem);
            if (IsPoseChanged) WorkshopFiles.Write(Mod.Folder, PosePath, Draft.Text);
            _savedPose = Draft.Text;
            Say($"Saved: {At(PosePath)}. From the next load of the town on it plays when its moment comes.");
        });

        /// <summary>Writes the small file that says when beavers do it.</summary>
        internal void SaveMoment(string when, float chance, float everyHours) => Try(() =>
        {
            if (Draft == null) return;
            var (path, text) = (WorkshopFiles.MomentFile(Draft.Id), WorkshopFiles.Moment(Draft.Id, when, chance, everyHours));
            var pose = Draft.Read(out var problem);
            if (pose == null || WorkshopFiles.RuleOf(text, pose, out problem) == null) throw new WorkshopException("Not saved, because the game wouldn't take it: " + problem);
            WorkshopFiles.Write(Mod.Folder, path, text);
            Say($"Saved: {At(path)}. It counts from the next load of the town on.");
        });

        /// <summary>The selected beaver, or so many near by, play it as it is now, also without saving.</summary>
        internal int PlayPose(int many) => Count(() =>
        {
            if (Draft == null) return 0;
            if (Draft.Read(out var problem) == null) throw new WorkshopException("It can't play: " + problem);
            var kinds = Draft.Age switch { "Bot" => new[] { StockBody.Bot }, "Kit" => new[] { StockBody.Kit }, "Adult" => new[] { StockBody.Adult }, _ => new[] { StockBody.Adult, StockBody.Kit } };
            StopPose();
            var who = (many == 1 ? new[] { Selected(kinds) } : Life.Everybody.Where(one => one.GameObject.activeInHierarchy && kinds.Contains(StockBody.KindOf(one)))).Where(one => _poser.CanPlay(KitBeaver.Of(one))).Take(many).ToList();
            const string nobody = "Nobody can play it now. A beaver inside a building, at a cart or in another animation can't, and one that isn't from Walking needs a beaver that stands still. Time must run, at x3 or slower.";
            if (who.Count == 0) throw new WorkshopException(nobody);
            // A beaver keeps the clips of each name, so every try has a name of its own. Nothing of it is saved.
            var trial = PoseDraft.Open(Draft.Text);
            trial.Say("Id", $"{Draft.Id}~{++_tries}");
            var motion = _poser.Add(trial.Read(out _));
            foreach (var one in who) if (_poser.Play(KitBeaver.Of(one), Owner, motion)) _players.Add(one);
            if (_players.Count == 0) throw new WorkshopException(nobody);
            Say($"{_players.Count} play it, as soon as it is made. Let time run.");
            return _players.Count;
        });

        internal void StopPose()
        {
            foreach (var one in _players) if (one && KitBeaver.Of(one) is { } beaver && _poser.PlayedBy(beaver) == Owner) _poser.Stop(beaver);
            _players.Clear();
        }
    }
}
