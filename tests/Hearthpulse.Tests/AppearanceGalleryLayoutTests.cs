using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.VisualTree;
using Hearthpulse.Core;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Localization;
using Hearthpulse.UI.Main;

namespace Hearthpulse.Tests;

/// <summary>
/// Settings → Appearance in Avalonia (r13): the theme gallery wraps into rows of tiles at least
/// <see cref="ThemeChoice.GalleryTileMinWidth"/> wide, stretched so the last column ends at the section's edge.
/// </summary>
[Collection(nameof(GlobalLanguage))]
public sealed class AppearanceGalleryLayoutTests
{
    public AppearanceGalleryLayoutTests() => LocBindingTests.Headless.Run(() => Loc.Instance.SetLanguage(Loc.Russian));

    [Theory]
    [InlineData(1260)]
    [InlineData(1040)]
    public void The_gallery_wraps_its_tiles_into_rows_that_fill_the_width(double width) => LocBindingTests.Headless.Run(() =>
    {
        var theme = PageRowsPanelAvaloniaTests.Theme();
        var model = new MainViewModel(HistoryStore.InMemory(), new AppSettings(), TestDataFolder.App) { SaveSettings = _ => { } };
        var view = new MainView { DataContext = model };
        var window = new Window { Width = width, Height = 900 };
        window.Resources["UiFont"] = FontFamily.Default;
        window.Content = view;
        window.Show();
        try
        {
            view.ShowPage("Settings");
            view.ShowSettingsTab("Appearance");
            PageRowsPanelAvaloniaTests.Settle(window);

            var gallery = view.GetVisualDescendants().OfType<ItemsControl>().Single(i => i.Name == "Gallery");
            var tiles = gallery.GetVisualDescendants().OfType<Button>().Where(b => b.Classes.Contains("themeSwatch")).ToList();
            Assert.Equal(model.Themes.Count, tiles.Count);
            var rights = new List<double>();
            foreach (var tile in tiles)
            {
                Assert.True(tile.Bounds.Width >= ThemeChoice.GalleryTileMinWidth, $"a tile is {tile.Bounds.Width} wide");
                rights.Add(tile.TranslatePoint(new Point(tile.Bounds.Width, 0), gallery)!.Value.X);
            }

            Assert.True(tiles.Select(t => t.TranslatePoint(default, gallery)!.Value.Y).Distinct().Count() > 1, "the tiles wrap into rows");
            // The last column ends where the gallery does, less the swatch's gap that the gallery's -8 margin gives back
            Assert.Equal(gallery.Bounds.Width - ThemeChoice.GalleryTileGap, rights.Max(), 1);
        }
        finally
        {
            window.Close();
            Application.Current!.Styles.Remove(theme);
        }
    });
}
