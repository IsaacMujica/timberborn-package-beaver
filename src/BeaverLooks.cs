using System;
using System.Collections.Generic;
using System.Linq;
using Timberborn.BaseComponentSystem;
using Timberborn.Beavers;
using Timberborn.BlueprintSystem;
using Timberborn.Bots;
using Timberborn.Carrying;
using Timberborn.CharacterModelSystem;
using Timberborn.Characters;
using Timberborn.Common;
using Timberborn.EntityNaming;
using Timberborn.EntitySystem;
using Timberborn.GameFactionSystem;
using Timberborn.MortalComponents;
using Timberborn.Persistence;
using Timberborn.Rendering;
using Timberborn.SelectionSystem;
using Timberborn.TemplateAttachmentSystem;
using Timberborn.TemplateSystem;
using Timberborn.WorkerOutfitSystem;
using Timberborn.WorkSystem;
using Timberborn.WorldPersistence;
using UnityEngine;

namespace BeaverKit
{
    /// <summary>The looks of one beaver, adult or kit, or of a bot.</summary>
    public sealed class BeaverLooks : BaseComponent, IAwakableComponent, IPostInitializableEntity, IDeletableEntity, IPersistentEntity, IChildhoodInfluenced, IDeadNeededComponent
    {
        private static readonly ComponentKey SaveKey = new ComponentKey("BeaverKit.Looks");
        private static readonly PropertyKey<string> SeedKey = new PropertyKey<string>("Seed");
        private static readonly PropertyKey<string> FurKey = new PropertyKey<string>("Fur");
        private static readonly ListKey<string> GivenKey = new ListKey<string>("Given");
        private static readonly int BaseMap = Shader.PropertyToID("_BaseMap");
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");

        private readonly LookBook _book;
        private readonly LookPainter _painter;
        private readonly FactionService _factionService;
        private readonly BodyShop _shop;
        private readonly FarHats _farHats;
        private readonly List<Given> _given = new List<Given>();
        private readonly List<SharedPaint> _sharedPaints = new List<SharedPaint>();
        private Worker _worker;
        private bool _kit;
        private bool _ready;
        private string _seed;
        private string _savedFur;
        private Texture _ownFur;
        private Texture _shownFur;
        private Renderer _furPart;
        private Color? _ownColor;
        private Vector3? _ownSize;
        private Spot _head, _back;
        private Renderer[] _skin;
        private Body _body;
        private readonly Dictionary<string, Body> _bodies = new Dictionary<string, Body>();

        public BeaverLooks(LookBook book, LookPainter painter, FactionService factionService, BodyShop shop, FarHats farHats)
        {
            _book = book;
            _painter = painter;
            _factionService = factionService;
            _shop = shop;
            _farHats = farHats;
        }

        internal IReadOnlyList<Given> Given => _given;

        internal Outcome Shown { get; private set; } = new Outcome();

        internal bool IsBot { get; private set; }

        internal string Seed => _seed ??= GetComponent<EntityComponent>().EntityId.ToString("N");

        public void Awake()
        {
            _worker = GetComponent<Worker>();
            _kit = GetComponent<Child>();
            IsBot = HasComponent<BotSpec>();
            // Before anything is hung on the bones.
            _skin = GameObject.GetComponentsInChildren<MeshRenderer>(true);
            // Kits have no bone for either.
            _head = new Spot(_kit ? null : GameObject.FindChildTransform("#Head"));
            _back = new Spot(_kit ? null : GameObject.FindChildTransform("#Backpack"));
        }

        /// <summary>The game makes a new beaver when a kit grows up, and calls this before anything is drawn.</summary>
        public void InfluenceByChildhood(Character child)
        {
            var before = child.GetComponent<BeaverLooks>();
            if (!before) return;
            _seed = before.Seed;
            // Another mod may have given a look to the new beaver already; that one is newer.
            _given.InsertRange(0, before._given.Where(old => _given.All(one => !_book.Replaces(one.Id, old.Id))).ToList());
            foreach (var given in _given) if (given.Until > 0) _book.WillEnd(given.Until);
        }

        /// <summary>After the game has put on its random fur and the beaver has its job.</summary>
        public void PostInitializeEntity()
        {
            _ready = true;
            _book.Join(this);
            GetComponent<NamedEntity>().EntityNameChanged += (_, _) =>
            {
                Show();
                // Once more after all others have heard of it: a mod that gives furs by name may come after us.
                _book.ShowAgain(this);
            };
            if (_worker)
            {
                _worker.GotEmployed += (_, _) => Show();
                _worker.GotUnemployed += (_, _) => Show();
            }

            var clothes = GetComponent<WorkerOutfitAttachmentVisualizer>();
            if (clothes) clothes.AttachmentsUpdated += (_, _) => WornChanged();
            // The outfit and the bag of haulers are two things of the game, and each changes by itself.
            var bag = GetComponent<BackpackCarrier>();
            if (bag) bag.BackpackChanged += (_, _) => WornChanged();
            Show();
            // A mod that saves furs itself puts its own on at the same moment, before us or after us.
            _book.ShowAgain(this);
        }

        public void DeleteEntity()
        {
            _ready = false;
            Photos.Current?.Forget(this);
            _book.Leave(this);
            _painter.GiveBack(this);
            if (_body != null) _shop.TakeOff(_body);
            _body = null;
            Wear(_head, null);
            Wear(_back, null);
            Glow(false);
        }

        internal void Give(string id, double until, bool picked)
        {
            // In a group the newest one replaces the one before it for good.
            _given.RemoveAll(one => _book.Replaces(id, one.Id));
            _given.Add(new Given { Id = id, Until = until, Picked = picked });
            if (until > 0) _book.WillEnd(until);
            Show();
            Looks.Tell(this);
        }

        internal bool Take(string id)
        {
            if (_given.RemoveAll(one => one.Id == id) == 0) return false;
            Show();
            Looks.Tell(this);
            return true;
        }

        internal void EndOld(double now)
        {
            var ended = _given.RemoveAll(one => one.Until > 0 && one.Until <= now);
            foreach (var given in _given) if (given.Until > 0) _book.WillEnd(given.Until);
            if (ended == 0) return;
            Show();
            Looks.Tell(this);
        }

        /// <summary>Works out what this beaver shows now, and changes only what is different.</summary>
        internal void Show()
        {
            if (!_ready || !_book.InUse && _shownFur == null && _head.Things.Count == 0 && _back.Things.Count == 0 && _body == null && _ownColor == null && _ownSize == null) return;
            try
            {
                KeepOwnFur();
                // A look that fails is left out of the next try. There are never more tries than looks.
                for (var tries = _book.All.Count; tries >= 0; tries--)
                {
                    Shown = LookRules.Decide(_book.All, _given, new Who(Seed, GetComponent<Character>().FirstName, Workplace, _kit, IsBot, KitBeaver.Of(this)?.Kind), KitSettings.IsOn);
                    if (ShowFur() && ShowWorn() && ShowBody()) break;
                }

                ShowShade();
                ShowSize();
                Photos.Current?.Renew(this);
            }
            catch (Exception error)
            {
                // Nothing here may stop a town from loading.
                Log.Problem($"looks of {Name} left as they are: {error}");
            }
        }

        private string Workplace => _worker && _worker.Workplace ? _worker.Workplace.GetComponent<TemplateSpec>().TemplateName : null;

        /// <summary>The game picks a new fur at every load. With the setting on, a beaver keeps the one it had.</summary>
        private void KeepOwnFur()
        {
            if (_ownFur)
            {
                // Another mod gave this beaver another fur since then, by its name for example. Marks go on that one now, and it is what comes back.
                var now = _furPart ? _furPart.sharedMaterial.GetTexture(BaseMap) : null;
                if (!now || now == (_shownFur ? _shownFur : _ownFur)) return;
                _ownFur = _shownFur = now;
                _savedFur = Furs.FirstOrDefault(fur => fur.Asset == now)?.Path;
                return;
            }

            // The same part that the game's CharacterMaterialModifier paints.
            _furPart = GetComponentInChildren<Renderer>(true);
            _ownFur = _furPart.sharedMaterial.GetTexture(BaseMap);
            if (IsBot || !KitSettings.KeepFur || _book.FurIsKeptByOther) return;
            var saved = Furs.FirstOrDefault(fur => fur.Path == _savedFur);
            if (saved != null) _ownFur = saved.Asset;
            else _savedFur = Furs.FirstOrDefault(fur => fur.Asset == _ownFur)?.Path;
        }

        private IEnumerable<AssetRef<Texture2D>> Furs => _kit ? _factionService.Current.ChildTextures : _factionService.Current.Textures;

        /// <summary>False when a look failed on the way.</summary>
        private bool ShowFur()
        {
            if (!_painter.TryPaint(this, _ownFur, Shown, _kit, out var picture)) return false;
            if (picture == _shownFur) return true;
            _shownFur = picture;
            if (picture != _ownFur) Patches.Use(typeof(OtherFurs));
            GetComponent<CharacterMaterialModifier>().SetTexture(BaseMap, picture);
            return true;
        }

        /// <summary>Somebody painted this beaver. If it wasn't us, its marks are gone.</summary>
        internal void HasNewFur(int property, Texture fur)
        {
            if (_ready && property == BaseMap && _shownFur && fur != _shownFur) _book.ShowAgain(this);
            if (_ready && property == BaseMap) Photos.Current?.Renew(this);
        }

        /// <summary>The game's own colour is remembered at the first change, and comes back when no look asks for another.</summary>
        private void ShowShade()
        {
            var shade = Shown.Shade?.Shade;
            if (shade == null && _ownColor == null) return;
            _ownColor ??= GetComponentInChildren<Renderer>(true).sharedMaterial.GetColor(BaseColor);
            GetComponent<CharacterMaterialModifier>().SetColor(BaseColor, _ownColor.Value * (shade ?? Color.white));
        }

        /// <summary>The game moves and turns the model but never scales it. Hats, tools and another body hang below it, so they follow.</summary>
        private void ShowSize()
        {
            var size = Shown.Size?.Size;
            if (size == null && _ownSize == null) return;
            var model = GetComponent<CharacterModel>().Model;
            _ownSize ??= model.localScale;
            model.localScale = _ownSize.Value * (size ?? 1f);
        }

        private void WornChanged()
        {
            ShowWorn();
            Photos.Current?.Renew(this);
        }

        /// <summary>The other body it wears now, if any.</summary>
        internal Body Body => _body;

        /// <summary>A hat too far from the player's camera isn't drawn, but for a picture it is.</summary>
        internal void ShowFarHat(Stack<Action> undo)
        {
            foreach (var hat in new[] { _head.Far, _back.Far })
            {
                if (hat == null || hat.State == FarHats.Near) continue;
                var state = hat.State;
                undo.Push(() => hat.Set(state));
                hat.Set(FarHats.Near);
            }
        }

        /// <summary>False when a look failed on the way.</summary>
        private bool ShowWorn() => ShowOn(_head, Shown.Hat, Shown.Hat?.Hat, "hat") && ShowOn(_back, Shown.Back, Shown.Back?.Back, "thing on the back");

        private bool ShowOn(Spot spot, Look look, Worn worn, string part)
        {
            if (spot.IsTaken) worn = null;
            // An attachment is shared by its name. A model belongs to its look, which also says where it sits.
            var wanted = worn == null ? null : worn.Attachment ?? "|" + look.Id;
            if (wanted != null && !spot.Things.ContainsKey(wanted))
            {
                try
                {
                    spot.Things.Add(wanted, worn.Attachment != null ? Attachment(worn.Attachment) : Model(worn, spot));
                }
                catch (Exception error)
                {
                    _book.Fail(look, part, error);
                    return false;
                }
            }

            foreach (var thing in spot.Things) thing.Value.Show(thing.Key == wanted);
            Wear(spot, wanted == null ? null : spot.Things[wanted].Transform);
            return true;
        }

        private void Wear(Spot spot, Transform thing)
        {
            if (spot.Far?.Thing == thing) return;
            if (spot.Far != null) _farHats.TakeOff(spot.Far);
            spot.Far = thing ? _farHats.PutOn(thing) : null;
        }

        private Thing Attachment(string id)
        {
            var thing = GetComponent<TemplateAttachments>().GetOrCreateAttachment(id);
            var visible = thing.GetVisibilityToggle();
            return new Thing(thing.Transform, show =>
            {
                if (visible.IsVisible == show) return;
                if (show) visible.Show();
                else visible.Hide();
            });
        }

        private Thing Model(Worn worn, Spot spot)
        {
            if (!spot.Bone) throw new InvalidOperationException("this body has no bone for it");
            var thing = MakeHeld(worn.Model, spot.Bone);
            thing.transform.SetLocalPositionAndRotation(worn.Position, Quaternion.Euler(worn.Rotation));
            thing.transform.localScale = Vector3.one * worn.Scale;
            return new Thing(thing.transform, show =>
            {
                if (thing.activeSelf == show) return;
                thing.SetActive(show);
                if (show) GetComponent<HighlightableObject>().UpdateColorAndHighlight();
            });
        }

        /// <summary>A model of a mod on this beaver, not shown yet.</summary>
        internal GameObject MakeHeld(string model, Transform parent)
        {
            var thing = _shop.MakeThing(model, parent);
            GetComponent<MaterialLightingRenderers>().CollectRenderers();
            Patches.Use(typeof(Glowing));
            _sharedPaints.Add(new SharedPaint(thing));
            return thing;
        }

        /// <summary>As the game does it for things on the bones: it lights them, and destroys their materials with the beaver.</summary>
        private void Adopt(GameObject thing)
        {
            GetComponent<EntityMaterials>().AddMaterials(thing);
            GetComponent<MaterialLightingRenderers>().CollectRenderers();
        }

        /// <summary>Before it is destroyed. The game walks through its list of materials each time it highlights the beaver, and stops at a part that is gone.</summary>
        private void Disown(GameObject thing)
        {
            var (all, its) = (GetComponent<EntityMaterials>(), new List<Material>());
            all.GetChildMaterials(thing.transform, its);
            foreach (var material in its) all.DestroyMaterial(material);
        }

        /// <summary>
        /// All hats of one file share their material, because with a copy for each beaver a town of a thousand has a thousand to draw one by one. Only
        /// while the game highlights a beaver does its hat need a colour of its own.
        /// </summary>
        internal void Glow(bool on)
        {
            if (_sharedPaints.Count == 0) return;
            var skin = on ? _skin.FirstOrDefault(part => part) : null;
            var color = skin && skin.sharedMaterial.HasProperty(EmissionColor) ? skin.sharedMaterial.GetColor(EmissionColor) : (Color?)null;
            foreach (var paint in _sharedPaints) paint.Set(color);
        }

        private bool ShowBody()
        {
            var look = Shown.Body;
            var wanted = look?.BodyFor(_kit);
            // Two looks may share a model and give it different pictures.
            var key = wanted == null ? null : look.Id;
            if (_body != null && (key == null || _bodies.GetValueOrDefault(key) != _body))
            {
                _shop.TakeOff(_body);
                _body = null;
            }

            if (key == null || _body != null) return true;
            try
            {
                if (!_bodies.TryGetValue(key, out var body)) _bodies[key] = body = MakeBody(look, wanted);
                _shop.Wear(body);
                _body = body;
                // A new model doesn't know yet that its beaver is selected.
                GetComponent<HighlightableObject>().UpdateColorAndHighlight();
                return true;
            }
            catch (Exception error)
            {
                _book.Fail(look, "body", error);
                return false;
            }
        }

        /// <summary>Takes off a body whose file has changed and throws it away. Show puts the new one on.</summary>
        internal void Undress(string path)
        {
            foreach (var (key, body) in _bodies.Where(one => one.Value.Path == path).ToList())
            {
                if (_body == body)
                {
                    _shop.TakeOff(body);
                    _body = null;
                }

                _bodies.Remove(key);
                if (!body.Thing) continue;
                Disown(body.Thing);
                // It goes only at the end of the frame, and the game's list of what to light mustn't have it then.
                body.Thing.transform.SetParent(null);
                GetComponent<MaterialLightingRenderers>().CollectRenderers();
                UnityEngine.Object.Destroy(body.Thing);
            }
        }

        private Body MakeBody(Look look, string path)
        {
            var model = GetComponent<CharacterModel>().Model;
            var body = _shop.Make(path, this, model, _skin.Where(part => part && part.transform.IsChildOf(model)).ToList(), _kit, _kit && look.KitBody == look.Body, look.BodyPicture != null);
            body.Appeared = () =>
            {
                GetComponent<HighlightableObject>().UpdateColorAndHighlight();
                Photos.Current?.Renew(this);
            };
            body.Failed = error =>
            {
                if (_body == body) _body = null;
                _book.Fail(look, "body", error);
                Show();
            };
            try
            {
                if (look.BodyPicture != null)
                {
                    var picture = look.BodyPicture(this);
                    if (!picture) throw new InvalidOperationException("it gave no picture");
                    foreach (var part in body.Thing.GetComponentsInChildren<Renderer>(true)) part.material.SetTexture(BaseMap, picture);
                }

                Adopt(body.Thing);
                return body;
            }
            catch
            {
                Disown(body.Thing);
                UnityEngine.Object.Destroy(body.Thing);
                throw;
            }
        }

        public void Save(IEntitySaver entitySaver)
        {
            // Only what can't be found out again.
            var grownUp = _seed != null && _seed != GetComponent<EntityComponent>().EntityId.ToString("N");
            if (!grownUp && _given.Count == 0 && _savedFur == null) return;
            var saver = entitySaver.GetComponent(SaveKey);
            if (grownUp) saver.Set(SeedKey, _seed);
            if (_savedFur != null) saver.Set(FurKey, _savedFur);
            if (_given.Count > 0) saver.Set(GivenKey, _given.Select(one => one.ToText()).ToList());
        }

        public void Load(IEntityLoader entityLoader)
        {
            if (!entityLoader.TryGetComponent(SaveKey, out var loader)) return;
            if (loader.Has(SeedKey)) _seed = loader.Get(SeedKey);
            if (loader.Has(FurKey)) _savedFur = loader.Get(FurKey);
            if (!loader.Has(GivenKey)) return;
            foreach (var given in loader.Get(GivenKey).Select(BeaverKit.Given.Read).Where(given => given != null))
            {
                if (_given.Any(one => one.Id == given.Id)) continue;
                _given.Add(given);
                if (given.Until > 0) _book.WillEnd(given.Until);
            }
        }

        /// <summary>The materials of a hat that belong to every hat of its kind, and the copies that take their place for a while.</summary>
        private sealed class SharedPaint
        {
            private readonly Renderer[] _parts;
            private readonly Material[][] _shared;
            private Material[][] _own;

            internal SharedPaint(GameObject thing)
            {
                _parts = thing.GetComponentsInChildren<Renderer>(true);
                _shared = _parts.Select(part => part.sharedMaterials).ToArray();
            }

            /// <summary>Null gives the shared ones back.</summary>
            internal void Set(Color? glow)
            {
                if (glow == null)
                {
                    if (_own == null) return;
                    for (var i = 0; i < _parts.Length; i++)
                    {
                        if (_parts[i]) _parts[i].sharedMaterials = _shared[i];
                        foreach (var material in _own[i]) UnityEngine.Object.Destroy(material);
                    }

                    _own = null;
                    return;
                }

                _own ??= _parts.Select(part => part ? part.materials : new Material[0]).ToArray();
                foreach (var material in _own.SelectMany(own => own)) material.SetColor(EmissionColor, glow.Value);
            }
        }

        /// <summary>A bone that carries one thing at a time.</summary>
        private sealed class Spot
        {
            internal readonly Transform Bone;
            internal readonly Dictionary<string, Thing> Things = new Dictionary<string, Thing>();
            internal FarHats.Worn Far;
            // What hangs on the bone by itself, before anything is put on.
            private readonly int _bare;

            internal Spot(Transform bone)
            {
                Bone = bone;
                _bare = bone ? bone.childCount : 0;
            }

            /// <summary>Something is there that is not ours: a job's hat or bag, also one from another mod or faction. It always wins.</summary>
            internal bool IsTaken
            {
                get
                {
                    if (!Bone) return false;
                    for (var i = _bare; i < Bone.childCount; i++)
                    {
                        var thing = Bone.GetChild(i);
                        if (thing.gameObject.activeSelf && Things.Values.All(ours => ours.Transform != thing)) return true;
                    }

                    return false;
                }
            }
        }

        private sealed class Thing
        {
            internal readonly Transform Transform;
            internal readonly Action<bool> Show;

            internal Thing(Transform transform, Action<bool> show)
            {
                Transform = transform;
                Show = show;
            }
        }
    }
}
