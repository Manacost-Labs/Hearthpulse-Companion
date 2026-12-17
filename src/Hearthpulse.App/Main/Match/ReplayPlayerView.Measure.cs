using System.Runtime.InteropServices;
using System.Windows;
using Hearthpulse.Core;
using Hearthpulse.Core.Replay3D;
using Microsoft.Web.WebView2.Wpf;

namespace Hearthpulse.App.Main.Match;

/// <summary>
/// The view's height in the match page (<c>docs/replay-3d.md</c>, "In the match page"): the board at 16:9 across the
/// page with the player's bar under it, from the page's own layout read back.
/// </summary>
public partial class ReplayPlayerView
{
    // The page's height outside its board and the board area's side margins as last measured: the next page starts so.
    private static double _lastChrome = ReplayEmbed.DefaultChrome;
    private static double _lastSides;

    // The page's chrome read again after a change until it holds: this many reads at most, this far apart.
    private const int MeasureRounds = 6;
    private const int MeasureSettle = 400;
    private static readonly int[] MeasureLater = [1500, 4000];

    protected override Size MeasureOverride(Size constraint)
    {
        var size = base.MeasureOverride(constraint);
        if (!Inline || double.IsInfinity(constraint.Width))
        {
            return size;
        }

        return new Size(constraint.Width, ReplayEmbed.InlineHeight(constraint.Width, _lastChrome, _lastSides));
    }

    /// <summary>
    /// The page's own bar under the board and the board area's side margins (the player measures them itself), so the
    /// view is as tall as the board at 16:9 across the page and its bar: no strips. Again when the width changes.
    /// </summary>
    private void MeasureChrome() => MeasureChromeAsync().Forget("3D replay page size");

    private async Task MeasureLaterAsync(int generation)
    {
        foreach (var wait in MeasureLater)
        {
            await Task.Delay(wait).ConfigureAwait(true);
            if (generation != _generation)
            {
                return;
            }

            await MeasureChromeAsync().ConfigureAwait(true);
        }
    }

    private async Task MeasureChromeAsync()
    {
        if (_measuring || !Inline || _web is not IWebView2 { CoreWebView2: not null } web || _web.ActualWidth <= 0)
        {
            return;
        }

        _measuring = true;
        try
        {
            // The page lays itself out again after the view takes the new size (a page measured mid-resize reads the old
            // one): a read is taken only from a page at the view's size, and measured again a moment later until two
            // such reads agree and the view's height is theirs, a few times at most.
            PageChrome? last = null;
            for (var round = 0; round < MeasureRounds && _web is { ActualWidth: > 0 } shown; round++)
            {
                var width = shown.ActualWidth;
                var height = shown.ActualHeight;
                string result;
                try
                {
                    result = await web.ExecuteScriptAsync(ReplayEmbed.ChromeScript).ConfigureAwait(true);
                }
                catch (Exception ex) when (ex is InvalidOperationException or COMException or ObjectDisposedException)
                {
                    return;
                }

                if (ReplayEmbed.ChromeOf(result) is not { } measured)
                {
                    return;
                }

                if (measured.Fits(width, height))
                {
                    _measuredAt = width;
                    _lastChrome = measured.Chrome;
                    _lastSides = measured.Sides(width);
                    // Against this view's own height: the numbers are shared with the other views (the window's, a page
                    // made again), so they may be the same as last read while this view was sized with older ones.
                    if (Math.Abs(ReplayEmbed.InlineHeight(ActualWidth, _lastChrome, _lastSides) - ActualHeight) < 1)
                    {
                        if (measured == last)
                        {
                            return;
                        }
                    }
                    else
                    {
                        InvalidateMeasure();
                    }

                    last = measured;
                }

                await Task.Delay(MeasureSettle).ConfigureAwait(true);
                if (!ReferenceEquals(web, _web))
                {
                    return;
                }
            }
        }
        finally
        {
            _measuring = false;
        }
    }
}
