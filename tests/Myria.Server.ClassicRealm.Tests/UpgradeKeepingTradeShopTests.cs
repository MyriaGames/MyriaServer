using Myria.Lib.Core.Entities.Characters;
using Myria.Lib.Core.Entities.Items;
using Myria.Lib.Core.Services.Builder;
using Xunit;

namespace Myria.Server.ClassicRealm.Tests;

/// <summary>
/// MONO-009 on main: trades and player shops rebuilt items from their id, so an upgraded or
/// high-quality piece arrived as a plain +0 one.
/// </summary>
[Collection("RealmDb")]
public class UpgradeKeepingTradeShopTests
{
    private const string Sword = "iron_sword";

    private static EquipmentItem Piece(int level, float quality) =>
        (EquipmentItem)ItemFactory.CreateItem(Sword, 1, level, quality)!;

    private static List<EquipmentItem> Swords(Character c) =>
        c.Inventory.Items.OfType<EquipmentItem>().Where(e => e.Id == Sword).ToList();

    private static async Task<(HubHarness realm, FakeCallerContext alice, FakeCallerContext bob, Character a, Character b)> TwoPlayersAsync()
    {
        var realm = await HubHarness.CreateAsync();
        var alice = realm.Connect("alice");
        var bob = realm.Connect("bob");
        Assert.True(await realm.Hub(alice).LoadCharacter("Alicechar"));
        Assert.True(await realm.Hub(bob).LoadCharacter("Bobchar"));
        return (realm, alice, bob, realm.Session.Get(alice.ConnectionId)!, realm.Session.Get(bob.ConnectionId)!);
    }

    [Fact]
    public async Task SellingToAnNpc_ByInstance_SellsExactlyThatPiece()
    {
        // CON-002: by id alone the first entry went - selling the +0 could sell the +10.
        var (realm, alice, _, a, _) = await TwoPlayersAsync();
        using var _r = realm;
        Assert.True(await realm.PlaceAsync(alice, 1));                // Royas: shop NPCs here
        Assert.True(a.Inventory.AddItem(Piece(10, 1.5f), a));
        Assert.True(a.Inventory.AddItem(Piece(0, 1f), a));

        var result = await realm.Hub(alice).SellItemToNpcInstance(Sword, 1, 0, 1f);

        Assert.True(result.Success, result.Reason);
        var kept = Assert.Single(Swords(a));
        Assert.Equal(10, kept.UpgradeLevel);

        var missing = await realm.Hub(alice).SellItemToNpcInstance(Sword, 1, 3, 1f);   // no +3 here
        Assert.False(missing.Success);
        Assert.Single(Swords(a));
    }

    [Fact]
    public async Task Trade_HandsOverTheExactPiece_WithItsUpgradeAndQuality()
    {
        var (realm, alice, bob, a, b) = await TwoPlayersAsync();
        using var _ = realm;
        Assert.True(a.Inventory.AddItem(Piece(0, 1f), a));
        Assert.True(a.Inventory.AddItem(Piece(5, 1.8f), a));

        var (tradeId, _) = realm.Trade.Propose(alice.ConnectionId, "Alicechar", "Bobchar");
        Assert.True(realm.Trade.Accept(bob.ConnectionId, "Bobchar", tradeId).Ok);
        await realm.Hub(alice).AddTradeItemInstance(Sword, 1, 5, 1.8f);
        await realm.Hub(alice).ConfirmTrade();
        await realm.Hub(bob).ConfirmTrade();

        var received = Assert.Single(Swords(b));
        Assert.Equal(5, received.UpgradeLevel);
        Assert.Equal(1.8f, received.CraftQuality, 3);
        var kept = Assert.Single(Swords(a));
        Assert.Equal(0, kept.UpgradeLevel);
    }

    [Fact]
    public async Task Trade_ByIdOnly_OffersEachPieceOnce_AndKeepsTheirUpgrades()
    {
        var (realm, alice, bob, a, b) = await TwoPlayersAsync();
        using var _ = realm;
        Assert.True(a.Inventory.AddItem(Piece(3, 1f), a));
        Assert.True(a.Inventory.AddItem(Piece(7, 1.2f), a));

        var (tradeId, _) = realm.Trade.Propose(alice.ConnectionId, "Alicechar", "Bobchar");
        Assert.True(realm.Trade.Accept(bob.ConnectionId, "Bobchar", tradeId).Ok);
        await realm.Hub(alice).AddTradeItem(Sword, 1);   // a 0.2.28 client: id only
        await realm.Hub(alice).AddTradeItem(Sword, 1);
        await realm.Hub(alice).AddTradeItem(Sword, 1);   // nothing left to offer: ignored
        Assert.Equal(new[] { 3, 7 }, realm.Trade.MyOffers(alice.ConnectionId).Select(o => o.UpgradeLevel).OrderBy(l => l));

        await realm.Hub(alice).ConfirmTrade();
        await realm.Hub(bob).ConfirmTrade();

        Assert.Empty(Swords(a));
        Assert.Equal(new[] { 3, 7 }, Swords(b).Select(s => s.UpgradeLevel).OrderBy(l => l));
    }

    [Fact]
    public async Task Shop_KeepsUpgrades_ThroughDepositPurchaseAndWithdrawal()
    {
        var (realm, alice, bob, a, b) = await TwoPlayersAsync();
        using var _ = realm;
        int cityRoom = -1;
        foreach (var room in Myria.Lib.Core.Services.RoomService.AllRooms
                     .Where(r => Myria.Lib.Core.Services.Regestries.CityRegistry.GetCityByRoom(r) is not null))
            if (await realm.PlaceAsync(alice, room.Id)) { cityRoom = room.Id; break; }
        Assert.NotEqual(-1, cityRoom);

        Assert.True(a.Inventory.AddItem(Piece(0, 1f), a));
        Assert.True(a.Inventory.AddItem(Piece(6, 2f), a));
        await realm.Hub(alice).OpenShop();
        Assert.True(await realm.Hub(alice).DepositShopItemInstance(Sword, 1, 6, 2f));
        Assert.True(await realm.Hub(alice).DepositShopItemInstance(Sword, 1, 0, 1f));
        await realm.Hub(alice).SetShopItemPriceInstance(Sword, 50, 6, 2f);

        var listed = Assert.Single(await realm.Hub(bob).BrowseShop("Alicechar"));
        Assert.Equal(6, listed.UpgradeLevel);

        b.Money.TryAdd(1000);
        await realm.Hub(bob).BuyFromShopInstance("Alicechar", Sword, 1, 6, 2f);
        var bought = Assert.Single(Swords(b));
        Assert.Equal(6, bought.UpgradeLevel);
        Assert.Equal(2f, bought.CraftQuality, 3);

        Assert.Equal(1, await realm.Hub(alice).WithdrawShopItemInstance(Sword, 1, 0, 1f));
        Assert.Equal(0, Assert.Single(Swords(a)).UpgradeLevel);
    }

    [Fact]
    public async Task Shop_ByIdOnly_DepositsThePieceWithItsUpgrade()
    {
        var (realm, alice, _, a, _) = await TwoPlayersAsync();
        using var r = realm;
        foreach (var room in Myria.Lib.Core.Services.RoomService.AllRooms
                     .Where(x => Myria.Lib.Core.Services.Regestries.CityRegistry.GetCityByRoom(x) is not null))
            if (await realm.PlaceAsync(alice, room.Id)) break;
        Assert.True(a.Inventory.AddItem(Piece(4, 1.5f), a));
        await realm.Hub(alice).OpenShop();

        Assert.True(await realm.Hub(alice).DepositShopItem(Sword, 1));          // 0.2.28 client
        Assert.Equal(1, await realm.Hub(alice).WithdrawShopItem(Sword, 1));

        var back = Assert.Single(Swords(a));
        Assert.Equal(4, back.UpgradeLevel);
        Assert.Equal(1.5f, back.CraftQuality, 3);
    }
}
