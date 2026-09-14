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

    }
}