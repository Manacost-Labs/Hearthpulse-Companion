using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Hearthpulse.Core;

namespace Hearthpulse.App.Main.Match;

/// <summary>
/// The header's "Screenshot" (plan R4; owner, 2026-12-17): the step's table card on Replay, else the tab on screen, drawn
/// whole even when scrolled partly out of view and saved at once to Pictures\Hearthpulse (the model names the file and
/// says where it went). "Deck" puts the game's deck code on the clipboard.
/// </summary>
public partial class MatchView
{
    private MatchViewModel? _copyModel;

    private void OnExportStep(object sender, RoutedEventArgs e)
    {
        if (_model is not { CanScreenshot: true } model)
        {
            return;
        }

        model.BeginStepExport();
        byte[] png;
        try
        {
            png = Encode(ExportCard(model), model.CanExportStep ? null : TryFindResource("WindowFill") as Brush);
        }
        catch (Exception ex) when (Failure(ex))
        {
            Diag.Error("Drawing the screenshot failed", ex);
            model.StepExported(null);
            return;
        }

        model.SaveScreenshot(png);
    }

    /// <summary>Listens for "Deck" while the view is on screen: the model outlives a closed window.</summary>
    private void AttachCopy(MatchViewModel? model)
    {
        if (_copyModel is not null)
        {
            _copyModel.CopyTextRequested -= OnCopyText;
        }

        _copyModel = model;
        if (model is not null)
        {
            model.CopyTextRequested += OnCopyText;
        }
    }

    private void OnCopyText(string text)
    {
        try
        {
            Clipboard.SetText(text);
            _copyModel?.DeckCodeCopied(copied: true);
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            _copyModel?.DeckCodeCopied(copied: false);
        }
    }

    private static bool Failure(Exception ex) =>
        ex is IOException or UnauthorizedAccessException or NotSupportedException or InvalidOperationException or ArgumentException
            or System.Runtime.InteropServices.ExternalException;

    /// <summary>The table card of the mode on screen on Replay; else the tab's panel (ShotDecks, ShotAnalysis...).</summary>
    internal FrameworkElement ExportCard(MatchViewModel model) =>
        model.CanExportStep ? (model.ShowBattlegroundsTable ? BattlegroundsStepCard : TableCard)
        : FindName("Shot" + model.ScreenshotTab) as FrameworkElement ?? throw new InvalidOperationException("No panel for the tab " + model.ScreenshotTab);

    /// <summary>
    /// The card as PNG at <see cref="MatchViewModel.StepExportScaleFor"/>, its round corners transparent (as in Avalonia).
    /// A brush of the card, not the card itself: that would be drawn at its place in the page. The brush shows exactly the
    /// card's box (absolute view box), not its content's bounds, which the arrow layer or a margin could widen.
    /// </summary>
    internal static byte[] Encode(FrameworkElement card, Brush? background = null)
    {
        card.UpdateLayout();
        var size = new Rect(0, 0, card.ActualWidth, card.ActualHeight);
        var scale = MatchViewModel.StepExportScaleFor(size.Width, size.Height);
        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
        {
            if (background is not null)
            {
                // A tab's panel has no fill of its own: the page's, so its cards do not float on transparency.
                context.DrawRectangle(background, null, size);
            }

            var brush = new VisualBrush(card) { Stretch = Stretch.None, Viewbox = size, ViewboxUnits = BrushMappingMode.Absolute, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top };
            context.DrawRectangle(brush, null, size);
        }

        var bitmap = new RenderTargetBitmap(
            Math.Max(1, (int)Math.Ceiling(size.Width * scale)), Math.Max(1, (int)Math.Ceiling(size.Height * scale)), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var output = new MemoryStream();
        encoder.Save(output);
        return output.ToArray();
    }
}
