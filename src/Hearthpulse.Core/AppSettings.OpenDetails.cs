namespace Hearthpulse.Core;

/// <summary>The overlay tokens whose details the player left open.</summary>
public sealed partial class AppSettings
{
    /// <summary>
    /// Ids of the overlay panels ("opponent-archetype", "graveyard", "arena-draft") whose token shows its details under
    /// it: a click on the token opens or closes them, kept between runs. Empty by default: the tokens alone.
    /// </summary>
    public List<string> OpenDetails { get; set; } = [];

    private void NormalizeOpenDetails() =>
        OpenDetails = [.. (OpenDetails ?? []).Where(id => !string.IsNullOrWhiteSpace(id)).Distinct(StringComparer.Ordinal)];
}
