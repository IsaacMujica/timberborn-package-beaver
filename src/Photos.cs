using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Timberborn.BaseComponentSystem;
using Timberborn.BeaverContaminationSystem;
using Timberborn.CharacterModelSystem;
using Timberborn.Characters;
using Timberborn.Common;
using Timberborn.SingletonSystem;
using Timberborn.TimbermeshAnimations;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace BeaverKit
{
    /// <summary>
    /// The picture of a beaver or bot in the panel and in lists, taken from its own model: with its fur, marks, colour, hat and body. One is taken when the game first
    /// asks for it and again after the look has changed. For the moment of a picture the beaver stands still by itself on a layer that nobody uses; the town is drawn
    /// afterwards, so nobody notices. The player's camera sees that layer too, so nothing of ours may stay switched on after the picture.
    /// </summary>
    public sealed class Photos : ILoadableSingleton, IUpdatableSingleton, IUnloadableSingleton
    {
        internal const int Size = 128;
        /// <summary>64 KB each. Beavers beyond that keep the game's picture.</summary>
        private const int Most = 1000;
        private const int PerFrame = 2;
        private const float Again = 1f, Remembered = 60f;
        private static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");
        /// <summary>That of the game's own pictures, about.</summary>
        internal static readonly Color Behind = new Color(.13f, .21f, .19f, 1f);
        /// <summary>The game's sun and sky at noon, from its Sun blueprint: so the fur has the colour that the player sees in the town by day.</summary>
        private static readonly Color Sun = new Color(1f, .9625f, .85f), Sky = new Color(.624f, .631f, .973f), Side = Color.white, Ground = new Color(.283f, .227f, .371f);
        private const float SunPower = 1.1f;

        private readonly BodyShop _shop;
        private readonly Dictionary<BeaverLooks, Photo> _photos = new Dictionary<BeaverLooks, Photo>();
        private readonly List<BeaverLooks> _wanted = new List<BeaverLooks>();
        private Camera _camera;
        private Light _lamp;
        private Transform _scenery;
        private int _layer = -1, _frame, _taken;
        private BeaverLooks _sitter;
        private readonly List<UnityEngine.Object> _drawn = new List<UnityEngine.Object>();
        private bool _broken;

        public Photos(BodyShop shop) => _shop = shop;

        internal static Photos Current { get; private set; }

        internal string Report => $"{_photos.Count} photos, {_wanted.Count} wait{(_broken ? ", OFF after an error" : "")}";

        public void Load()
        {
            Current = this;
            KitSettings.Changed += OnSettings;
            OnSettings();
        }

        public void Unload()
        {
            KitSettings.Changed -= OnSettings;
            foreach (var photo in _photos.Values) photo.Destroy();
            _photos.Clear();
            _wanted.Clear();
            if (_camera) UnityEngine.Object.Destroy(_camera.gameObject);
            foreach (var thing in _drawn) UnityEngine.Object.Destroy(thing);
            _drawn.Clear();
            if (Current == this) Current = null;
        }

        private static void OnSettings()
        {
            if (KitSettings.Photos) Patches.Use(typeof(Badges));
        }

        /// <summary>The picture for the panel. `stock` is what the game would show, and it stays until there is a photo.</summary>
        internal Sprite Of(BeaverLooks beaver, Sprite stock)
        {
            if (_broken || !stock) return stock;
            if (!_photos.TryGetValue(beaver, out var photo))
            {
                if (_photos.Count >= Most) return stock;
                _photos.Add(beaver, photo = new Photo());
                photo.Copy(stock);
                _wanted.Add(beaver);
            }

            photo.Asked = Time.unscaledTime;
            if (photo.Stale && !_wanted.Contains(beaver)) _wanted.Add(beaver);
            // The one that the player has just clicked is there at once. A list of a whole town fills up over the next frames.
            if (photo.Stale && Time.unscaledTime >= photo.Next && Begin()) Take(beaver, photo);
            return photo.Sprite;
        }

        /// <summary>It looks different now.</summary>
        internal void Renew(BeaverLooks beaver)
        {
            // Taking a picture itself makes the game put hats on and off.
            if (beaver == _sitter || !_photos.TryGetValue(beaver, out var photo)) return;
            photo.Stale = true;
            if (Time.unscaledTime - photo.Asked < Remembered && !_wanted.Contains(beaver)) _wanted.Add(beaver);
        }

        internal void Forget(BeaverLooks beaver)
        {
            if (!_photos.Remove(beaver, out var photo)) return;
            _wanted.Remove(beaver);
            photo.Destroy();
        }

        public void UpdateSingleton()
        {
            for (var i = _wanted.Count - 1; i >= 0 && !_broken; i--)
            {
                var beaver = _wanted[i];
                if (!beaver || !_photos.TryGetValue(beaver, out var photo) || !photo.Stale)
                {
                    _wanted.RemoveAt(i);
                    continue;
                }

                if (!KitSettings.Photos || Time.unscaledTime < photo.Next) continue;
                if (!Begin()) return;
                if (Take(beaver, photo)) _wanted.RemoveAt(i);
            }
        }

        private bool Begin()
        {
            if (_frame != Time.frameCount) (_frame, _taken) = (Time.frameCount, 0);
            return _taken++ < PerFrame;
        }

        /// <summary>False when it isn't ready for a picture yet.</summary>
        private bool Take(BeaverLooks beaver, Photo photo)
        {
            photo.Next = Time.unscaledTime + Again;
            _sitter = beaver;
            try
            {
                if (!Shoot(beaver, photo)) return false;
                photo.Stale = false;
                photo.Taken++;
                return true;
            }
            catch (Exception error)
            {
                _broken = true;
                Log.Problem("photos of beavers are off until the next load, and the game's pictures stay: " + error);
                foreach (var one in _photos.Values) one.Destroy();
                _photos.Clear();
                _wanted.Clear();
                return false;
            }
            finally
            {
                _sitter = null;
            }
        }

        private bool Shoot(BeaverLooks beaver, Photo photo)
        {
            if (!beaver.GameObject.activeInHierarchy) return false;
            var model = beaver.GetComponent<CharacterModel>().Model;
            var undo = new Stack<Action>();
            try
            {
                Prepare(undo);
                if (!model.gameObject.activeSelf)
                {
                    // Inside a building.
                    undo.Push(() => model.gameObject.SetActive(false));
                    model.gameObject.SetActive(true);
                }

                if (!Stand(beaver, undo)) return false;
                beaver.ShowFarHat(undo);
                foreach (var part in model.GetComponentsInChildren<MeshRenderer>()) Alone(part, undo);
                var (middle, half) = Frame(beaver, model);
                // A little from the side, as the game's own pictures are drawn.
                var from = model.TransformDirection(new Vector3(-.43f, .06f, .9f)).normalized;
                var (place, size) = (model.TransformPoint(middle), half * model.lossyScale.y);
                _camera.orthographicSize = size;
                _scenery.localScale = new Vector3(size, size, 1f);
                _camera.transform.SetPositionAndRotation(place + 2f * from, Quaternion.LookRotation(-from, model.up));
                _camera.targetTexture = RenderTexture.GetTemporary(2 * Size, 2 * Size, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default);
                undo.Push(() =>
                {
                    var used = _camera.targetTexture;
                    _camera.targetTexture = null;
                    RenderTexture.ReleaseTemporary(used);
                });
                _scenery.gameObject.SetActive(true);
                try
                {
                    _camera.Render();
                }
                finally
                {
                    // Before anything else is undone: left on, wall and edge stand in the town, where the beaver was.
                    _scenery.gameObject.SetActive(false);
                }

                photo.Keep(_camera.targetTexture, Vector2.one, Vector2.zero);
                return true;
            }
            finally
            {
                while (undo.Count > 0) undo.Pop()();
            }
        }

        /// <summary>The light of the game's day, the same by day and by night.</summary>
        private void Prepare(Stack<Action> undo)
        {
            if (!_camera)
            {
                for (var i = 31; i > 7 && _layer < 0; i--) if (string.IsNullOrEmpty(LayerMask.LayerToName(i))) _layer = i;
                if (_layer < 0) throw new InvalidOperationException("no layer is free");
                var place = new GameObject("BeaverKit.Photos");
                _camera = place.AddComponent<Camera>();
                (_camera.enabled, _camera.orthographic, _camera.nearClipPlane, _camera.farClipPlane) = (false, true, .05f, 4f);
                (_camera.clearFlags, _camera.backgroundColor, _camera.cullingMask, _camera.allowHDR) = (CameraClearFlags.SolidColor, Behind, 1 << _layer, false);
                var lamp = new GameObject("BeaverKit.PhotoLamp");
                lamp.transform.SetParent(place.transform, false);
                // As the game's sun stands to the player's camera.
                lamp.transform.localRotation = Quaternion.Euler(45f, 40f, 0f);
                _lamp = lamp.AddComponent<Light>();
                (_lamp.type, _lamp.intensity, _lamp.color, _lamp.shadows, _lamp.enabled) = (LightType.Directional, SunPower, Sun, LightShadows.None, false);
                _scenery = new GameObject("BeaverKit.PhotoScenery").transform;
                _scenery.SetParent(place.transform, false);
                _scenery.gameObject.SetActive(false);
                Hang("PhotoBack", 3.9f, 0);
                Hang("PhotoEdge", .1f, 1);
            }

            foreach (var sun in UnityEngine.Object.FindObjectsOfType<Light>().Where(light => light.type == LightType.Directional && light.enabled && light != _lamp))
            {
                undo.Push(() => sun.enabled = true);
                sun.enabled = false;
            }

            Finish.Copy(Camera.main, _camera);
            undo.Push(() => _lamp.enabled = false);
            _lamp.enabled = true;
            var (fog, mode, mirror) = (RenderSettings.fog, RenderSettings.ambientMode, RenderSettings.reflectionIntensity);
            var (sky, side, ground) = (RenderSettings.ambientSkyColor, RenderSettings.ambientEquatorColor, RenderSettings.ambientGroundColor);
            undo.Push(() =>
            {
                (RenderSettings.fog, RenderSettings.ambientMode, RenderSettings.reflectionIntensity) = (fog, mode, mirror);
                (RenderSettings.ambientSkyColor, RenderSettings.ambientEquatorColor, RenderSettings.ambientGroundColor) = (sky, side, ground);
            });
            (RenderSettings.fog, RenderSettings.ambientMode, RenderSettings.reflectionIntensity) = (false, AmbientMode.Trilight, 1f);
            (RenderSettings.ambientSkyColor, RenderSettings.ambientEquatorColor, RenderSettings.ambientGroundColor) = (Sky, Side, Ground);
        }

        /// <summary>One of our own two drawings, as large as the photo: the painted wall behind the beaver, or the rough edge in front of it.</summary>
        private void Hang(string name, float distance, int order)
        {
            var picture = new Texture2D(2, 2, TextureFormat.RGBA32, false) { name = "BeaverKit." + name, wrapMode = TextureWrapMode.Clamp };
            _drawn.Add(picture);
            using (var file = typeof(Photos).Assembly.GetManifestResourceStream(name + ".png") ?? throw new InvalidOperationException(name + ".png is missing"))
            {
                var bytes = new byte[file.Length];
                for (int at = 0, read; at < bytes.Length; at += read) if ((read = file.Read(bytes, at, bytes.Length - at)) == 0) throw new InvalidOperationException(name + ".png is cut off");
                if (!picture.LoadImage(bytes, true)) throw new InvalidOperationException(name + ".png can't be read");
            }

            // Two units wide, as the view is with a half height of one.
            var sprite = Sprite.Create(picture, new Rect(0f, 0f, picture.width, picture.height), new Vector2(.5f, .5f), picture.width / 2f, 0, SpriteMeshType.FullRect);
            _drawn.Add(sprite);
            var thing = new GameObject("BeaverKit." + name) { layer = _layer };
            thing.transform.SetParent(_scenery, false);
            thing.transform.localPosition = new Vector3(0f, 0f, distance);
            var shown = thing.AddComponent<SpriteRenderer>();
            (shown.sprite, shown.sortingOrder) = (sprite, order);
        }

        /// <summary>
        /// Whatever it does, it stands for its picture. In the same frame the game's animator takes up again what it played, at the same moment of it.
        /// False while a body from a file is still being made.
        /// </summary>
        private bool Stand(BeaverLooks beaver, Stack<Action> undo)
        {
            var leader = BodyShop.Clips.LeaderOf(beaver);
            var standing = StockBody.KindOf(beaver) + "_idle";
            var before = leader.AnimationName;
            if (before != null && BodyShop.Clips.Of(leader).Contains(standing))
            {
                var (looped, time) = (BodyShop.Clips.IsLooped(leader), leader.Time);
                undo.Push(() =>
                {
                    leader.Play(before, looped);
                    leader.SetTime(time);
                    _shop.Keep(beaver.Body);
                });
                leader.Play(standing);
                leader.SetTime(0f);
            }

            return _shop.Keep(beaver.Body);
        }

        /// <summary>Only our camera sees it, not lit up by the player's selection, and drawn also when the town leaves it out for being far.</summary>
        private void Alone(MeshRenderer part, Stack<Action> undo)
        {
            var thing = part.gameObject;
            var (layer, mask) = (thing.layer, part.renderingLayerMask);
            undo.Push(() => (thing.layer, part.renderingLayerMask) = (layer, mask));
            (thing.layer, part.renderingLayerMask) = (_layer, 1u);
            foreach (var material in part.sharedMaterials)
            {
                if (!material || !material.HasProperty(EmissionColor)) continue;
                var glow = material.GetColor(EmissionColor);
                if (glow.maxColorComponent <= 0f) continue;
                undo.Push(() => material.SetColor(EmissionColor, glow));
                material.SetColor(EmissionColor, Color.black);
            }
        }

        /// <summary>Head and shoulders with room for a hat, in the space of the model: the middle, and half the height.</summary>
        internal static (Vector3 Middle, float Half) Frame(BeaverLooks beaver, Transform model)
        {
            if (beaver.Body?.Glb is { } body)
            {
                var (top, wide) = body.Head;
                return (new Vector3(top.x, top.y - .075f * wide, top.z - .03f * wide), .2f * wide);
            }

            // By the game's own kit in the first frame of its standing. It has no bone for the head.
            if (Life.IsKit(beaver)) return (new Vector3(.02f, .25f, .05f), .125f);
            var bone = beaver.GameObject.FindChildTransform("#Head");
            var head = bone ? model.InverseTransformPoint(bone.position) : new Vector3(.02f, .53f, .1f);
            return (new Vector3(head.x / 2f, head.y - .078f, head.z - .04f), .2f);
        }

        private sealed class Photo
        {
            private readonly Texture2D _picture = new Texture2D(Size, Size, TextureFormat.RGBA32, false) { name = "BeaverKit.Photo", wrapMode = TextureWrapMode.Clamp };
            internal bool Stale = true;
            internal float Asked, Next;
            internal int Taken;

            internal Photo() => Sprite = Sprite.Create(_picture, new Rect(0f, 0f, Size, Size), new Vector2(.5f, .5f), 100f, 0, SpriteMeshType.FullRect);

            internal Sprite Sprite { get; }

            /// <summary>The game's picture may be a part of a larger one.</summary>
            internal void Copy(Sprite stock)
            {
                // Unity doesn't tell the place of a tightly packed one, and then it is seen for a moment only.
                if (stock.packed && stock.packingMode == SpritePackingMode.Tight) return;
                var (whole, part) = (stock.texture, stock.textureRect);
                Keep(whole, new Vector2(part.width / whole.width, part.height / whole.height), new Vector2(part.x / whole.width, part.y / whole.height));
            }

            /// <summary>All on the graphics card, so nothing waits for it.</summary>
            internal void Keep(Texture from, Vector2 scale, Vector2 offset)
            {
                var before = RenderTexture.active;
                var small = RenderTexture.GetTemporary(Size, Size, 0, QualitySettings.activeColorSpace == ColorSpace.Linear ? GraphicsFormat.R8G8B8A8_SRGB : GraphicsFormat.R8G8B8A8_UNorm);
                try
                {
                    Graphics.Blit(from, small, scale, offset);
                    Graphics.CopyTexture(small, _picture);
                }
                finally
                {
                    RenderTexture.active = before;
                    RenderTexture.ReleaseTemporary(small);
                }
            }

            internal void Destroy()
            {
                UnityEngine.Object.Destroy(Sprite);
                UnityEngine.Object.Destroy(_picture);
            }
        }

        /// <summary>The town's picture goes through one more step, with the player's brightness in it, and so does the photo. The part of Unity that does it isn't referenced here.</summary>
        private static class Finish
        {
            private static readonly Type Data = AccessTools.TypeByName("UnityEngine.Rendering.Universal.UniversalAdditionalCameraData");
            private static readonly string[] Same = { "renderPostProcessing", "volumeLayerMask", "volumeTrigger", "dithering" };

            internal static void Copy(Camera from, Camera to)
            {
                if (Data == null || !from || !(from.GetComponent(Data) is { } town) || !town) return;
                var ours = to.GetComponent(Data);
                if (!ours) ours = to.gameObject.AddComponent(Data);
                foreach (var name in Same)
                {
                    var property = AccessTools.Property(Data, name);
                    if (property != null) property.SetValue(ours, property.GetValue(town));
                }
            }
        }

        /// <summary>Both classes are internal, so they are looked up by name.</summary>
        internal static class Badges
        {
            [HarmonyPatch]
            private static class Beavers
            {
                private static System.Reflection.MethodBase TargetMethod() => Portraits.Target();

                // After a mod's own portrait has been put in, see Portraits.
                [HarmonyPriority(Priority.Low)]
                private static void Postfix(BaseComponent __instance, ref Sprite __result) => Choose(__instance, ref __result);
            }

            [HarmonyPatch]
            private static class Bots
            {
                private static System.Reflection.MethodBase TargetMethod() => AccessTools.Method(Type.GetType("Timberborn.BotsUI.BotEntityBadge, Timberborn.BotsUI", true), "GetEntityAvatar");

                private static void Postfix(BaseComponent __instance, ref Sprite __result) => Choose(__instance, ref __result);
            }

            private static void Choose(BaseComponent one, ref Sprite picture)
            {
                if (!KitSettings.Photos || Current == null) return;
                var looks = one.GetComponent<BeaverLooks>();
                // A mod's own portrait counts more. A sick beaver keeps the game's green picture: the player has to see it.
                if (!looks || looks.Shown.Portrait != null || !one.GetComponent<Character>().Alive || one.GetComponent<Contaminable>() is { } sick && sick && sick.IsContaminated) return;
                picture = Current.Of(looks, picture);
            }
        }
    }
}
