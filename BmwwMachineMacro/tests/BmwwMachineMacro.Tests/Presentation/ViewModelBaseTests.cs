using BmwwMachineMacro.Presentation;
using Xunit;

namespace BmwwMachineMacro.Tests.Presentation
{
    public class ViewModelBaseTests
    {
        private sealed class SampleViewModel : ViewModelBase
        {
            private string _name;

            public string Name
            {
                get { return _name; }
                set { SetProperty(ref _name, value); }
            }
        }

        [Fact]
        public void SetProperty_RaisesPropertyChangedOnce_WhenValueChanges()
        {
            var viewModel = new SampleViewModel();
            int raisedCount = 0;
            string raisedName = null;
            viewModel.PropertyChanged += (sender, e) =>
            {
                raisedCount++;
                raisedName = e.PropertyName;
            };

            viewModel.Name = "MWW-01";

            Assert.Equal(1, raisedCount);
            Assert.Equal("Name", raisedName);
        }

        [Fact]
        public void SetProperty_DoesNotRaise_WhenValueIsTheSame()
        {
            var viewModel = new SampleViewModel { Name = "MWW-01" };
            int raisedCount = 0;
            viewModel.PropertyChanged += (sender, e) => raisedCount++;

            viewModel.Name = "MWW-01";

            Assert.Equal(0, raisedCount);
        }
    }
}
