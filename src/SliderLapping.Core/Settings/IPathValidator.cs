// FILE     : IPathValidator.cs
// PURPOSE  : Kontrata ng pagsusuri sa isang folder path (hangganan sa file system).
// DEPENDS  : FolderAccess, PathCheckStatus
// VERSION  : v1 | 2026-12-01 | T01 initial
namespace SliderLapping.Core.Settings
{
    /// <summary>Sinusuri kung valid ang isang folder path; pinapalitan ng fake sa tests.</summary>
    public interface IPathValidator
    {
        /// <summary>Sinusuri ang folder.</summary>
        /// <param name="folderPath">Buong path na susuriin; puwedeng blangko o null.</param>
        /// <param name="access">Anong access ang kailangan.</param>
        /// <returns>Valid kung pasado; kung hindi, ang dahilan.</returns>
        PathCheckStatus Check(string folderPath, FolderAccess access);
    }
}
