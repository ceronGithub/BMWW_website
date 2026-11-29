using System;
using System.ComponentModel;
using System.Windows.Forms;
using BmwwMachineMacro.Presentation;

namespace BmwwMachineMacro.App.WinForms
{
    /// <summary>
    /// The main window: one tab per sheet and a status bar.
    /// It only shows what the view model gives. It has no logic of its own.
    /// </summary>
    public partial class MainForm : Form
    {
        private const int PlaceholderPaddingPixels = 16;

        private readonly MainViewModel _viewModel;

        /// <summary>Creates the window.</summary>
        /// <param name="viewModel">The view model of the window.</param>
        public MainForm(MainViewModel viewModel)
        {
            if (viewModel == null)
            {
                throw new ArgumentNullException(nameof(viewModel));
            }

            _viewModel = viewModel;
            InitializeComponent();

            Text = _viewModel.Title;
            BuildPlaceholderTabs();
            ShowStatus();

            _viewModel.PropertyChanged += OnViewModelPropertyChanged;
            FormClosed += OnFormClosed;
        }

        // Each tab becomes its own UserControl in a later task.
        private void BuildPlaceholderTabs()
        {
            foreach (string title in UiText.TabTitles)
            {
                var page = new TabPage(title);
                page.Controls.Add(new Label
                {
                    Text = UiText.PlaceholderTabMessage,
                    AutoSize = true,
                    Dock = DockStyle.Top,
                    Padding = new Padding(PlaceholderPaddingPixels)
                });
                tabMain.TabPages.Add(page);
            }
        }

        private void ShowStatus()
        {
            statusLabel.Text = _viewModel.StatusText;
        }

        private void OnViewModelPropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName != nameof(MainViewModel.StatusText) || IsDisposed)
            {
                return;
            }

            if (InvokeRequired)
            {
                BeginInvoke(new Action(ShowStatus));
            }
            else
            {
                ShowStatus();
            }
        }

        private void OnFormClosed(object sender, FormClosedEventArgs e)
        {
            _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        }
    }
}
