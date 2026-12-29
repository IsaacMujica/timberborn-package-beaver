using System;
using System.Globalization;
using System.Linq;
using System.Text;
using Newtonsoft.Json.Linq;

namespace BeaverKit
{
    /// <summary>Writes files the way a person would: what is short stands on one line.</summary>
    internal static class Json
    {
        private const int Widest = 150;

        /// <summary>Without the many digits that a float gets on its way to text.</summary>
        internal static decimal Short(float number, int digits) => Math.Round((decimal)number, digits) / 1.000000000000000000000000000000000m;

        internal static string Write(JToken value)
        {
            var text = new StringBuilder();
            Add(text, value, "");
            return text.Append('\n').ToString();
        }

        private static void Add(StringBuilder text, JToken value, string before)
        {
            var line = Line(value);
            // The outermost brackets of a file always stand alone.
            if (!(value is JContainer { HasValues: true }) || before != "" && before.Length + line.Length <= Widest)
            {
                text.Append(line);
                return;
            }

            var (open, close) = value is JObject ? ('{', '}') : ('[', ']');
            var inner = before + "  ";
            text.Append(open);
            var first = true;
            foreach (var one in value.Children())
            {
                text.Append(first ? "\n" : ",\n").Append(inner);
                first = false;
                if (one is JProperty property)
                {
                    text.Append(new JValue(property.Name).ToString(Newtonsoft.Json.Formatting.None)).Append(": ");
                    Add(text, property.Value, inner);
                }
                else Add(text, one, inner);
            }

            text.Append('\n').Append(before).Append(close);
        }

        private static string Line(JToken value) => value switch
        {
            JObject { Count: 0 } => "{}",
            JObject all => "{ " + string.Join(", ", all.Properties().Select(one => new JValue(one.Name).ToString(Newtonsoft.Json.Formatting.None) + ": " + Line(one.Value))) + " }",
            JArray { Count: 0 } => "[]",
            JArray list => (list.All(one => one is JValue) ? "[" : "[ ") + string.Join(", ", list.Select(Line)) + (list.All(one => one is JValue) ? "]" : " ]"),
            JValue { Value: IFormattable number } when value.Type is JTokenType.Float or JTokenType.Integer => number.ToString(null, CultureInfo.InvariantCulture),
            _ => value.ToString(Newtonsoft.Json.Formatting.None)
        };
    }
}
