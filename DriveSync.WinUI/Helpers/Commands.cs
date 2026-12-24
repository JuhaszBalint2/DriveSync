using System.Windows.Input;

namespace DriveSync.WinUI.Helpers
{
    /// <summary>
    /// Runs a view model's command by its name, for buttons that say which in their Tag. A button
    /// bound to a command takes its enabled state from the command, which the WPF screens did not:
    /// they bound IsEnabled to the model's own reasons, and so do these.
    /// </summary>
    public static class Commands
    {
        public static void Run(object model, string? name, object? parameter = null)
        {
            if (string.IsNullOrEmpty(name))
            {
                return;
            }

            if (model.GetType().GetProperty(name + "Command")?.GetValue(model) is ICommand command && command.CanExecute(parameter))
            {
                command.Execute(parameter);
            }
            else
            {
                Serilog.Log.Debug("No command {Name} to run, or it cannot run now", name);
            }
        }
    }
}
