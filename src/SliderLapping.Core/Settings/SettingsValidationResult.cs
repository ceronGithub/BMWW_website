// FILE     : SettingsValidationResult.cs
// PURPOSE  : Resulta ng pagsusuri sa lahat ng anim na path.
// DEPENDS  : SettingField, PathCheckStatus
// VERSION  : v1 | 2026-12-01 | T01 initial
using System.Collections.Generic;
using System.Linq;

namespace SliderLapping.Core.Settings
{
    /// <summary>Status ng bawat path at kung lahat ay valid.</summary>
    public sealed class SettingsValidationResult
    {
        // Kopya ng status kada field, para hindi mabago ng tumatawag.
        private readonly Dictionary<SettingField, PathCheckStatus> _statuses;

        /// <summary>Gumagawa ng resulta.</summary>
        /// <param name="statuses">Status kada field; hindi null.</param>
        public SettingsValidationResult(IDictionary<SettingField, PathCheckStatus> statuses)
        {
            _statuses = new Dictionary<SettingField, PathCheckStatus>(statuses);
        }

        /// <summary>True kapag Valid ang lahat ng anim na path.</summary>
        public bool IsAllValid
        {
            get { return _statuses.Count > 0 && _statuses.Values.All(status => status == PathCheckStatus.Valid); }
        }

        /// <summary>Kinukuha ang status ng isang field.</summary>
        /// <param name="field">Aling path.</param>
        /// <returns>Ang status; Empty kung hindi nasuri ang field.</returns>
        public PathCheckStatus GetStatus(SettingField field)
        {
            PathCheckStatus status;
            return _statuses.TryGetValue(field, out status) ? status : PathCheckStatus.Empty;
        }
    }
}
