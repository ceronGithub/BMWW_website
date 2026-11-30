// FILE     : SettingsValidator.cs
// PURPOSE  : Sinusuri ang anim na path. Basa lang ang data sources; masusulatan ang server, saving, at send-to.
// DEPENDS  : IPathValidator, AppSettings, SettingsValidationResult
// VERSION  : v1 | 2026-12-01 | T01 initial
using System;
using System.Collections.Generic;

namespace SliderLapping.Core.Settings
{
    /// <summary>Nagpapasya kung anong access ang kailangan ng bawat field at sinusuri lahat.</summary>
    public sealed class SettingsValidator
    {
        // Ang tumitingin sa totoong folder. Para sa: pagsusuri ng bawat path.
        private readonly IPathValidator _pathValidator;

        /// <summary>Gumagawa ng validator.</summary>
        /// <param name="pathValidator">Hindi null.</param>
        /// <exception cref="ArgumentNullException">Null ang pathValidator.</exception>
        public SettingsValidator(IPathValidator pathValidator)
        {
            _pathValidator = pathValidator ?? throw new ArgumentNullException(nameof(pathValidator));
        }

        /// <summary>Sinusuri ang lahat ng anim na path.</summary>
        /// <param name="settings">Hindi null.</param>
        /// <returns>Status ng bawat path.</returns>
        /// <exception cref="ArgumentNullException">Null ang settings.</exception>
        public SettingsValidationResult Validate(AppSettings settings)
        {
            if (settings == null)
            {
                throw new ArgumentNullException(nameof(settings));
            }

            var statuses = new Dictionary<SettingField, PathCheckStatus>();
            foreach (SettingField field in Enum.GetValues(typeof(SettingField)))
            {
                statuses[field] = _pathValidator.Check(settings.GetPath(field), GetAccess(field));
            }

            return new SettingsValidationResult(statuses);
        }

        /// <summary>Anong access ang kailangan ng isang field.</summary>
        /// <param name="field">Aling path.</param>
        /// <returns>ReadOnly para sa data sources; Writable para sa iba.</returns>
        public static FolderAccess GetAccess(SettingField field)
        {
            switch (field)
            {
                case SettingField.DataSource1Path:
                case SettingField.DataSource2Path:
                case SettingField.DataSource3Path:
                    return FolderAccess.ReadOnly;
                default:
                    return FolderAccess.Writable;
            }
        }
    }
}
