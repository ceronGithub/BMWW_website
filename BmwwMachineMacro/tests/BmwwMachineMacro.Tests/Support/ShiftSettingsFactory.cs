using System;
using BmwwMachineMacro.Core.Settings;

namespace BmwwMachineMacro.Tests.Support
{
    internal static class ShiftSettingsFactory
    {
        /// <summary>Morning 07:00 AM to 07:00 PM, Night 07:00 PM to 07:00 AM. No gap.</summary>
        public static ShiftSettings CreateWithoutGap()
        {
            return Create(7, 19, 19, 7);
        }

        /// <summary>Morning 06:00 AM to 02:00 PM, Night 10:00 PM to 06:00 AM. Gap from 2 PM to 10 PM.</summary>
        public static ShiftSettings CreateWithGap()
        {
            return Create(6, 14, 22, 6);
        }

        public static ShiftSettings Create(int morningStart, int morningEnd, int nightStart, int nightEnd)
        {
            return new ShiftSettings
            {
                Morning = new ShiftTime { Start = TimeSpan.FromHours(morningStart), End = TimeSpan.FromHours(morningEnd) },
                Night = new ShiftTime { Start = TimeSpan.FromHours(nightStart), End = TimeSpan.FromHours(nightEnd) }
            };
        }
    }
}
