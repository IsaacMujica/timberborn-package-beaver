using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Timberborn.BaseComponentSystem;
using UnityEngine;

namespace BeaverKit
{
    /// <summary>One look: who gets it, and what it shows. It may have several parts, and each part is shared by its own rule.</summary>
    internal sealed class Look : Audience
    {
        internal const float UsualDyeStrength = .38f;
        internal const float SmallestSize = .8f, LargestSize = 1.2f;

        /// <summary>The mod whose file it came from, for the log.</summary>
        internal string Source = "";
        internal string Group;
        internal int Priority;
        internal int MarkOrder;

        /// <summary>The pictures get the beaver that needs them first. Beavers of the same age share the answer.</summary>
        internal Func<BaseComponent, Texture> Fur, KitFur, Mark, KitMark;
        internal Func<Sprite> Portrait, KitPortrait;
        internal Color? Dye;
        /// <summary>Multiplied into the fur by the graphics card, so it needs no picture.</summary>
        internal Color? Shade;
        /// <summary>1 is the game's own size.</summary>
        internal float? Size;
        /// <summary>The largest side of the picture drawn for this mark or dye.</summary>
        internal int PictureSize = LookPainter.Largest;
        internal Worn Hat, Back;
        /// <summary>Paths of files with a model in them.</summary>
        internal string Body, KitBody;
        internal Func<BaseComponent, Texture> BodyPicture;
        /// <summary>Set after an error, until the next load.</summary>
        internal bool Broken;
        /// <summary>Its mod hides it for now.</summary>
        internal bool Hidden;

        internal bool HasFur(bool kit) => (kit ? KitFur : Fur) != null;

        internal bool HasHat => Hat != null;

        internal bool HasBack => Back != null;

        internal string BodyFor(bool kit) => kit ? KitBody : Body;

        internal bool HasMark(bool kit) => (kit ? KitMark : Mark) != null;

        internal bool HasPortrait(bool kit) => (kit ? KitPortrait : Portrait) != null;

        /// <summary>Null, with the reason, when the file asks for something that can't be. A look for another faction gives null without a reason.</summary>
        internal static Look From(BeaverLookSpec spec, string faction, Func<string, Texture> picture, Func<string, Sprite> sprite, out string problem)
        {
            problem = null;
            var factions = BotKinds.FactionsOf(spec, spec.Factions);
            if (factions.Count > 0 && !factions.Contains(faction)) return null;
            var (id, kinds) = BotKinds.Of(spec, spec.Id, spec.Kinds);
            problem = ProblemWithId(id);
            if (problem != null) return null;
            Color? dye = null;
            if (!string.IsNullOrEmpty(spec.Dye))
            {
                if (!TryColor(spec.Dye, spec.DyeStrength ?? UsualDyeStrength, out var color))
                {
                    problem = $"Dye \"{spec.Dye}\" is not a colour like #2E80D1";
                    return null;
                }

                dye = color;
            }

            Color? shade = null;
            if (!string.IsNullOrEmpty(spec.Shade))
            {
                if (!TryColor(spec.Shade, 1f, out var color))
                {
                    problem = $"Shade \"{spec.Shade}\" is not a colour like #D8C8B8";
                    return null;
                }

                shade = color;
            }

            var look = new Look
            {
                Group = Text(spec.Group),
                Priority = spec.Priority,
                MarkOrder = spec.MarkOrder,
                Fur = Picture(spec.Fur),
                KitFur = Picture(spec.KitFur),
                Mark = Picture(spec.Mark),
                // A pattern without a clear place, like freckles, fits both bodies.
                KitMark = Picture(spec.KitMark) ?? Picture(spec.Mark),
                Dye = dye,
                Shade = shade,
                Size = spec.Size,
                PictureSize = spec.PictureSize ?? LookPainter.Largest,
                Hat = Worn.From(spec.Hat, spec.HatModel, spec.HatPosition, spec.HatRotation, spec.HatScale),
                Back = Worn.From(spec.Back, spec.BackModel, spec.BackPosition, spec.BackRotation, spec.BackScale),
                Body = Text(spec.Body),
                KitBody = Text(spec.KitBody),
                BodyPicture = Picture(spec.BodyPicture),
                Portrait = Face(spec.Portrait),
                KitPortrait = Face(spec.KitPortrait)
            };
            // An empty list in a file has no array behind it.
            problem = look.Read(id, spec.Age, spec.Chance, spec.Names.IsDefault ? null : spec.Names, spec.Workplaces.IsDefault ? null : spec.Workplaces, spec.NoJob, 0f, kinds);
            problem ??= Worn.ProblemWith("Hat", spec.Hat, spec.HatModel, spec.HatScale) ?? Worn.ProblemWith("Back", spec.Back, spec.BackModel, spec.BackScale);
            if (problem == null && look.Size is { } size && !(size >= SmallestSize && size <= LargestSize)) problem = "Size is not between 0.8 and 1.2";
            if (problem == null && (look.PictureSize < LookPainter.Smallest || look.PictureSize > LookPainter.Largest)) problem = "PictureSize is not between 256 and 1024";
            if (problem != null) return null;
            if (look.Fur == null && look.KitFur == null && look.Mark == null && look.KitMark == null && look.Dye == null && look.Shade == null && look.Size == null && !look.HasHat && !look.HasBack && look.Body == null && look.KitBody == null
                && look.Portrait == null && look.KitPortrait == null)
            {
                problem = "it shows nothing: no Fur, Mark, Dye, Shade, Size, Hat, Back, Body or Portrait";
                return null;
            }

            return look;

            Func<BaseComponent, Texture> Picture(string path) => string.IsNullOrEmpty(path) ? null : _ => picture(path);
            Func<Sprite> Face(string path) => string.IsNullOrEmpty(path) ? (Func<Sprite>)null : () => sprite(path);
        }

        /// <summary>Ids are saved with a sign between them, so that sign can't be in one.</summary>
        internal static string ProblemWithId(string id) =>
            string.IsNullOrWhiteSpace(id) ? "it has no Id" : id.IndexOf(Given.Between) >= 0 ? $"its Id has a {Given.Between} in it" : null;

        internal static bool TryColor(string text, float strength, out Color color)
        {
            color = default;
            if (text.Length != 7 || text[0] != '#' || !int.TryParse(text.Substring(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var value)) return false;
            color = new Color((value >> 16) / 255f, (value >> 8 & 255) / 255f, (value & 255) / 255f, Math.Clamp(strength, 0f, 1f));
            return true;
        }

        private static string Text(string text) => string.IsNullOrEmpty(text) ? null : text;
    }

    /// <summary>Something on the head or on the back: an attachment of the game's kind, or a file with a model and where it sits.</summary>
    internal sealed class Worn
    {
        internal string Attachment, Model;
        internal Vector3 Position, Rotation;
        internal float Scale = 1f;

        internal static Worn From(string attachment, string model, Vector3 position, Vector3 rotation, float? scale) =>
            string.IsNullOrEmpty(attachment) && string.IsNullOrEmpty(model) ? null
            : new Worn { Attachment = string.IsNullOrEmpty(attachment) ? null : attachment, Model = model, Position = position, Rotation = rotation, Scale = scale ?? 1f };

        internal static string ProblemWith(string name, string attachment, string model, float? scale) =>
            !string.IsNullOrEmpty(attachment) && !string.IsNullOrEmpty(model) ? $"{name} and {name}Model can't both be there" : scale <= 0f ? name + "Scale is not above 0" : null;
    }

    /// <summary>A look that code or the player gave to one beaver. The save keeps it, also while the mod it belongs to is missing.</summary>
    internal sealed class Given
    {
        internal const char Between = '|';

        internal string Id;
        /// <summary>The day it ends, or 0 when it stays.</summary>
        internal double Until;
        /// <summary>The player chose it, so it comes before every rule.</summary>
        internal bool Picked;

        internal string ToText() => string.Join(Between.ToString(), Id, Until.ToString("R", CultureInfo.InvariantCulture), Picked ? "1" : "0");

        /// <summary>Null when the text can't be read.</summary>
        internal static Given Read(string text)
        {
            var parts = text.Split(Between);
            if (parts.Length < 3 || parts[0] == "" || !double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var until) || double.IsNaN(until)) return null;
            return new Given { Id = parts[0], Until = until, Picked = parts[2] == "1" };
        }
    }
}
