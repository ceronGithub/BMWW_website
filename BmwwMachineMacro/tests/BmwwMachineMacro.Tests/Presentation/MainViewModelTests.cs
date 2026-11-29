using System;
using BmwwMachineMacro.Presentation;
using Xunit;

namespace BmwwMachineMacro.Tests.Presentation
{
    public class MainViewModelTests
    {
        [Fact]
        public void StatusText_RaisesPropertyChanged_WhenItChanges()
        {
            var viewModel = new MainViewModel("Title", "Status: Stopped");
            string raisedName = null;
            viewModel.PropertyChanged += (sender, e) => raisedName = e.PropertyName;

            viewModel.StatusText = "Status: Running";

            Assert.Equal("StatusText", raisedName);
            Assert.Equal("Status: Running", viewModel.StatusText);
        }

        [Fact]
        public void StatusText_BecomesEmpty_WhenSetToNull()
        {
            var viewModel = new MainViewModel("Title", "Status: Stopped");

            viewModel.StatusText = null;

            Assert.Equal(string.Empty, viewModel.StatusText);
        }

        [Fact]
        public void Constructor_Throws_WhenTitleIsBlank()
        {
            Assert.Throws<ArgumentException>(() => new MainViewModel("  ", "Status"));
        }
    }
}
