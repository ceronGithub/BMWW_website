using System;
using System.Globalization;

namespace BmwwMachineMacro.Core.Shifts
{
    /// <summary>
    /// Builds the shift folder name (spec A1, sections 2 and 7): yyyy-mm-dd_morning or
    /// yyyy-mm-dd_night. The date is the date the shift STARTED, so 11:30 PM of 11/26 and
    /// 2:00 AM of 11/27 are both in 2026-11-26_night.
    /// </summary>
    public static class ShiftFolderName
    {
        private const string DateFormat = "yyyy-MM-dd";
        private const string MorningSuffix = "_morning";
        private const string NightSuffix = "_night";

        /// <summary>Builds the folder name of a shift.</summary>
        /// <param name="period">The shift.</param>
        /// <returns>The folder name, for example 2026-11-26_night.</returns>
        public static string Build(ShiftPeriod period)
        {
            if (period == null)
            {
                throw new ArgumentNullException(nameof(period));
            }

            string suffix = period.Kind == ShiftKind.Morning ? MorningSuffix : NightSuffix;
            return period.Start.ToString(DateFormat, CultureInfo.InvariantCulture) + suffix;
        }
    }
}
