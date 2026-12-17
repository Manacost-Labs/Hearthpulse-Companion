#if HEARTHPULSE_WPF
using Hearthpulse.App.Infrastructure;
#else
using Hearthpulse.UI.Infrastructure;
#endif
using Hearthpulse.Core;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Replay;
using Hearthpulse.Core.Replay3D;

#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Main.Match;
#else
namespace Hearthpulse.UI.Main.Match;
#endif

/// <summary>
/// "3D replay" in the match page's header (<c>docs/replay-3d.md</c>): the game's file played by the hearthpulse-replay
/// player in a window of its own, at the step on screen. The steps are the same: the player folds a Battlegrounds file
/// as <see cref="BattlegroundsMatchReplay"/> and a Constructed one as <see cref="MatchReplay"/> does.
/// </summary>
public sealed partial class MatchViewModel
{
    private ReplayShelf _replay3DShelf;
    private string? _replay3DName;

    /// <summary>
    /// The button shows for a game the player can play (a Constructed replay or a Battlegrounds step-by-step one) whose
    /// file is the player's own (Recent or Saved; an imported file is not served), in an app built with the player.
    /// </summary>
    public bool ShowReplay3D => HasPlayer && _owner.ReplayPlayer is not null && ReplayPlayerServer.Serves(_replay3DShelf, _replay3DName);

    public string Replay3DTip => Loc.T("Replay3D.OpenTip");

    /// <summary>The opened game's file for the button (no disk read: where it is now is looked up on the click).</summary>
    internal void SetReplay3D(ReplayShelf shelf, string? fileName)
    {
        _replay3DShelf = shelf;
        _replay3DName = fileName;
        Raise(nameof(ShowReplay3D));
        Raise(nameof(Replay3DTip));
    }

    /// <summary>
    /// The window to open for the game on screen, at the step on screen; null when it cannot play (the file went). The
    /// view opens it, or brings up the one already open for this game (<see cref="Replay3DViewModel.Key"/>).
    /// </summary>
    public async Task<Replay3DViewModel?> Replay3DAsync()
    {
        if (_owner.ReplayPlayer is not { } server || _replay3DName is not { } name || Header is not { } header)
        {
            return null;
        }

        var shelf = _replay3DShelf;
        var step = Frame;
        var language = Loc.Instance.Language;
        var (state, url) = await _owner.Background.RunAsync(() =>
        {
            var now = server.State;
            return server.Locate(shelf, name) is { } found ? (now, server.UrlFor(found, name, language, step)) : (now, (Uri?)null);
        }).ConfigureAwait(true);
        if (url is null)
        {
            Diag.Info($"3D replay: {shelf}/{name} is gone");
            return null;
        }

        return new Replay3DViewModel(server, name, TitleOf(header), url, state, _owner.Settings.HearthstonePath)
        {
            Background = _owner.Background,
        };
    }

    /// <summary>The heroes and the mode: "Rogue vs Mage · Ranked · Standard · …", or the Battlegrounds title.</summary>
    private string TitleOf(MatchHeader header) => IsBattlegrounds
        ? header.Title
        : string.Join(" · ", new[] { Loc.F("Replay3D.Versus", header.Local.Hero, header.Opponent.Hero), header.Subtitle }.Where(s => s.Length > 0));
}
