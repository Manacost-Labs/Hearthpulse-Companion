using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Hearthpulse.App.Controls;
using Hearthpulse.App.Main;
using Hearthpulse.Core;
using Hearthpulse.Core.Localization;
using Xunit.Abstractions;

namespace Hearthpulse.Presentation.Tests;

/// <summary>
/// The smallest window (1040 x 660) with the interface at 100 % and at its largest, 120 %: every word of the app's own on every page is read
/// whole, in Russian and English. The Avalonia twin is <see cref="NarrowWindowAvaloniaTests"/>.
/// </summary>
public sealed class NarrowWindowTests(ITestOutputHelper output)
{
    private static readonly Uri AppFonts = new("pack://application:,,,/Hearthpulse;component/");

    [Theory]
    [InlineData(Loc.English, 1)]
    [InlineData(Loc.Russian, 1)]
    [InlineData(Loc.English, AppSettings.MaxInterfaceScale)]
    [InlineData(Loc.Russian, AppSettings.MaxInterfaceScale)]
    public void No_word_of_the_app_is_cut_in_the_smallest_window(string language, double scale) => MainTour.WithMain(language, new Size(1040, 660), scale, (window, model) =>
    {
        var ours = new List<string>();
        void Check(string page)
        {
            MainTour.Pump();
            UseAppFonts(window);
            MainTour.Pump();
            foreach (var cut in Cut(window).Distinct())
            {
                output.WriteLine($"{(cut.Ours(language) ? "OURS" : "data")} {page}: {cut}");
                if (cut.Ours(language))
                {
                    ours.Add($"{page}: {cut}");
                }
            }
        }

        MainTour.Visit(window, model, Check);
        for (var step = 0; step < MainViewModel.SetupStepKeys.Count; step++)
        {
            model.ShowSetup(step);
            Check("Setup " + step);
        }

        Assert.True(ours.Count == 0, string.Join('\n', ours));
    });

    [Theory]
    [MemberData(nameof(HomeCases))]
    public void Home_is_read_whole_whatever_it_shows(string scene, string language, double scale) => MainTour.WithMain(language, new Size(1040, 660), scale, (window, _) =>
    {
        MainTour.Pump();
        UseAppFonts(window);
        MainTour.Pump();
        Assert.Empty(Cut(window));
    }, scene);

    public static TheoryData<string, string, double> HomeCases()
    {
        var cases = new TheoryData<string, string, double>();
        foreach (var scene in new[] { HomeScenes.Board, HomeScenes.Cards, HomeScenes.NewPlayer })
        {
            foreach (var language in new[] { Loc.English, Loc.Russian })
            {
                cases.Add(scene, language, 1);
                cases.Add(scene, language, AppSettings.MaxInterfaceScale);
            }
        }

        return cases;
    }

    /// <summary>The theme names its fonts by the app's own address, which is empty in a test host: the same files, named in full.</summary>
    private static void UseAppFonts(Window window)
    {
        foreach (var block in All<TextBlock>(window))
        {
            var name = block.FontFamily.Source.Split('#', ',').FirstOrDefault(n => n is "Manrope" or "Rubik" or "Material Design Icons");
            if (name is not null && block.FontFamily.BaseUri != AppFonts)
            {
                block.FontFamily = new FontFamily(AppFonts, "./Assets/Fonts/#" + name);
            }
        }
    }

    private static IEnumerable<ClippedText> Cut(Window window)
    {
        // A heading trims itself and then carries the whole title in its tooltip.
        foreach (var heading in All<Ornament>(window).Where(o => o.IsVisible && Equals(o.ToolTip, o.Text)))
        {
            yield return new ClippedText(heading.Text, "ends in an ellipsis", Place(heading));
        }

        foreach (var block in All<TextBlock>(window).Where(b => b.IsVisible && b.Text.Trim().Length > 1))
        {
            var why = Why(block, window);
            if (why is not null)
            {
                yield return new ClippedText(block.Text, why, Place(block));
            }
        }
    }

    private static string? Why(TextBlock block, Window window)
    {
        double Width(string text) => Measure(block, text).WidthIncludingTrailingWhitespace;
        var wants = block.TextWrapping == TextWrapping.NoWrap ? Width(block.Text) : block.Text.Split([' ', '\n', '\u00a0'], StringSplitOptions.RemoveEmptyEntries).Max(Width);
        var has = block.ActualWidth - block.Padding.Left - block.Padding.Right;
        if (wants > has + 1)
        {
            return string.Create(CultureInfo.InvariantCulture, $"wants {wants:0} wide, has {has:0}");
        }

        if (block.TextWrapping != TextWrapping.NoWrap)
        {
            var whole = Measure(block, block.Text);
            whole.MaxTextWidth = Math.Max(1, has + 0.5);
            if (whole.Height > block.ActualHeight - block.Padding.Top - block.Padding.Bottom + 2)
            {
                return string.Create(CultureInfo.InvariantCulture, $"wants {whole.Height:0} high, has {block.ActualHeight:0}");
            }
        }

        // The sides an ancestor cuts off. Up and down a page scrolls, so only a clip of the text's own cell counts there.
        var line = new Rect(0, 0, Math.Min(block.ActualWidth, wants), block.ActualHeight);
        for (DependencyObject at = block; at is Visual visual && !Equals(at, window); at = VisualTreeHelper.GetParent(at))
        {
            if (VisualTreeHelper.GetClip(visual)?.Bounds is not { IsEmpty: false } clip || at is ScrollContentPresenter { CanHorizontallyScroll: true })
            {
                continue;
            }

            var box = Equals(at, block) ? line : block.TransformToAncestor(visual).TransformBounds(line);
            if (box.Left < clip.Left - 1 || box.Right > clip.Right + 1)
            {
                return string.Create(CultureInfo.InvariantCulture, $"cut at the side by {at.GetType().Name}: {box.Left:0}-{box.Right:0} of {clip.Left:0}-{clip.Right:0}");
            }
        }

        return null;
    }

    private static FormattedText Measure(TextBlock block, string text) => new(text, CultureInfo.CurrentUICulture, block.FlowDirection,
        new Typeface(block.FontFamily, block.FontStyle, block.FontWeight, block.FontStretch), block.FontSize, Brushes.Black, null, TextOptions.GetTextFormattingMode(block), 1);

    private static string Place(DependencyObject block)
    {
        var path = new List<string>();
        for (var at = VisualTreeHelper.GetParent(block); at is not null && path.Count < 2; at = VisualTreeHelper.GetParent(at))
        {
            if (at is UserControl or FrameworkElement { Name.Length: > 0, TemplatedParent: null } or Control and not (ContentControl or ItemsControl))
            {
                path.Add(at.GetType().Name + "#" + ((FrameworkElement)at).Name);
            }
        }

        return string.Join(" < ", path);
    }

    private static IEnumerable<T> All<T>(DependencyObject root)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T found)
            {
                yield return found;
            }

            foreach (var nested in All<T>(child))
            {
                yield return nested;
            }
        }
    }
}
