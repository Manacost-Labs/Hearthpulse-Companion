using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Headless;
using Hearthpulse.Core;
using Hearthpulse.UI.Infrastructure;
using Hearthpulse.UI.Main;

namespace Hearthpulse.Presentation.Tests;

/// <summary>The Avalonia window's backdrop is kept as a picture (MainView.axaml): a new theme has to reach it.</summary>
public sealed class ContentPlateTests
{
    [Fact]
    public void The_backdrop_follows_a_new_theme() => AvaloniaSkia.Run(() =>
    {
        var app = Avalonia.Application.Current!;
        var window = new Window { Width = 1100, Height = 700, Content = new MainView() };
        try
        {
            window.Show();
            var tavern = Pixel(window);
            Assert.True(ThemeEngine.Apply(app, ThemePalette.Resolve("Frost", 0, 0, 0)));
            ThemeEngine.Repaint(window);
            Assert.NotEqual(tavern, Pixel(window));
        }
        finally
        {
            ThemeEngine.Apply(app, ThemePalette.Resolve(ThemePalette.DefaultName, 0, 0, 0));
            window.Close();
        }
    });

    /// <summary>A pixel of the plate below the page.</summary>
    private static int Pixel(Window window)
    {
        for (var frame = 0; frame < 4; frame++)
        {
            AvaloniaSkia.Draw();
        }

        using var picture = window.CaptureRenderedFrame()!;
        var bytes = Marshal.AllocHGlobal(4);
        try
        {
            picture.CopyPixels(new Avalonia.PixelRect(picture.PixelSize.Width - 12, picture.PixelSize.Height - 40, 1, 1), bytes, 4, 4);
            return Marshal.ReadInt32(bytes);
        }
        finally
        {
            Marshal.FreeHGlobal(bytes);
        }
    }
}
