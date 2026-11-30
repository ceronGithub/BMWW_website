using System.IO;
using Xunit;

namespace BmwwMachineMacro.Tests.Support
{
    /// <summary>A test that needs Windows (cmd.exe, taskkill). It is skipped on other systems.</summary>
    internal sealed class WindowsOnlyFactAttribute : FactAttribute
    {
        public WindowsOnlyFactAttribute()
        {
            if (Path.DirectorySeparatorChar != '\\')
            {
                Skip = "Needs Windows.";
            }
        }
    }
}
