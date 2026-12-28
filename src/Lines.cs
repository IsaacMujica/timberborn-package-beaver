using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace BeaverKit
{
    /// <summary>Texts in one line of the save, with tabs between them. A tab or a new line inside a text stays readable.</summary>
    internal static class Lines
    {
        internal static string Join(params string[] parts) => string.Join("\t", parts.Select(Escape));

        internal static List<string> Split(string line) => line.Split('\t').Select(Unescape).ToList();

        internal static string Number(double value) => value.ToString("R", CultureInfo.InvariantCulture);

        /// <summary>0 when the text can't be read.</summary>
        internal static double Number(string text) =>
            double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && !double.IsNaN(value) && !double.IsInfinity(value) ? value : 0;

        private static string Escape(string text) =>
            text == null ? "" : text.Replace("\\", "\\\\").Replace("\t", "\\t").Replace("\n", "\\n").Replace("\r", "\\r");

        private static string Unescape(string text)
        {
            if (text.IndexOf('\\') < 0) return text;
            var made = new StringBuilder(text.Length);
            for (var i = 0; i < text.Length; i++)
            {
                if (text[i] != '\\' || i + 1 == text.Length)
                {
                    made.Append(text[i]);
                    continue;
                }

                var sign = text[++i];
                made.Append(sign switch { 't' => '\t', 'n' => '\n', 'r' => '\r', _ => sign });
            }

            return made.ToString();
        }
    }
}
