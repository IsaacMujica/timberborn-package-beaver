using System;
using System.Collections.Generic;
using System.Linq;
using Timberborn.SingletonSystem;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BeaverKit
{
    /// <summary>
    /// Draws fur, marks and dye into one picture on the graphics card, because the game's fur has no free layer for them. Beavers that look
    /// the same share it. A picture that nobody wears any more makes room when the limit is reached; after that, new ones are drawn smaller.
    /// </summary>
    public sealed class LookPainter : IUnloadableSingleton
    {
        internal const int Largest = 1024;
        internal const int Smallest = 256;

        private readonly LookBook _book;
        private readonly Dictionary<string, Picture> _drawn = new Dictionary<string, Picture>();
        private readonly Dictionary<BeaverLooks, Picture> _worn = new Dictionary<BeaverLooks, Picture>();
        private readonly Dictionary<(Look, string, int), Texture> _asked = new Dictionary<(Look, string, int), Texture>();
        private bool _saidSmaller;

        public LookPainter(LookBook book) => _book = book;

        internal string Report => $"{_drawn.Count} pictures drawn, {_worn.Values.Distinct().Count()} in use, {Used / 1048576f:0} of {KitSettings.MemoryLimit} MB";

        private long Used => _drawn.Values.Sum(picture => picture.Bytes);

        /// <summary>False when a look failed. It is switched off then, and the caller decides again without it.</summary>
        internal bool TryPaint(BeaverLooks beaver, Texture own, Outcome looks, bool kit, out Texture result)
        {
            result = own;
            if (looks.Fur != null && !TryAsk(looks.Fur, Looks.Fur, kit, beaver, kit ? looks.Fur.KitFur : looks.Fur.Fur, out result)) return false;
            var marks = new List<Texture>();
            foreach (var look in looks.Marks)
            {
                if (!TryAsk(look, Looks.Marks, kit, beaver, kit ? look.KitMark : look.Mark, out var mark)) return false;
                marks.Add(mark);
            }

            if (marks.Count == 0 && looks.Dye == null)
            {
                // Nothing on top, so the fur's own picture will do.
                GiveBack(beaver);
                return true;
            }

            // The sharpest wish counts, so a mark never gets coarser because of another one.
            var largest = looks.Marks.Append(looks.Dye).Max(look => look?.PictureSize ?? 0);
            // The pictures themselves are in the key: a mod may add a look again with another picture.
            var key = $"{result.GetInstanceID()}/{string.Join(",", marks.Select(mark => mark.GetInstanceID()))}/{looks.Dye?.Dye}/{largest}";
            if (!_drawn.TryGetValue(key, out var picture) || !picture.Drawing.IsCreated())
            {
                if (picture != null) Destroy(key);
                GiveBack(beaver);
                picture = new Picture(Draw(result, marks, looks.Dye?.Dye, largest));
                _drawn[key] = picture;
            }

            _worn[beaver] = picture;
            result = picture.Drawing;
            return true;
        }

        internal void GiveBack(BeaverLooks beaver) => _worn.Remove(beaver);

        public void Unload()
        {
            foreach (var picture in _drawn.Values) if (picture.Drawing) Object.Destroy(picture.Drawing);
            _drawn.Clear();
            _worn.Clear();
            _asked.Clear();
        }

        /// <summary>Each look is asked once for each age. Its picture stays the mod's own, so it is never destroyed here.</summary>
        private bool TryAsk(Look look, string part, bool kit, BeaverLooks beaver, Func<Timberborn.BaseComponentSystem.BaseComponent, Texture> make, out Texture picture)
        {
            // A bot's body has another place for everything, so it gets an answer of its own.
            var age = beaver.IsBot ? 2 : kit ? 1 : 0;
            if (_asked.TryGetValue((look, part, age), out picture) && picture) return true;
            try
            {
                picture = make(beaver);
                if (!picture) throw new InvalidOperationException("it gave no picture");
                _asked[(look, part, age)] = picture;
                return true;
            }
            catch (Exception error)
            {
                _book.Fail(look, part, error);
                return false;
            }
        }

        private RenderTexture Draw(Texture fur, List<Texture> marks, Color? dye, int largest)
        {
            var (width, height) = Size(fur, largest);
            var picture = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default)
            {
                name = "BeaverKit " + fur.name, useMipMap = true, autoGenerateMips = false, wrapMode = fur.wrapMode, filterMode = fur.filterMode, anisoLevel = fur.anisoLevel
            };
            var before = RenderTexture.active;
            Graphics.Blit(fur, picture);
            RenderTexture.active = picture;
            GL.PushMatrix();
            try
            {
                GL.LoadPixelMatrix(0, width, height, 0);
                var all = new Rect(0, 0, width, height);
                var whole = new Rect(0, 0, 1, 1);
                // Unity's own picture drawing doubles the colour, so half of it means unchanged.
                foreach (var mark in marks) Graphics.DrawTexture(all, mark, whole, 0, 0, 0, 0, new Color(.5f, .5f, .5f, .5f));
                if (dye != null) Graphics.DrawTexture(all, Texture2D.whiteTexture, whole, 0, 0, 0, 0, dye.Value * .5f);
            }
            finally
            {
                GL.PopMatrix();
                RenderTexture.active = before;
            }

            picture.GenerateMips();
            return picture;
        }

        /// <summary>As large as the fur, up to `largest`, while there is room.</summary>
        private (int, int) Size(Texture fur, int largest)
        {
            int width = fur.width, height = fur.height;
            while (Math.Max(width, height) > largest) (width, height) = Half(width, height);
            var limit = KitSettings.MemoryLimit * 1048576L;
            if (Used + Bytes(width, height) > limit)
            {
                var worn = new HashSet<Picture>(_worn.Values);
                foreach (var key in _drawn.Where(one => !worn.Contains(one.Value)).Select(one => one.Key).ToList()) Destroy(key);
            }

            var used = Used;
            while (used + Bytes(width, height) > limit && Math.Max(width, height) > Smallest)
            {
                (width, height) = Half(width, height);
                if (!_saidSmaller) Log.Write($"the limit of {KitSettings.MemoryLimit} MB for beaver pictures is reached, so new ones are drawn smaller");
                _saidSmaller = true;
            }

            return (width, height);
        }

        private void Destroy(string key)
        {
            if (_drawn[key].Drawing) Object.Destroy(_drawn[key].Drawing);
            _drawn.Remove(key);
        }

        private static (int, int) Half(int width, int height) => (Math.Max(1, width / 2), Math.Max(1, height / 2));

        /// <summary>Four bytes a point, and a third more for the smaller copies used from far away.</summary>
        private static long Bytes(int width, int height) => width * height * 4L * 4 / 3;

        private sealed class Picture
        {
            internal readonly RenderTexture Drawing;
            internal readonly long Bytes;

            internal Picture(RenderTexture drawing)
            {
                Drawing = drawing;
                Bytes = LookPainter.Bytes(drawing.width, drawing.height);
            }
        }
    }
}
