using Avalonia.Controls;
using Avalonia.Interactivity;
using Hearthpulse.UI.Main.Report;

namespace Hearthpulse.UI.Main.Feedback;

/// <summary>
/// Feedback (docs/report-a-problem.md, "Feedback"): the kind, the text, an optional contact and "Attach technical
/// data", then "Send". Opened from the sidebar's foot and the BETA flag, over the main window and not modal. The model
/// belongs to the main view's and outlives the dialog, so closing it loses neither the text nor a send on its way.
/// </summary>
public partial class FeedbackWindow : Window
{
    private readonly Action? _openArchive;

    /// <summary>For the XAML loader only.</summary>
    public FeedbackWindow() => InitializeComponent();

    /// <param name="model">The form, kept by the main view's model.</param>
    /// <param name="openArchive">Opens "Report a problem" (the diagnostics archive).</param>
    public FeedbackWindow(FeedbackViewModel model, Action openArchive)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(openArchive);
        InitializeComponent();
        _openArchive = openArchive;
        DataContext = model;
        SizeChanged += (_, _) => ScreenFit.Keep(this);
        Opened += (_, _) => MessageInput.Focus();
    }

    /// <summary>Shows the dialog over <paramref name="owner"/>'s window, no taller than its screen allows.</summary>
    public static FeedbackWindow Open(Control? owner, FeedbackViewModel model, Action openArchive)
    {
        var parent = TopLevel.GetTopLevel(owner);
        var window = new FeedbackWindow(model, openArchive);
        ScreenFit.Cap(window, parent);
        if (parent is Window ownerWindow)
        {
            window.Show(ownerWindow);
        }
        else
        {
            window.Show();
        }

        return window;
    }

    private void OnArchive(object? sender, RoutedEventArgs e) => _openArchive?.Invoke();

    private void OnClose(object? sender, RoutedEventArgs e) => Close();
}
