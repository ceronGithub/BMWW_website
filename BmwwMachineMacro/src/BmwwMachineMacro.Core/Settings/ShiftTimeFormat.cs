using System;
using System.Globalization;

namespace BmwwMachineMacro.Core.Settings
{
    /// <summary>
    /// Reads and writes shift times in the locked format hh:mm:ss AM/PM
    /// (spec A1, section 2). The format never depends on the regional settings.
    /// </summary>
    public static class ShiftTimeFormat
    {
        /// <summary>The format pattern, for example 07:30:00 AM.</summary>
        public const string Pattern = "hh:mm:ss tt";

        private static readonly DateTime ReferenceDate = new DateTime(2000, 1, 1);

        /// <summary>Reads a shift time from text.</summary>
        /// <param name="text">The text, for example 07:30:00 AM.</param>
        /// <param name="value">The time of day when the text is valid; otherwise zero.</param>
        /// <returns>True when the text is in the format hh:mm:ss AM/PM.</returns>
        public static bool TryParse(string text, out TimeSpan value)
        {
            value = TimeSpan.Zero;

            if (string.IsNullOrWhiteSpace(text))
            {
                return false;
            }

            DateTime parsed;
            bool isValid = DateTime.TryParseExact(
                text.Trim(),
                Pattern,
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out parsed);

            if (isValid)
            {
                value = parsed.TimeOfDay;
            }

            return isValid;
        }

        /// <summary>Writes a time of day in the format hh:mm:ss AM/PM.</summary>
        /// <param name="value">A time of day (from 00:00:00 up to, not including, 24 hours).</param>
        /// <returns>The text, for example 07:30:00 PM.</returns>
        public static string Format(TimeSpan value)
        {
            return ReferenceDate.Add(value).ToString(Pattern, CultureInfo.InvariantCulture);
        }
    }
}
