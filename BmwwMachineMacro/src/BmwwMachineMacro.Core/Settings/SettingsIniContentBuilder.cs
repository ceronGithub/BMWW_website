using System;
using System.Globalization;
using System.Text;

namespace BmwwMachineMacro.Core.Settings
{
    /// <summary>
    /// Builds the text of settings.ini from valid settings (spec A1, section 8).
    /// Format: one "key=value" line per key, 16 lines, lines end with CR LF, no sections.
    /// Shift times are written in the same format as the Settings screen (hh:mm:ss AM/PM).
    /// </summary>
    public sealed class SettingsIniContentBuilder
    {
        private const string NewLine = "\r\n";

        /// <summary>Builds the text.</summary>
        /// <param name="settings">Settings that passed SettingsInputValidator and whose paths are connected.</param>
        /// <param name="shiftFolder">Name of the current shift folder, for example 2026-11-26_night.</param>
        /// <returns>The full text of settings.ini.</returns>
        /// <exception cref="ArgumentException">A value is missing, or has a line break.</exception>
        public string Build(MachineSettings settings, string shiftFolder)
        {
            if (settings == null)
            {
                throw new ArgumentNullException(nameof(settings));
            }

            var builder = new StringBuilder();

            AddLine(builder, SettingsIniKeys.ServerPath, settings.Paths.ServerPath);
            AddLine(builder, SettingsIniKeys.DataSource1, settings.Paths.DataSource1);
            AddLine(builder, SettingsIniKeys.DataSource2, settings.Paths.DataSource2);
            AddLine(builder, SettingsIniKeys.DataSource3, settings.Paths.DataSource3);
            AddLine(builder, SettingsIniKeys.SavingPath, settings.Paths.SavingPath);
            AddLine(builder, SettingsIniKeys.MachineName, settings.MachineName);
            AddLine(builder, SettingsIniKeys.MorningStart, FormatTime(settings.Shifts.Morning.Start, SettingsIniKeys.MorningStart));
            AddLine(builder, SettingsIniKeys.MorningEnd, FormatTime(settings.Shifts.Morning.End, SettingsIniKeys.MorningEnd));
            AddLine(builder, SettingsIniKeys.NightStart, FormatTime(settings.Shifts.Night.Start, SettingsIniKeys.NightStart));
            AddLine(builder, SettingsIniKeys.NightEnd, FormatTime(settings.Shifts.Night.End, SettingsIniKeys.NightEnd));
            AddLine(builder, SettingsIniKeys.ShiftFolder, shiftFolder);
            AddLine(builder, SettingsIniKeys.IdleTimeout, FormatNumber(settings.Timing.IdleTimeoutMinutes, SettingsIniKeys.IdleTimeout));
            AddLine(builder, SettingsIniKeys.SearchDelay, FormatNumber(settings.Timing.SearchDelaySeconds, SettingsIniKeys.SearchDelay));
            AddLine(builder, SettingsIniKeys.SyncInterval, FormatNumber(settings.Timing.SyncIntervalSeconds, SettingsIniKeys.SyncInterval));
            AddLine(builder, SettingsIniKeys.SearchTimeout, FormatNumber(settings.Timing.SearchTimeoutSeconds, SettingsIniKeys.SearchTimeout));
            AddLine(builder, SettingsIniKeys.HoldAlertCount, FormatNumber(settings.Timing.HoldAlertCount, SettingsIniKeys.HoldAlertCount));

            return builder.ToString();
        }

        private static string FormatTime(TimeSpan? value, string key)
        {
            if (!value.HasValue)
            {
                throw new ArgumentException("The value of '" + key + "' is missing.");
            }

            return ShiftTimeFormat.Format(value.Value);
        }

        private static string FormatNumber(int? value, string key)
        {
            if (!value.HasValue)
            {
                throw new ArgumentException("The value of '" + key + "' is missing.");
            }

            return value.Value.ToString(CultureInfo.InvariantCulture);
        }

        private static void AddLine(StringBuilder builder, string key, string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                throw new ArgumentException("The value of '" + key + "' is missing.");
            }

            // A line break inside a value would create a fake key in the file.
            if (value.IndexOf('\r') >= 0 || value.IndexOf('\n') >= 0)
            {
                throw new ArgumentException("The value of '" + key + "' has a line break.");
            }

            builder.Append(key).Append('=').Append(value).Append(NewLine);
        }
    }
}
