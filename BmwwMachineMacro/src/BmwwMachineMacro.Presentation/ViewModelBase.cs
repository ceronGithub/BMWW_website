using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace BmwwMachineMacro.Presentation
{
    /// <summary>
    /// Base class of all view models. Tells the screen when a value changes.
    /// It has no reference to WinForms or WPF.
    /// </summary>
    public abstract class ViewModelBase : INotifyPropertyChanged
    {
        /// <summary>Raised when a property value changes.</summary>
        public event PropertyChangedEventHandler PropertyChanged;

        /// <summary>
        /// Stores a new value and raises PropertyChanged, but only if the value is different.
        /// </summary>
        /// <typeparam name="T">Type of the value.</typeparam>
        /// <param name="field">The backing field.</param>
        /// <param name="value">The new value.</param>
        /// <param name="propertyName">Property name (filled in by the compiler).</param>
        /// <returns>True if the value changed, otherwise false.</returns>
        protected bool SetProperty<T>(ref T field, T value, [CallerMemberName] string propertyName = null)
        {
            if (EqualityComparer<T>.Default.Equals(field, value))
            {
                return false;
            }

            field = value;
            OnPropertyChanged(propertyName);
            return true;
        }

        /// <summary>Raises PropertyChanged for one property.</summary>
        /// <param name="propertyName">Name of the property that changed.</param>
        protected void OnPropertyChanged(string propertyName)
        {
            PropertyChangedEventHandler handler = PropertyChanged;
            if (handler != null)
            {
                handler(this, new PropertyChangedEventArgs(propertyName));
            }
        }
    }
}
