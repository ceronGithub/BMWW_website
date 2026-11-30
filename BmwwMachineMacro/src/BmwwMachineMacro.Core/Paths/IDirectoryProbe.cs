namespace BmwwMachineMacro.Core.Paths
{
    /// <summary>
    /// Looks at a folder on disk or on the network. It is the border to the file system,
    /// so that PathChecker can be tested without real folders.
    /// Implementations must not throw for a bad or unreachable path; they answer false.
    /// </summary>
    public interface IDirectoryProbe
    {
        /// <summary>Tells whether the folder exists and can be reached.</summary>
        /// <param name="path">The folder path.</param>
        /// <returns>True when the folder exists.</returns>
        bool DirectoryExists(string path);

        /// <summary>Tells whether a file can be created in the folder.</summary>
        /// <param name="path">The folder path.</param>
        /// <returns>True when the folder can be written to.</returns>
        bool CanWriteTo(string path);
    }
}
