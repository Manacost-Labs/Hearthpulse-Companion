#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Main;
#else
namespace Hearthpulse.UI.Main;
#endif

/// <summary>Who stands on a page's stage before a game there (card ids of finished art, <see cref="StageViewModel"/>).</summary>
public static class StageHosts
{
    /// <summary>Harth Stonebrew, the innkeeper: Constructed, Arena and Brawl.</summary>
    public const string Innkeeper = "GIFT_01";

    /// <summary>Bob: Battlegrounds.</summary>
    public const string Bob = "TB_BaconShopBob";
}
