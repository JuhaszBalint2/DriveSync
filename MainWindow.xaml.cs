using System.Windows.Controls;
using DriveSync.WPF.ViewModels;
using Microsoft.Extensions.Logging;

namespace DriveSync.WPF.Views
{
    public partial class MainWindow : ModernWindowBase
    {
        /// <summary>This is the main screen, so there is nowhere for a home button to go.</summary>
        protected override bool ShowsHomeButton => false;

        private readonly MainViewModel _viewModel;
        private readonly ILogger<MainWindow> _logger;

        public MainWindow(MainViewModel viewModel, ILogger<MainWindow> logger = null)
        {
            InitializeComponent();
            _viewModel = viewModel;
            _logger = logger;
            base.DataContext = viewModel;

            // Log window opening
            _logger?.LogInformation("MainWindow initialized and opened");

            // Handle closing to prevent accidental shutdown
            Closing += (s, e) =>
            {
                _logger?.LogInformation("MainWindow closing");
            };
        }

        /// <summary>
        /// The tiles' right click menu holds one thing, opening the folder in Windows Explorer,
        /// which only makes sense for a folder on this computer. Rather than show a menu with
        /// nothing usable on it, no menu opens at all for anywhere else.
        /// </summary>
        private void SourceChooser_ContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            e.Handled = !(_viewModel?.IsSourceLocal ?? false);
        }

        private void TargetChooser_ContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            e.Handled = !(_viewModel?.IsTargetLocal ?? false);
        }
    }
}