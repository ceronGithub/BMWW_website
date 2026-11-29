using System;
using BmwwMachineMacro.Presentation;
using Xunit;

namespace BmwwMachineMacro.Tests.Presentation
{
    public class RelayCommandTests
    {
        [Fact]
        public void Execute_RunsTheAction_WhenNoConditionIsGiven()
        {
            int runCount = 0;
            var command = new RelayCommand(() => runCount++);

            command.Execute(null);

            Assert.Equal(1, runCount);
        }

        [Fact]
        public void Execute_SkipsTheAction_WhenTheConditionIsFalse()
        {
            int runCount = 0;
            var command = new RelayCommand(() => runCount++, () => false);

            command.Execute(null);

            Assert.False(command.CanExecute(null));
            Assert.Equal(0, runCount);
        }

        [Fact]
        public void RaiseCanExecuteChanged_RaisesTheEvent()
        {
            var command = new RelayCommand(() => { });
            int raisedCount = 0;
            command.CanExecuteChanged += (sender, e) => raisedCount++;

            command.RaiseCanExecuteChanged();

            Assert.Equal(1, raisedCount);
        }

        [Fact]
        public void Constructor_Throws_WhenActionIsNull()
        {
            Assert.Throws<ArgumentNullException>(() => new RelayCommand(null));
        }
    }
}
