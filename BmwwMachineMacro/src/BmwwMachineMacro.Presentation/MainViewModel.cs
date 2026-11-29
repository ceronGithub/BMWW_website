using System;

namespace BmwwMachineMacro.Presentation
{
    /// <summary>
    /// View model of the main window: the window title and the status bar text.
    /// The texts are given by the app, so this class holds no screen text.
    /// </summary>
    public sealed class MainViewModel : ViewModelBase
    {
        private string _statusText;

        /// <summary>Creates the view model.</summary>
        /// <param name="title">Window title (required).</param>
        /// <param name="initialStatusText">First text of the status bar.</param>
        public MainViewModel(string title, string initialStatusText)
        {
            if (string.IsNullOrWhiteSpace(title))
            {
                throw new ArgumentException("Title is required.", nameof(title));
            }

            Title = title;
            _statusText = initialStatusText ?? string.Empty;
        }

        /// <summary>Gets the window title.</summary>
        public string Title { get; }

        /// <summary>Gets or sets the text shown in the status bar.</summary>
        public string StatusText
        {
            get { return _statusText; }
            set { SetProperty(ref _statusText, value ?? string.Empty); }
        }
    }
}
