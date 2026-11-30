using System;
using System.IO;
using System.Text;
using BmwwMachineMacro.Core.Settings;

namespace BmwwMachineMacro.Infrastructure.Settings
{
    /// <summary>
    /// Writes settings.ini to a file. The text is written to a temporary file first and
    /// then swapped in, so a BAT file that reads at the same moment never sees a half-written file.
    /// The file is UTF-8 without a BOM.
    /// </summary>
    public sealed class SettingsIniFileWriter : ISettingsIniWriter
    {
        private const string TemporaryExtension = ".tmp";

        private static readonly Encoding FileEncoding = new UTF8Encoding(false);

        private readonly string _iniFilePath;
        private readonly SettingsIniContentBuilder _contentBuilder;

        /// <summary>Creates the writer.</summary>
        /// <param name="iniFilePath">Full path of settings.ini.</param>
        /// <param name="contentBuilder">Builds the text of the file.</param>
        public SettingsIniFileWriter(string iniFilePath, SettingsIniContentBuilder contentBuilder)
        {
            if (string.IsNullOrWhiteSpace(iniFilePath))
            {
                throw new ArgumentException("The path of settings.ini is required.", nameof(iniFilePath));
            }

            if (contentBuilder == null)
            {
                throw new ArgumentNullException(nameof(contentBuilder));
            }

            _iniFilePath = iniFilePath;
            _contentBuilder = contentBuilder;
        }

        /// <inheritdoc />
        /// <exception cref="IOException">The file could not be written.</exception>
        /// <exception cref="UnauthorizedAccessException">The folder does not allow writing.</exception>
        public void Write(MachineSettings settings, string shiftFolder)
        {
            string text = _contentBuilder.Build(settings, shiftFolder);
            string temporaryPath = _iniFilePath + TemporaryExtension;

            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_iniFilePath)));

            try
            {
                File.WriteAllText(temporaryPath, text, FileEncoding);

                if (File.Exists(_iniFilePath))
                {
                    File.Replace(temporaryPath, _iniFilePath, null);
                }
                else
                {
                    File.Move(temporaryPath, _iniFilePath);
                }
            }
            finally
            {
                if (File.Exists(temporaryPath))
                {
                    File.Delete(temporaryPath);
                }
            }
        }
    }
}
