using System;
using System.Collections.Generic;
using System.Globalization;

namespace BmwwMachineMacro.Core.Settings
{
    /// <summary>
    /// Checks the text typed in the Settings screen (spec A1, sections 3, 5 and 9)
    /// and turns it into MachineSettings. It does not check the paths: that is the
    /// job of PathChecker.
    /// </summary>
    public sealed class SettingsInputValidator
    {
        /// <summary>Checks the input.</summary>
        /// <param name="input">The text typed by the user.</param>
        /// <returns>Valid settings, or every issue found (not only the first).</returns>
        public SettingsValidationResult Validate(SettingsInput input)
        {
            if (input == null)
            {
                throw new ArgumentNullException(nameof(input));
            }

            var issues = new List<SettingsIssue>();
            var settings = new MachineSettings();

            settings.MachineName = ReadMachineName(input.MachineName, issues);
            settings.Paths = ReadPaths(input);
            settings.Shifts = ReadShifts(input, issues);
            settings.Timing = ReadTiming(input, issues);

            if (issues.Count > 0)
            {
                return SettingsValidationResult.Failure(issues);
            }

            return SettingsValidationResult.Success(settings);
        }

        private static string ReadMachineName(string text, List<SettingsIssue> issues)
        {
            string name = (text ?? string.Empty).Trim();

            if (name.Length == 0)
            {
                issues.Add(new SettingsIssue(SettingsField.MachineName, SettingsIssueCode.Required));
            }
            else if (!MachineNameRule.IsValid(name))
            {
                issues.Add(new SettingsIssue(SettingsField.MachineName, SettingsIssueCode.InvalidMachineName));
            }

            return name;
        }

        private static PathSettings ReadPaths(SettingsInput input)
        {
            return new PathSettings
            {
                ServerPath = Trim(input.ServerPath),
                DataSource1 = Trim(input.DataSource1),
                DataSource2 = Trim(input.DataSource2),
                DataSource3 = Trim(input.DataSource3),
                SavingPath = Trim(input.SavingPath)
            };
        }

        private static ShiftSettings ReadShifts(SettingsInput input, List<SettingsIssue> issues)
        {
            ShiftTime morning = ReadShift(
                input.MorningStart,
                input.MorningEnd,
                SettingsField.MorningStart,
                SettingsField.MorningEnd,
                SettingsField.MorningShift,
                issues);

            ShiftTime night = ReadShift(
                input.NightStart,
                input.NightEnd,
                SettingsField.NightStart,
                SettingsField.NightEnd,
                SettingsField.NightShift,
                issues);

            if (HasBothTimes(morning) && HasBothTimes(night) && !HasEqualStartAndEnd(morning) && !HasEqualStartAndEnd(night))
            {
                bool overlap = ShiftOverlapChecker.Overlap(
                    morning.Start.Value,
                    morning.End.Value,
                    night.Start.Value,
                    night.End.Value);

                if (overlap)
                {
                    issues.Add(new SettingsIssue(
                        SettingsField.MorningShift,
                        SettingsIssueCode.ShiftOverlap,
                        SettingsField.NightShift));
                }
            }

            return new ShiftSettings { Morning = morning, Night = night };
        }

        private static ShiftTime ReadShift(
            string startText,
            string endText,
            SettingsField startField,
            SettingsField endField,
            SettingsField shiftField,
            List<SettingsIssue> issues)
        {
            var shift = new ShiftTime
            {
                Start = ReadTime(startText, startField, issues),
                End = ReadTime(endText, endField, issues)
            };

            if (HasBothTimes(shift) && HasEqualStartAndEnd(shift))
            {
                issues.Add(new SettingsIssue(shiftField, SettingsIssueCode.ShiftStartEqualsEnd));
            }

            return shift;
        }

        private static TimeSpan? ReadTime(string text, SettingsField field, List<SettingsIssue> issues)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                issues.Add(new SettingsIssue(field, SettingsIssueCode.Required));
                return null;
            }

            TimeSpan value;
            if (!ShiftTimeFormat.TryParse(text, out value))
            {
                issues.Add(new SettingsIssue(field, SettingsIssueCode.InvalidTimeFormat));
                return null;
            }

            return value;
        }

        private static TimingSettings ReadTiming(SettingsInput input, List<SettingsIssue> issues)
        {
            return new TimingSettings
            {
                IdleTimeoutMinutes = ReadWholeNumber(input.IdleTimeout, SettingsField.IdleTimeout, issues),
                SearchDelaySeconds = ReadWholeNumber(input.SearchDelay, SettingsField.SearchDelay, issues),
                SyncIntervalSeconds = ReadWholeNumber(input.SyncInterval, SettingsField.SyncInterval, issues),
                SearchTimeoutSeconds = ReadWholeNumber(input.SearchTimeout, SettingsField.SearchTimeout, issues),
                HoldAlertCount = ReadWholeNumber(input.HoldAlertCount, SettingsField.HoldAlertCount, issues)
            };
        }

        // Digits only: no sign, no decimal point, no thousands separator. Must be greater than 0.
        private static int? ReadWholeNumber(string text, SettingsField field, List<SettingsIssue> issues)
        {
            string trimmed = Trim(text);

            if (trimmed.Length == 0)
            {
                issues.Add(new SettingsIssue(field, SettingsIssueCode.Required));
                return null;
            }

            int value;
            bool isNumber = int.TryParse(trimmed, NumberStyles.None, CultureInfo.InvariantCulture, out value);

            if (!isNumber || value <= 0)
            {
                issues.Add(new SettingsIssue(field, SettingsIssueCode.InvalidNumber));
                return null;
            }

            return value;
        }

        private static bool HasBothTimes(ShiftTime shift)
        {
            return shift.Start.HasValue && shift.End.HasValue;
        }

        private static bool HasEqualStartAndEnd(ShiftTime shift)
        {
            return shift.Start.Value == shift.End.Value;
        }

        private static string Trim(string text)
        {
            return (text ?? string.Empty).Trim();
        }
    }
}
