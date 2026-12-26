using Avalonia.Controls;

namespace Tidhold.Sync.Desktop.Shell;

/// <summary>Tells why the application cannot start, such as a setting that is not valid.</summary>
public sealed partial class ProblemWindow : Window
{
    public ProblemWindow() => InitializeComponent();
}
