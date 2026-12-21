#if HEARTHPULSE_WPF
using Hearthpulse.App.Infrastructure;
#else
using Hearthpulse.UI.Infrastructure;
#endif
using System.IO;
using Hearthpulse.Core;
using Hearthpulse.Core.Localization;

#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Main.Match;
#else
namespace Hearthpulse.UI.Main.Match;
#endif

/// <summary>
/// The match header's toolbar (owner, 2026-12-17: «эти кнопки должны быть лучше и чтобы они работали»): Screenshot, Deck,
/// Favourite, Share, Board (the final board's picture, MatchViewModel.Share.cs) and Open, always in the same places with
/// an icon and a short label. A button with nothing to act on
/// stays, disabled, and its tooltip says why; every result shows in the header's status line.
/// </summary>
public sealed partial class MatchViewModel
{
    private RelayCommand? _copyDeckCode;
    private string? _headerStatusFile;
    private ProfileMarker? _headerProfile;

    // ----- Screenshot -----

    /// <summary>The page has a tab to capture: on Replay the step's table, else the tab on screen (Decks, Analysis...).</summary>
    public bool CanScreenshot => !Loading && (CanExportStep || ShowDecks || ShowAnalysis || ShowRounds || ShowLobby);

    public string ScreenshotTip => CanScreenshot
        ? Loc.T(CanExportStep ? "Match.Tool.ScreenshotStepTip" : "Match.Tool.ScreenshotTabTip")
        : Loc.T("Match.Tool.ScreenshotNone");

    /// <summary>Where screenshots go: Pictures\Hearthpulse (the home folder's Pictures where the system names none).</summary>
    public string ScreenshotFolder { get; set; } = DefaultScreenshotFolder();

    /// <summary>The picture's file name: the step on Replay ("Hearthpulse Step 34 · turn 7.png"), else the tab ("Hearthpulse Decks.png").</summary>
    public string ScreenshotFileName => CanExportStep ? StepFileName : SafeFileName(Loc.F("Match.Export.FileName", TabName));

    private string TabName => ScreenshotTab switch
    {
        "Decks" => Loc.T("Match.View.TabDecks"),
        "Analysis" => Loc.T("Match.View.TabAnalysis"),
        "Rounds" => Loc.T("Match.View.TabRounds"),
        "Lobby" => Loc.T("Match.View.TabLobby"),
        _ => string.Empty,
    };

    /// <summary>The tab on screen by its name ("Decks"), as the views name its panel ("DecksPanel"); empty on Replay.</summary>
    public string ScreenshotTab => CanExportStep ? string.Empty
        : ShowDecks ? "Decks" : ShowAnalysis ? "Analysis" : ShowRounds ? "Rounds" : ShowLobby ? "Lobby" : string.Empty;

    /// <summary>
    /// The view drew the tab as PNG: it is written to <see cref="ScreenshotFolder"/> under a name no file has yet, and the
    /// status line shows the path with "Open the folder". No dialog: one click, one file.
    /// </summary>
    public void SaveScreenshot(byte[] png)
    {
        try
        {
            Directory.CreateDirectory(ScreenshotFolder);
            var path = FreePath(ScreenshotFolder, ScreenshotFileName);
            File.WriteAllBytes(path, png);
            StepExported(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            Diag.Error("Saving the screenshot failed", ex);
            ShowHeaderStatus(Loc.F("Match.Tool.ScreenshotFailed", ScreenshotFolder), "Loss", IconFailed, folder: false);
        }
    }

    /// <summary>"Hearthpulse Decks.png", else "Hearthpulse Decks (2).png" and on: an earlier screenshot is never overwritten.</summary>
    internal static string FreePath(string folder, string fileName)
    {
        var path = Path.Combine(folder, fileName);
        var stem = Path.GetFileNameWithoutExtension(fileName);
        var extension = Path.GetExtension(fileName);
        for (var n = 2; File.Exists(path); n++)
        {
            path = Path.Combine(folder, $"{stem} ({n}){extension}");
        }

        return path;
    }

    internal static string SafeFileName(string name)
    {
        // The Windows set on every OS (Linux allows ':' and '?'), so a picture keeps its name when it is copied to Windows.
        var safe = new string(name.Select(c => c < ' ' || c is '<' or '>' or ':' or '"' or '/' or '\\' or '|' or '?' or '*' ? '-' : c).ToArray()).Trim();
        return (safe.Length > 0 ? safe : "Hearthpulse") + ".png";
    }

    private static string DefaultScreenshotFolder()
    {
        var pictures = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
        if (pictures.Length == 0)
        {
            pictures = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Pictures");
        }

        return Path.Combine(pictures, "Hearthpulse");
    }

    // ----- Deck: the game's deck code to the clipboard -----

    /// <summary>The view should put this text on the clipboard and report with <see cref="DeckCodeCopied"/>.</summary>
    public event Action<string>? CopyTextRequested;

    /// <summary>The game's deck code, empty for Battlegrounds or a game recorded without one.</summary>
    public string DeckCode => _page?.Game is { IsBattlegrounds: false, DeckCode: { Length: > 0 } code } ? code : string.Empty;

    public bool CanCopyDeck => DeckCode.Length > 0;

    public string CopyDeckTip => CanCopyDeck ? Loc.T("Match.Tool.DeckTip")
        : Loc.T(_page?.Game.IsBattlegrounds == true ? "Match.Tool.DeckBattlegrounds" : "Match.Tool.DeckNone");

    /// <summary>"Deck": the code goes to the clipboard (the view does it), the status line says so.</summary>
    public RelayCommand CopyDeckCode => _copyDeckCode ??= new RelayCommand(() =>
    {
        if (DeckCode is not { Length: > 0 } code)
        {
            return;
        }

        ClearHeaderStatus();
        if (CopyTextRequested is { } copy)
        {
            copy(code);
        }
        else
        {
            DeckCodeCopied(false);
        }
    });

    /// <summary>The view put the deck code on the clipboard, or could not (another program held it).</summary>
    public void DeckCodeCopied(bool copied) => ShowHeaderStatus(
        Loc.T(copied ? "Match.Tool.DeckCopied" : "Main.Meta.ClipboardBusy"), copied ? "Win" : "Loss", copied ? IconSaved : IconFailed, folder: false);

    // ----- Favourite, Share, Open: the game's library card -----

    /// <summary>The game's replay file is there: Favourite and Share act on it.</summary>
    public bool CanStarHeader => ShowHeaderActions;

    public bool HeaderStarred => _headerCard is { Starred: true };

    /// <summary>mdi-star when the game is in the favourites, mdi-star-outline when not.</summary>
    public string HeaderStarGlyph => HeaderStarred ? "\U000F04CE" : "\U000F04D2";

    public string HeaderStarLabel => Loc.T(HeaderStarred ? "Match.Tool.Starred" : "Match.Tool.Star");

    public string HeaderStarTip => ShowHeaderActions && _headerCard is { } card ? card.StarTip : Loc.T("Match.Tool.NoFile");

    public bool CanShareHeader => ShowHeaderActions;

    public string ShareHeaderTip => ShowHeaderActions ? Loc.T("Library.Share") : Loc.T("Match.Tool.NoFile");

    /// <summary>Open: the game's page on hearthpulse.net (uploaded first, asked); only the player's own recorded games.</summary>
    public bool CanOpenHeader => ShowHeaderBrowser;

    public string HeaderOpenLabel => Loc.T(HeaderCard is { SiteWork: SiteWork.Uploading } ? "Match.Tool.Cancel" : "Match.Tool.Open");

    public string HeaderOpenTip => ShowHeaderBrowser ? HeaderBrowserTip
        : Loc.T(ShowHeaderActions ? "Match.Tool.OpenImported" : "Match.Tool.NoFile");

    // ----- The game on the hearthpulse.net profile -----

    /// <summary>The History game's profile marker (sent, waiting, not sent and why); null: none shown.</summary>
    public ProfileMarker? HeaderProfile
    {
        get => _headerProfile;
        internal set
        {
            if (Set(ref _headerProfile, value))
            {
                Raise(nameof(HasHeaderProfile));
            }
        }
    }

    public bool HasHeaderProfile => _headerProfile is not null;

    /// <summary>The status line's file (a screenshot): "Open the folder" shows it there; null: the library's own link.</summary>
    private void ShowHeaderFile(string text, string path)
    {
        ShowHeaderStatus(text, "Win", IconSaved, folder: true);
        _headerStatusFile = path;
    }

    /// <summary>The header's buttons follow the tab, the game, its file and its star.</summary>
    private void RaiseHeaderTools()
    {
        Raise(nameof(CanScreenshot));
        Raise(nameof(ScreenshotTab));
        Raise(nameof(ScreenshotTip));
        Raise(nameof(DeckCode));
        Raise(nameof(CanCopyDeck));
        Raise(nameof(CopyDeckTip));
        Raise(nameof(CanStarHeader));
        Raise(nameof(HeaderStarred));
        Raise(nameof(HeaderStarGlyph));
        Raise(nameof(HeaderStarLabel));
        Raise(nameof(HeaderStarTip));
        Raise(nameof(CanShareHeader));
        Raise(nameof(ShareHeaderTip));
        Raise(nameof(CanShareBoard));
        Raise(nameof(ShareBoardTip));
        Raise(nameof(CanOpenHeader));
        Raise(nameof(HeaderOpenLabel));
        Raise(nameof(HeaderOpenTip));
    }
}
