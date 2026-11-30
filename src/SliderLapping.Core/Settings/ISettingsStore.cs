// FILE     : ISettingsStore.cs
// PURPOSE  : Kontrata ng pagbasa at pag-save ng settings (hangganan sa file system).
// DEPENDS  : AppSettings
// VERSION  : v1 | 2026-12-01 | T01 initial
namespace SliderLapping.Core.Settings
{
    /// <summary>Nagbabasa at nagsusulat ng AppSettings.</summary>
    public interface ISettingsStore
    {
        /// <summary>Binabasa ang settings.</summary>
        /// <returns>Ang settings; blangko ang lahat ng path kung wala pang settings file.</returns>
        AppSettings Load();

        /// <summary>Sine-save ang settings.</summary>
        /// <param name="settings">Hindi null.</param>
        void Save(AppSettings settings);
    }
}
