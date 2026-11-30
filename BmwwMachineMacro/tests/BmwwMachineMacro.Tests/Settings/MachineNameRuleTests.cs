using BmwwMachineMacro.Core.Settings;
using Xunit;

namespace BmwwMachineMacro.Tests.Settings
{
    public class MachineNameRuleTests
    {
        [Theory]
        [InlineData("MACHINE01")]
        [InlineData("line-2_A")]
        [InlineData("m.1")]
        public void IsValid_AcceptsLettersNumbersUnderscoreDashAndDot(string name)
        {
            Assert.True(MachineNameRule.IsValid(name));
        }

        [Theory]
        [InlineData("")]
        [InlineData(null)]
        [InlineData("Machine 1")]
        [InlineData("a/b")]
        [InlineData("a\\b")]
        [InlineData("a:b")]
        [InlineData("a%b")]
        [InlineData("a&b")]
        [InlineData("name.")]
        public void IsValid_RejectsBlankSpacesSymbolsAndATrailingDot(string name)
        {
            Assert.False(MachineNameRule.IsValid(name));
        }
    }
}
