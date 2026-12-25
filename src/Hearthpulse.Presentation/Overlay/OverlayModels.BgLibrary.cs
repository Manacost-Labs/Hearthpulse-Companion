using Hearthpulse.Core;
#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Overlay;
#else
namespace Hearthpulse.UI.Overlay;
#endif

/// <summary>
/// A group's head in the Library's flat list (<c>OverlayViewModel.BrowserLines</c>): its tribe's emblem or the pin, title
/// and number of cards. A tribe of the lobby filters the list with a click on its head (<see cref="CanFilter"/>); while
/// tribes are chosen, the others keep only their heads (<see cref="Folded"/>). Values only, so an unchanged head stays.
/// </summary>
public sealed record BrowserHead(string Title, string Tribe, bool Pinned, int Count) : IImmutableView
{
    public bool HasTribe => Tribe.Length > 0;

    /// <summary>A click on the head chooses its tribe or takes it off (<c>SelectTribe</c>).</summary>
    public bool CanFilter { get; init; }

    /// <summary>The list shows chosen tribes only and this is one of them.</summary>
    public bool Chosen { get; init; }

    /// <summary>The list shows chosen tribes only and this is none of them: no cards under the head.</summary>
    public bool Folded { get; init; }

    /// <summary>What a click does, in words; empty when the head is no filter.</summary>
    public string Tip { get; init; } = string.Empty;
}

/// <summary>
/// Two cards side by side under their group's head in the Library's flat list; the last line of an odd group has one.
/// <see cref="GroupIndex"/> keeps a pinned minion's line apart from its line in its tribe's group: a virtualizing list
/// needs no two lines equal.
/// </summary>
public sealed record BrowserPair(BrowserCard Left, BrowserCard? Right, int GroupIndex) : IImmutableView
{
    public bool HasRight => Right is not null;
}
