using Hearthpulse.Core.Localization;

namespace Hearthpulse.Presentation.Tests;

/// <summary>A text of a page that the player does not read whole, and how much of it is missing.</summary>
internal sealed record ClippedText(string Text, string Why, string Place)
{
    /// <summary>
    /// The app's own words, as they stand in the string files: a deck, a player or a card may be longer than its cell and
    /// ends in an ellipsis with a tooltip, a button or a heading may not.
    /// </summary>
    public bool Ours(string language) => Loc.Table(language).Values.Contains(Text, StringComparer.Ordinal);

    public override string ToString() => $"\"{Text}\" {Why} in {Place}";
}
