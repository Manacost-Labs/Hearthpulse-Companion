using Hearthpulse.Core;

#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Main;
#else
namespace Hearthpulse.UI.Main;
#endif

/// <summary>
/// A card of the Collection page's card browser: its render, the copies owned as a badge ("×2"; none on a card not owned,
/// which shows dimmed), the line under the large card on hover and its name for screen readers.
/// </summary>
public sealed record CollectionCardView(string CardId, string Name, string Badge, string Caption, string A11y, double ArtOpacity) : IImmutableView
{
    public bool HasBadge => Badge.Length > 0;
}

/// <summary>An item of a card browser list (class, set, rarity): its key ("" for every card), its words and a set's symbol.</summary>
public sealed record CollectionCardChoice(string Key, string Label, string Set) : IImmutableView
{
    public bool HasSet => Set.Length > 0;
}
