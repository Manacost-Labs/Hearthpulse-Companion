using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.VisualTree;
using Hearthpulse.Core;
using Hearthpulse.Core.Localization;
using Hearthpulse.UI.Controls;
using Hearthpulse.UI.Main;
using Xunit.Abstractions;

namespace Hearthpulse.Presentation.Tests;

/// <summary>
/// <see cref="NarrowWindowTests"/> in Avalonia, with real text (<see cref="AvaloniaSkia"/>).
/// </summary>
public sealed class NarrowWindowAvaloniaTests(ITestOutputHelper output)
{
    [Theory]
    [InlineData(Loc.English, 1)]
    [InlineData(Loc.Russian, 1)]
    [InlineData(Loc.English, AppSettings.MaxInterfaceScale)]
    [InlineData(Loc.Russian, AppSettings.MaxInterfaceScale)]
    public void No_word_of_the_app_is_cut_in_the_smallest_window(string language, double scale) => AvaloniaSkia.Run(() =>
        MainTourAvalonia.WithMain(language, new Size(1040, 660), scale, (window, view, model) =>
        {
            var ours = new List<string>();
            void Check(string page)
            {
                MainTourAvalonia.Settle(window);
                foreach (var cut in Cut(window).Distinct())
                {
                    output.WriteLine($"{(cut.Ours(language) ? "OURS" : "data")} {page}: {cut}");
                    if (cut.Ours(language))
                    {
                        ours.Add($"{page}: {cut}");
                    }
                }
            }

            MainTourAvalonia.Visit(window, view, model, Check);
            for (var step = 0; step < MainViewModel.SetupStepKeys.Count; step++)
            {
                model.ShowSetup(step);
                Check("Setup " + step);
            }

            Assert.True(ours.Count == 0, string.Join('\n', ours));
        }));

    [Theory]
    [MemberData(nameof(NarrowWindowTests.HomeCases), MemberType = typeof(NarrowWindowTests))]
    public void Home_is_read_whole_whatever_it_shows(string scene, string language, double scale) => AvaloniaSkia.Run(() =>
        MainTourAvalonia.WithMain(language, new Size(1040, 660), scale, (window, _, _) =>
        {
            MainTourAvalonia.Settle(window);
            Assert.Empty(Cut(window));
        }, scene));

    private static IEnumerable<ClippedText> Cut(Window window)
    {
        // A heading trims itself and then carries the whole title in its tooltip.
        foreach (var heading in window.GetVisualDescendants().OfType<Ornament>().Where(o => o.IsEffectivelyVisible && Equals(ToolTip.GetTip(o), o.Text)))
        {
            yield return new ClippedText(heading.Text!, "ends in an ellipsis", Place(heading));
        }

        foreach (var block in window.GetVisualDescendants().OfType<TextBlock>().Where(b => b.IsEffectivelyVisible))
        {
            var text = block.Text ?? block.Inlines?.Text ?? string.Empty;
            if (text.Trim().Length > 1 && Why(block, text) is { } why)
            {
                yield return new ClippedText(text, why, Place(block));
            }
        }
    }

    private static string? Why(TextBlock block, string text)
    {
        var layout = block.TextLayout;
        var has = block.Bounds.Width - block.Padding.Left - block.Padding.Right;
        if (block.Bounds.Width <= 0)
        {
            return "has no room at all";
        }

        if (layout.TextLines.Any(l => l.HasCollapsed))
        {
            return string.Create(CultureInfo.InvariantCulture, $"ends in an ellipsis, has {has:0}");
        }

        foreach (var line in layout.TextLines.SkipLast(1))
        {
            var end = line.FirstTextSourceIndex + line.Length;
            if (end > 0 && end < text.Length && char.IsLetter(text[end - 1]) && char.IsLetter(text[end]))
            {
                return string.Create(CultureInfo.InvariantCulture, $"breaks a word at {end}, has {has:0}");
            }
        }

        if (layout.Width > has + 1)
        {
            return string.Create(CultureInfo.InvariantCulture, $"wants {layout.Width:0} wide, has {has:0}");
        }

        if (layout.Height > block.Bounds.Height + 2)
        {
            return string.Create(CultureInfo.InvariantCulture, $"wants {layout.Height:0} high, has {block.Bounds.Height:0}");
        }

        // The sides an ancestor cuts off; up and down a page scrolls.
        var box = new Rect(0, 0, Math.Min(block.Bounds.Width, layout.Width), block.Bounds.Height);
        foreach (var at in block.GetVisualAncestors().OfType<Control>().Where(a => a.ClipToBounds && a is not ScrollContentPresenter { CanHorizontallyScroll: true }))
        {
            var here = box.TransformToAABB(block.TransformToVisual(at)!.Value);
            if (here.Left < -1 || here.Right > at.Bounds.Width + 1)
            {
                return string.Create(CultureInfo.InvariantCulture, $"cut at the side by {at.GetType().Name}: {here.Left:0}-{here.Right:0} of {at.Bounds.Width:0}");
            }
        }

        return null;
    }

    private static string Place(Control block) => string.Join(" < ", block.GetVisualAncestors().OfType<Control>()
        .Where(a => a is UserControl || a.Name is { Length: > 0 } && a.TemplatedParent is null).Take(2).Select(a => a.GetType().Name + "#" + a.Name));
}
