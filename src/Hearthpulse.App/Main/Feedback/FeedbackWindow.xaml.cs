using System.ComponentModel;
using System.Windows;
using System.Windows.Automation.Peers;
using Hearthpulse.App.Main.Report;

namespace Hearthpulse.App.Main.Feedback;

/// <summary>
/// Feedback (docs/report-a-problem.md, "Feedback"): the kind, the text, an optional contact and "Attach technical
/// data", then "Send". Opened from the sidebar's foot and the BETA flag, over the main window and not modal. The model
/// belongs to the main window's and outlives the dialog, so closing it loses neither the text nor a send on its way.
/// </summary>
public partial class FeedbackWindow : Window
{
    private readonly FeedbackViewModel _model;
    private readonly Action _openArchive;

    /// <param name="model">The form, kept by the main window's model.</param>
    /// <param name="openArchive">Opens "Report a problem" (the diagnostics archive).</param>
    public FeedbackWindow(FeedbackViewModel model, Action openArchive)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(openArchive);
        InitializeComponent();
        _model = model;
        _openArchive = openArchive;
        DataContext = model;
        model.PropertyChanged += OnModelChanged;
        SizeChanged += (_, _) => ScreenFit.Keep(this);
        Loaded += (_, _) => MessageInput.Focus();
        Closed += (_, _) => model.PropertyChanged -= OnModelChanged;
    }

    /// <summary>Shows the dialog over <paramref name="owner"/>, no taller than its screen allows.</summary>
    public static FeedbackWindow Open(Window owner, FeedbackViewModel model, Action openArchive)
    {
        var window = new FeedbackWindow(model, openArchive) { Owner = owner };
        ScreenFit.Cap(window, owner);
        window.Show();
        return window;
    }

    /// <summary>The status line is a live region: WPF announces its new text only when told (better-accessibility).</summary>
    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(FeedbackViewModel.Status) || _model.Status.Length == 0)
        {
            return;
        }

        StatusLine.UpdateLayout();
        var peer = UIElementAutomationPeer.FromElement(StatusLine) ?? UIElementAutomationPeer.CreatePeerForElement(StatusLine);
        peer?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    private void OnArchive(object sender, RoutedEventArgs e) => _openArchive();

    private void OnClose(object sender, RoutedEventArgs e) => Close();
}
