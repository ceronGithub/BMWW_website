// FILE     : FakePathValidator.cs
// PURPOSE  : Fake na IPathValidator para sa tests; itinatala kung anong access ang hiningi.
// DEPENDS  : IPathValidator
// VERSION  : v1 | 2026-12-01 | T01 initial
using System.Collections.Generic;
using SliderLapping.Core.Settings;

namespace SliderLapping.Tests.Support
{
    /// <summary>Nagbabalik ng itinakdang status kada path (Valid kung wala) at itinatala ang bawat tawag.</summary>
    public sealed class FakePathValidator : IPathValidator
    {
        // Itinakdang status kada path.
        private readonly Dictionary<string, PathCheckStatus> _results = new Dictionary<string, PathCheckStatus>();

        /// <summary>Lahat ng tawag: path at access na hiningi, ayon sa pagkakasunod.</summary>
        public List<KeyValuePair<string, FolderAccess>> Calls { get; } = new List<KeyValuePair<string, FolderAccess>>();

        /// <summary>Itinatakda ang ibabalik para sa isang path.</summary>
        /// <param name="path">Path.</param>
        /// <param name="status">Status na ibabalik.</param>
        public void SetResult(string path, PathCheckStatus status)
        {
            _results[path] = status;
        }

        /// <inheritdoc />
        public PathCheckStatus Check(string folderPath, FolderAccess access)
        {
            string key = folderPath ?? string.Empty;
            Calls.Add(new KeyValuePair<string, FolderAccess>(key, access));
            PathCheckStatus status;
            return _results.TryGetValue(key, out status) ? status : PathCheckStatus.Valid;
        }
    }
}
