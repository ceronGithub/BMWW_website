using System;
using System.Windows.Input;

namespace BmwwMachineMacro.Presentation
{
    /// <summary>
    /// A command that runs an action, optionally only when a condition is true.
    /// Screens connect a button to it.
    /// </summary>
    public sealed class RelayCommand : ICommand
    {
        private readonly Action _execute;
        private readonly Func<bool> _canExecute;

        /// <summary>Creates the command.</summary>
        /// <param name="execute">What to run.</param>
        /// <param name="canExecute">Optional condition. Null means always allowed.</param>
        public RelayCommand(Action execute, Func<bool> canExecute = null)
        {
            if (execute == null)
            {
                throw new ArgumentNullException(nameof(execute));
            }

            _execute = execute;
            _canExecute = canExecute;
        }

        /// <summary>Raised when the result of CanExecute may have changed.</summary>
        public event EventHandler CanExecuteChanged;

        /// <summary>Tells if the command may run now.</summary>
        /// <param name="parameter">Not used.</param>
        /// <returns>True if the command may run.</returns>
        public bool CanExecute(object parameter)
        {
            return _canExecute == null || _canExecute();
        }

        /// <summary>Runs the action if CanExecute is true.</summary>
        /// <param name="parameter">Not used.</param>
        public void Execute(object parameter)
        {
            if (CanExecute(parameter))
            {
                _execute();
            }
        }

        /// <summary>Tells the screen to ask CanExecute again.</summary>
        public void RaiseCanExecuteChanged()
        {
            EventHandler handler = CanExecuteChanged;
            if (handler != null)
            {
                handler(this, EventArgs.Empty);
            }
        }
    }
}
