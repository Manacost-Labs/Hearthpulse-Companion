using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Hearthpulse.Core;
using Hearthpulse.UI.Overlay;
using Hearthpulse.Core.Localization;

namespace Hearthpulse.Tests;

/// <summary>
/// Layout mode shows every panel at once, each as a placeholder at its default spot. The placeholders are laid out here
/// from both overlay files (alignment, margin, minimum width, placeholder alignment) with an estimated label width, and
/// must not lie on top of each other in either language: the last render had "Choice" over "Tavern hints" and "Secrets"
/// over "Opponent's hand". No fonts or windows are needed, so it runs on every platform.
/// </summary>
public sealed class OverlayLayoutTests
{
    private const double SurfaceWidth = 1920;
    private const double SurfaceHeight = 1080;

    // The placeholder template: MinWidth 200, MinHeight 36, 16,8 padding around a 13 px title (and an 11 px hint line),
    // a dashed frame 4 units outside it (two frames may touch: 3 units are counted).
    private const double MinWidth = 200;
    private const double MinHeight = 36;
    private const double HintedHeight = 50;
    private const double FramePad = 3;

    public static TheoryData<string, string> Surfaces() => new()
    {
        { "src/Hearthpulse.App/Overlay/OverlayWindow.xaml", Loc.English },
        { "src/Hearthpulse.App/Overlay/OverlayWindow.xaml", Loc.Russian },
        { "src/Hearthpulse.UI/Overlay/OverlayView.axaml", Loc.English },
        { "src/Hearthpulse.UI/Overlay/OverlayView.axaml", Loc.Russian },
    };

    [Theory]
    [MemberData(nameof(Surfaces))]
    public void Layout_placeholders_do_not_overlap(string file, string language)
    {
        var placeholders = Panels(file).Select(p => (p.Id, Rect: Placeholder(p, Loc.Table(language)))).ToList();
        var overlaps = new List<string>();
        for (var i = 0; i < placeholders.Count; i++)
        {
            for (var j = i + 1; j < placeholders.Count; j++)
            {
                if (Intersects(placeholders[i].Rect, placeholders[j].Rect))
                {
                    overlaps.Add($"{placeholders[i].Id} {placeholders[i].Rect} / {placeholders[j].Id} {placeholders[j].Rect}");
                }
            }
        }

        Assert.True(overlaps.Count == 0, string.Join(Environment.NewLine, overlaps));
    }

    [Fact]
    public void Both_overlays_place_their_panels_and_placeholders_alike()
    {
        var wpf = Panels("src/Hearthpulse.App/Overlay/OverlayWindow.xaml").ToDictionary(p => p.Id);
        var ava = Panels("src/Hearthpulse.UI/Overlay/OverlayView.axaml").ToDictionary(p => p.Id);

        Assert.Equal(wpf.Keys.Order(StringComparer.Ordinal), ava.Keys.Order(StringComparer.Ordinal));
        Assert.All(wpf.Values, p => Assert.Equal(p, ava[p.Id]));
    }

    /// <summary>
    /// Panels declared later draw on top. The opponent's window ("lobby-popup") opens over the tab strip (its open panel)
    /// and the lobby panel, so both are declared before it.
    /// </summary>
    [Theory]
    [InlineData("src/Hearthpulse.App/Overlay/OverlayWindow.xaml")]
    [InlineData("src/Hearthpulse.UI/Overlay/OverlayView.axaml")]
    public void The_opponent_window_draws_over_the_strip_and_the_lobby(string file)
    {
        var ids = Panels(file).Select(p => p.Id).ToList();
        Assert.InRange(ids.IndexOf("bg-hub"), 0, ids.IndexOf("lobby-popup") - 1);
        Assert.InRange(ids.IndexOf("bg-lobby"), 0, ids.IndexOf("lobby-popup") - 1);
        Assert.DoesNotContain("bgbar", ids);
        Assert.DoesNotContain("bg-timewarp-pool", ids);
    }

    /// <summary>
    /// The Battlegrounds buttons, the turn with the tribes and the open Library at their default spots on 16:9, 16:10, 4:3
    /// and 21:9 screens at overlay scales 0.7, 1 and 1.6 (the surface is 1080 / scale units high, its width follows the
    /// screen; the game, the leaderboard and the tavern with it, keeps its size on screen). The buttons and the turn stand
    /// above the tavern's cards and clear of the leaderboard; the Library stands beside the table where the screen has the
    /// field for it, and ends above the End Turn button where it has not.
    /// </summary>
    [Theory]
    [InlineData(1920.0)]
    [InlineData(1728.0)]
    [InlineData(1440.0)]
    [InlineData(2520.0)]
    public void Hub_turn_and_library_keep_clear_of_the_leaderboard_table_and_tavern_at_every_scale(double screenWidth)
    {
        foreach (var file in new[] { "src/Hearthpulse.App/Overlay/OverlayWindow.xaml", "src/Hearthpulse.UI/Overlay/OverlayView.axaml" })
        {
            var panels = Panels(file).ToDictionary(p => p.Id);
            var attributes = PanelAttributes(file);
            Assert.Equal(("True", "lobby"), (attributes["bg-hub"].GetValueOrDefault("FitsHeight"), attributes["bg-hub"].GetValueOrDefault("EndsAbove")));
            Assert.Equal("True", attributes["bg-lobby"].GetValueOrDefault("FitsHeight"));
            // The turn's spot is one on the game's table: it keeps it at any overlay scale and on any screen.
            Assert.Equal(("True", "True"), (attributes["bg-turn"].GetValueOrDefault("GameSpot"), attributes["bg-turn"].GetValueOrDefault("OnTable")));
            Assert.Equal(("Right", "Top", LibraryLayout.HubTop, LibraryLayout.Side), (panels["bg-hub"].Horizontal, panels["bg-hub"].Vertical, panels["bg-hub"].Margin.Top, panels["bg-hub"].Margin.Right));

            foreach (var scale in new[] { 0.7, 1.0, 1.6 })
            {
                var width = screenWidth / scale;
                var height = SurfaceHeight / scale;
                var at = $"{file} {screenWidth}x1080 at {scale}";
                var badges = (X: (width - (height * 4 / 3)) / 2, Y: AppSettings.DefaultLeaderboardTop * height,
                    W: ((AppSettings.DefaultLeaderboardWidth + LeaderboardGeometry.Gap) * height) + OverlayViewModel.BgBadgeLabelWidth, H: AppSettings.DefaultLeaderboardSlotHeight * 8 * height);

                var row = Box(panels["bg-hub"], ButtonRowWidth, ButtonRowHeight, width, height);
                Assert.True(row.X >= 0, $"{at}: buttons {row} off the side of {width}");
                Assert.True(row.Y + row.H <= TavernRowTop * height, $"{at}: buttons {row} over the tavern's cards");

                var zoom = MedalLayout.Zoom(scale);
                var turn = (X: PanelLayout.TableLeft(panels["bg-turn"].Margin.Left, width, scale), Y: panels["bg-turn"].Margin.Top / scale, W: TurnWidth * zoom, H: 52 * zoom);
                Assert.Equal((screenWidth / 2) - 644, turn.X * scale, 3);
                Assert.False(Intersects(turn, badges), $"{at}: turn {turn} / leaderboard {badges}");
                Assert.False(Intersects(turn, row), $"{at}: turn {turn} / buttons {row}");

                var size = LibraryLayout.Size(width, height);
                var library = (X: width - LibraryLayout.Side - size.Width, Y: LibraryLayout.HubTop + LibraryLayout.UnderButtons, W: size.Width, H: size.Height);
                Assert.True(library.Y + library.H <= height, $"{at}: library {library} off the bottom of {height}");
                if (scale == 1.0)
                {
                    Assert.Equal(screenWidth < 1920, size.Short);
                }

                if (size.Short)
                {
                    // The End Turn button's top (448 of 1080); at a large scale the panel keeps a few rows' height.
                    Assert.True(library.Y + library.H <= (448 / scale) + 0.01 || Math.Abs(library.H - PanelLayout.FitFloor) < 0.01, $"{at}: library {library} over End Turn");
                }
                else
                {
                    Assert.True(library.X * scale >= (screenWidth / 2) + 683 - 0.01, $"{at}: library {library} over the table");
                }

                // Two cards of the game a player can read on every screen.
                var card = (size.Width - 4 - (2 * LibraryLayout.Padding(size.Width))) / 2 * scale;
                Assert.True(card >= 64, $"{at}: cards {card} wide");
            }
        }
    }

    // Three buttons (Russian "Библиотека", "Стратегии", "Хроно"), 44 high.
    private const double ButtonRowWidth = 400;
    private const double ButtonRowHeight = 44;

    // The turn's token and five tribes.
    private const double TurnWidth = 340;

    // The tavern's cards start at 0.297 of the game's height (HDT).
    private const double TavernRowTop = 0.297;

    private static Dictionary<string, Dictionary<string, string>> PanelAttributes(string file) =>
        XDocument.Load(Path.Combine(RepoFiles.Root, file)).Root!.Descendants()
            .Where(e => e.Name.LocalName == "MovablePanel")
            .ToDictionary(e => e.Attribute("Id")!.Value, e => e.Attributes().ToDictionary(a => a.Name.LocalName, a => a.Value));

    private static (double X, double Y, double W, double H) Box(Panel panel, double width, double height, double surfaceWidth, double surfaceHeight, double marginScale = 1) =>
        (Place(panel.Horizontal, panel.Margin.Left * marginScale, panel.Margin.Right * marginScale, width, surfaceWidth),
         Place(panel.Vertical, panel.Margin.Top * marginScale, panel.Margin.Bottom * marginScale, height, surfaceHeight), width, height);

    private sealed record Panel(string Id, string TitleKey, bool Hinted, string Horizontal, string Vertical, (double Left, double Top, double Right, double Bottom) Margin, double MinWidth, string PlaceholderAlignment, (double Left, double Top, double Right, double Bottom) PlaceholderMargin);

    private static List<Panel> Panels(string file)
    {
        var root = XDocument.Load(Path.Combine(RepoFiles.Root, file)).Root!;
        var surface = root.Descendants().Single(e => e.Attribute(XName.Get("Name", "http://schemas.microsoft.com/winfx/2006/xaml"))?.Value == "Surface"
                                                      || e.Attribute("Name")?.Value == "Surface");
        return surface.Elements()
            .Where(e => e.Name.LocalName == "MovablePanel")
            .Select(e => new Panel(
                e.Attribute("Id")!.Value,
                LocKey(e.Attribute("Title")!.Value),
                e.Attribute("Hint") is not null,
                e.Attribute("HorizontalAlignment")?.Value ?? "Stretch",
                e.Attribute("VerticalAlignment")?.Value ?? "Stretch",
                Margin(e.Attribute("Margin")?.Value),
                e.Attribute("MinWidth")?.Value switch
                {
                    null => 0,
                    var v when v.Contains("HandPanelWidth", StringComparison.Ordinal) => Hearthpulse.UI.Overlay.OverlayViewModel.HandPanelWidth,
                    // The pick rows are as wide as four cards of the game: at overlay scale 1 (this test's surface) 1360 and 1108.
                    var v when v.Contains("HeroRowWidth", StringComparison.Ordinal) => Hearthpulse.UI.Overlay.PickRowLayout.Heroes.RowWidth(1),
                    var v when v.Contains("TrinketRowWidth", StringComparison.Ordinal) => Hearthpulse.UI.Overlay.PickRowLayout.Trinkets.RowWidth(1),
                    var v when v.Contains("ChoiceRowWidth", StringComparison.Ordinal) => Hearthpulse.UI.Overlay.PickRowLayout.Choices.RowWidth(1),
                    // The tavern row is seven cards of the game wide on screen: at overlay scale 1, 966.
                    var v when v.Contains("TavernRowWidth", StringComparison.Ordinal) => Hearthpulse.UI.Overlay.OverlayViewModel.ShopRowWidth,
                    var v => double.Parse(v, CultureInfo.InvariantCulture),
                },
                e.Attribute("PlaceholderAlignment")?.Value ?? "Stretch",
                Margin(e.Attribute("PlaceholderMargin")?.Value)))
            .ToList();
    }

    private static (double, double, double, double) Margin(string? value)
    {
        var parts = (value ?? "0").Split(',').Select(v => double.Parse(v, CultureInfo.InvariantCulture)).ToArray();
        return parts.Length == 4 ? (parts[0], parts[1], parts[2], parts[3]) : (parts[0], parts[0], parts[0], parts[0]);
    }

    private static string LocKey(string title) => Regex.Match(title, @"\{i:Loc\s+([A-Za-z0-9_.-]+)\s*\}").Groups[1].Value;

    /// <summary>The placeholder's frame on the surface, from the panel's default alignment and margin.</summary>
    private static (double X, double Y, double W, double H) Placeholder(Panel panel, IReadOnlyDictionary<string, string> texts)
    {
        // A 13 px SemiBold title runs about 7.4 units a character; the label never gets narrower than the template's minimum.
        var label = Math.Max(MinWidth, (texts[panel.TitleKey].Length * 7.4) + 34);
        var height = panel.Hinted ? HintedHeight : MinHeight;
        var box = Math.Max(panel.MinWidth, label);
        var x = Place(panel.Horizontal, panel.Margin.Left + panel.PlaceholderMargin.Left, panel.Margin.Right + panel.PlaceholderMargin.Right, box, SurfaceWidth);
        var y = Place(panel.Vertical, panel.Margin.Top + panel.PlaceholderMargin.Top, panel.Margin.Bottom + panel.PlaceholderMargin.Bottom, height, SurfaceHeight);
        var labelX = panel.PlaceholderAlignment switch
        {
            "Left" => x,
            "Right" => x + box - label,
            "Center" => x + ((box - label) / 2),
            _ => x,
        };
        var width = panel.PlaceholderAlignment == "Stretch" ? box : label;
        return (labelX - FramePad, y - FramePad, width + (2 * FramePad), height + (2 * FramePad));
    }

    private static double Place(string alignment, double before, double after, double size, double room) => alignment switch
    {
        "Left" or "Top" => before,
        "Right" or "Bottom" => room - after - size,
        _ => before + ((room - before - after - size) / 2),
    };

    private static bool Intersects((double X, double Y, double W, double H) a, (double X, double Y, double W, double H) b) =>
        a.X < b.X + b.W && b.X < a.X + a.W && a.Y < b.Y + b.H && b.Y < a.Y + a.H;
}
