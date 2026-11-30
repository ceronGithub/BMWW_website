// FILE     : FolderPathValidator.cs
// PURPOSE  : Sinusuri ang folder sa totoong disk: umiiral, mababasa, at (kung kailangan) masusulatan.
// DEPENDS  : IPathValidator, FolderAccess, PathCheckStatus, SettingsConstants
// VERSION  : v1 | 2026-12-01 | T01 initial
using System;
using System.Collections.Generic;
using System.IO;
using System.Security;
using SliderLapping.Core.Settings;

namespace SliderLapping.Infrastructure.Settings
{
    /// <summary>Totoong path checker. Hindi nagsusulat sa ReadOnly na folder; sa Writable, pansamantalang file lang ang isinusulat at binubura.</summary>
    public sealed class FolderPathValidator : IPathValidator
    {
        /// <summary>Sinusuri ang folder.</summary>
        /// <param name="folderPath">Buong path (local o \\server\share); puwedeng blangko o null.</param>
        /// <param name="access">Anong access ang kailangan.</param>
        /// <returns>Valid, o ang dahilan kung bakit hindi.</returns>
        public PathCheckStatus Check(string folderPath, FolderAccess access)
        {
            if (string.IsNullOrWhiteSpace(folderPath))
            {
                return PathCheckStatus.Empty;
            }

            string fullPath;
            if (!TryGetFullPath(folderPath, out fullPath))
            {
                return PathCheckStatus.InvalidFormat;
            }

            // Walang folder o naputol ang network: parehong NotFound; ituloy ang iba, huwag mag-crash.
            if (!Directory.Exists(fullPath))
            {
                return PathCheckStatus.NotFound;
            }

            if (access == FolderAccess.Writable)
            {
                return CanWrite(fullPath) ? PathCheckStatus.Valid : PathCheckStatus.NotWritable;
            }

            return CanRead(fullPath) ? PathCheckStatus.Valid : PathCheckStatus.NotReadable;
        }

        // Tinatanggap lang ang buong path. Ang relative ay nakadepende sa kasalukuyang folder ng app, kaya bawal.
        private static bool TryGetFullPath(string folderPath, out string fullPath)
        {
            fullPath = null;
            try
            {
                string trimmed = folderPath.Trim();
                if (!IsAbsolute(trimmed))
                {
                    return false;
                }

                fullPath = Path.GetFullPath(trimmed);
                return true;
            }
            catch (Exception pathException) when (pathException is ArgumentException
                || pathException is NotSupportedException
                || pathException is PathTooLongException
                || pathException is SecurityException)
            {
                // Bawal na karakter o masyadong mahabang path: InvalidFormat ang ibabalik ng tumatawag.
                return false;
            }
        }

        // Buong path = may root na drive (C:\) o network (\\server\share). Hindi tinatanggap ang "C:folder" o "\folder".
        private static bool IsAbsolute(string path)
        {
            string root = Path.GetPathRoot(path);
            if (string.IsNullOrEmpty(root))
            {
                return false;
            }

            bool isNetworkRoot = root.Length > 2 && IsSeparator(root[0]) && IsSeparator(root[1]);
            bool isLocalRoot = IsSeparator(root[root.Length - 1])
                && (root.Length > 1 || Path.DirectorySeparatorChar == '/');
            return isNetworkRoot || isLocalRoot;
        }

        private static bool IsSeparator(char character)
        {
            return character == Path.DirectorySeparatorChar || character == Path.AltDirectorySeparatorChar;
        }

        // Binabasa ang unang entry lang, para mabilis kahit maraming file.
        private static bool CanRead(string directory)
        {
            try
            {
                using (IEnumerator<string> entries = Directory.EnumerateFileSystemEntries(directory).GetEnumerator())
                {
                    entries.MoveNext();
                }

                return true;
            }
            catch (Exception readException) when (readException is IOException || readException is UnauthorizedAccessException)
            {
                // Inaasahan kapag walang pahintulot o naputol ang network.
                return false;
            }
        }

        // Sinusubukang sumulat ng maliit na file na may natatanging pangalan (ligtas kahit sabay ang ibang PC), saka binubura.
        private static bool CanWrite(string directory)
        {
            try
            {
                string probePath = Path.Combine(directory, SettingsConstants.ProbeFilePrefix + Guid.NewGuid().ToString("N"));
                File.WriteAllText(probePath, string.Empty);
                File.Delete(probePath);
                return true;
            }
            catch (Exception writeException) when (writeException is IOException || writeException is UnauthorizedAccessException)
            {
                // Inaasahan sa read-only na folder; NotWritable ang ibabalik ng tumatawag.
                return false;
            }
        }
    }
}
