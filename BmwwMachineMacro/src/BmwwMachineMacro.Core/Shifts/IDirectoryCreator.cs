namespace BmwwMachineMacro.Core.Shifts
{
    /// <summary>
    /// Creates folders. It is the border to the file system, so that the shift folder
    /// logic can be tested without real folders.
    /// </summary>
    public interface IDirectoryCreator
    {
        /// <summary>Creates a folder, with its parents. Does nothing if it already exists.</summary>
        /// <param name="path">The folder path.</param>
        /// <returns>True when the folder exists after the call; false when it could not be created.</returns>
        bool TryCreateDirectory(string path);
    }
}
