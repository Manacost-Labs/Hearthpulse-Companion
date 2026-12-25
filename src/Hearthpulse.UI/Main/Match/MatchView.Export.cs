using Avalonia;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Hearthpulse.Core;
using Hearthpulse.UI.Infrastructure;

namespace Hearthpulse.UI.Main.Match;

/// <summary>
/// "Screenshot" of the head's "Share" (plan R4; owner, 2026-12-17): the step's table on Replay, else the tab on screen, drawn
/// whole even when scrolled partly out of view and saved at once to Pictures\Hearthpulse (the model names the file and
/// says where it went). "Deck" puts the game's deck code on the clipboard.
/// </summary>
public partial class MatchView
{
    private MatchViewModel? _copyModel;

    private void OnExportStep()
    {
        if (_model is not { CanScreenshot: true } model)
        {
            return;
        }

        model.BeginStepExport();
        byte[] png;
        try
        {
            png = Encode(ExportCard(model), Fill(model.CanExportStep ? "StageFill" : "WindowFill"));
        }
        catch (Exception ex) when (Failure(ex))
        {
            Diag.Error("Drawing the screenshot failed", ex);
            model.StepExported(null);
            return;
        }

        model.SaveScreenshot(png);
    }

    private IBrush? Fill(string key) =>
        this.TryFindResource(key, ActualThemeVariant, out var fill) ? fill as IBrush : null;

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

    private void OnCopyText(string text) => CopyTextAsync(text).Forget("Deck code clipboard");

    private async Task CopyTextAsync(string text)
    {
        var model = _copyModel;
        if (TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard)
        {
            model?.DeckCodeCopied(copied: false);
            return;
        }

        try
        {
            await clipboard.SetTextAsync(text);
            model?.DeckCodeCopied(copied: true);
        }
        catch (Exception ex) when (Failure(ex))
        {
            Diag.Debug($"The clipboard took no text ({ex.Message})");
            model?.DeckCodeCopied(copied: false);
        }
    }

    private static bool Failure(Exception ex) =>
        ex is IOException or UnauthorizedAccessException or NotSupportedException or InvalidOperationException or ArgumentException
            or System.Runtime.InteropServices.ExternalException;

    /// <summary>The table of the mode on screen on Replay; else the tab's panel (ShotDecks, ShotAnalysis...).</summary>
    internal Control ExportCard(MatchViewModel model) =>
        model.CanExportStep ? (model.ShowBattlegroundsTable ? BattlegroundsCard : TableCard)
        : this.FindControl<Control>("Shot" + model.ScreenshotTab) ?? throw new InvalidOperationException("No panel for the tab " + model.ScreenshotTab);

    /// <summary>
    /// The card as PNG at <see cref="MatchViewModel.StepExportScaleFor"/>.
    /// <see cref="RenderTargetBitmap.Render"/> draws the control at its own origin, so a card scrolled out of view comes whole.
    /// The table and a tab's panel have no fill of their own: they are laid on <paramref name="background"/> (the page's).
    /// </summary>
    internal static byte[] Encode(Control card, IBrush? background = null)
    {
        var size = card.Bounds.Size;
        var scale = MatchViewModel.StepExportScaleFor(size.Width, size.Height);
        var pixels = new PixelSize(Math.Max(1, (int)Math.Ceiling(size.Width * scale)), Math.Max(1, (int)Math.Ceiling(size.Height * scale)));
        var dpi = new Vector(96 * scale, 96 * scale);
        using var bitmap = new RenderTargetBitmap(pixels, dpi);
        bitmap.Render(card);
        using var output = new MemoryStream();
        if (background is null)
        {
            bitmap.Save(output, new PngBitmapEncoderOptions());
            return output.ToArray();
        }

        using var filled = new RenderTargetBitmap(pixels, dpi);
        using (var context = filled.CreateDrawingContext())
        {
            var box = new Rect(size);
            context.FillRectangle(background, box);
            context.DrawImage(bitmap, box);
        }

        filled.Save(output, new PngBitmapEncoderOptions());
        return output.ToArray();
    }
}
