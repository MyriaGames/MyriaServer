using System.Net;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Myria.Lib.Core.Services.Builder;
using Myria.Server.ClassicRealm.Controllers;
using Myria.Server.ClassicRealm.Hubs;
using Myria.Server.ClassicRealm.Models;
using Myria.Server.ClassicRealm.Repositories;
using Myria.Server.ClassicRealm.Services;
using Xunit;

namespace Myria.Server.ClassicRealm.Tests;

/// <summary>
/// v0.2 audit (2026-11-29): account/character deletion, out-of-fight actions during a fight, and the
/// player-shop payout.
/// </summary>
[Collection("RealmDb")]
public class V02AuditTests
{
    private const string Secret = "test-internal-secret";

    private sealed class NoopHubClients : IHubClients
    {
        private static readonly NoopProxy P = new();
        public IClientProxy All => P;
        public IClientProxy AllExcept(IReadOnlyList<string> excludedConnectionIds) => P;
        public ISingleClientProxy Client(string connectionId) => P;
        IClientProxy IHubClients<IClientProxy>.Client(string connectionId) => P;
        public IClientProxy Clients(IReadOnlyList<string> connectionIds) => P;
        public IClientProxy Group(string groupName) => P;
        public IClientProxy GroupExcept(string groupName, IReadOnlyList<string> excludedConnectionIds) => P;
        public IClientProxy Groups(IReadOnlyList<string> groupNames) => P;
        public IClientProxy User(string userId) => P;
        public IClientProxy Users(IReadOnlyList<string> userIds) => P;
    }

    private sealed class NoopHubContext : IHubContext<GameHub>
    {
        public IHubClients Clients { get; } = new NoopHubClients();
        public IGroupManager Groups { get; } = new NoopGroups();
    }

    private static AdminController Admin(HubHarness realm, Myria.Server.ClassicRealm.Data.AppDbContext db)
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Admin:InternalSecret"] = Secret, ["Jwt:ExpirationHours"] = "24" })
            .Build();
        var controller = new AdminController(db, config, new BanService(db), realm.Presence,
            new SessionRevocationService(null!, config), new NoopHubContext(),
            realm.Session, new SqlCharacterRepository(db), realm.Locks);
        var http = new DefaultHttpContext();
        http.Connection.RemoteIpAddress = IPAddress.Loopback;
        http.Request.Headers["X-Internal-Secret"] = Secret;
        controller.ControllerContext = new ControllerContext { HttpContext = http };
        return controller;
    }

    // ── V02-010: deletion with friends / guild ───────────────────────────────

    [Fact]
    public async Task AccountDeletion_Works_WithFriendsBlocksAndAGuild_AndTheGuildGetsANewLeader()
    {
        using var realm = await HubHarness.CreateAsync();
        int aliceId, bobId, guildId;
        using (var setup = realm.NewDb())
        {
            aliceId = setup.Characters.Single(c => c.Name == "Alicechar").Id;
            bobId   = setup.Characters.Single(c => c.Name == "Bobchar").Id;
            setup.Friendships.Add(new Friendship { RequesterCharacterId = bobId, AddresseeCharacterId = aliceId, Status = FriendshipStatus.Accepted });
            setup.Blocks.Add(new Block { BlockerCharacterId = aliceId, BlockedCharacterId = bobId });
            await setup.SaveChangesAsync();

            var guilds = new GuildService(setup);
            var (ok, error, guild) = await guilds.CreateGuildAsync(bobId, "Testers", "TST", null);
            Assert.True(ok, error);
            guildId = guild!.Id;
            setup.GuildMembers.Add(new GuildMember { GuildId = guildId, CharacterId = aliceId, Rank = GuildRank.Officer });
            await setup.SaveChangesAsync();
        }

        using var db = realm.NewDb();
        Assert.IsType<NoContentResult>(await Admin(realm, db).DeleteAllForUser("bob"));

        using var check = realm.NewDb();
        Assert.False(check.Characters.Any(c => c.Name == "Bobchar"));
        Assert.Empty(check.Friendships);
        Assert.Empty(check.Blocks);
        var kept = check.Guilds.Single(g => g.Id == guildId);
        Assert.Equal(aliceId, kept.LeaderCharacterId);
        Assert.Equal(GuildRank.Leader, check.GuildMembers.Single(m => m.CharacterId == aliceId).Rank);
    }

    [Fact]
    public async Task AccountDeletion_OfASoleGuildLeader_DisbandsTheGuild()
    {
        using var realm = await HubHarness.CreateAsync();
        using (var setup = realm.NewDb())
        {
            var bobId = setup.Characters.Single(c => c.Name == "Bobchar").Id;
            Assert.True((await new GuildService(setup).CreateGuildAsync(bobId, "Solo", "SOL", null)).success);
        }

        using var db = realm.NewDb();
        Assert.IsType<NoContentResult>(await Admin(realm, db).DeleteAllForUser("bob"));

        using var check = realm.NewDb();
        Assert.Empty(check.Guilds);
        Assert.Empty(check.GuildMembers);
    }

    // ── V02-011: deleted while playing ───────────────────────────────────────

    [Fact]
    public async Task AccountDeletedWhilePlaying_IsNotRecreated_ByTheDisconnectSave()
    {
        using var realm = await HubHarness.CreateAsync();
        var bob = realm.Connect("bob");
        Assert.True(await realm.Hub(bob).LoadCharacter("Bobchar"));

        using (var db = realm.NewDb())
            Assert.IsType<NoContentResult>(await Admin(realm, db).DeleteAllForUser("bob"));

        Assert.Null(realm.Session.Get(bob.ConnectionId));
        await realm.Hub(bob).OnDisconnectedAsync(null);

        using var check = realm.NewDb();
        Assert.False(check.Characters.Any(c => c.Name == "Bobchar"));
    }

    [Fact]
    public async Task HubSave_NeverInsertsAMissingCharacter()
    {
        using var realm = await HubHarness.CreateAsync();
        var bob = realm.Connect("bob");
        Assert.True(await realm.Hub(bob).LoadCharacter("Bobchar"));
        using (var db = realm.NewDb())
        {
            db.Characters.Remove(db.Characters.Single(c => c.Name == "Bobchar"));
            await db.SaveChangesAsync();
        }

        Assert.False(await realm.Hub(bob).SaveSession());

        using var check = realm.NewDb();
        Assert.False(check.Characters.Any(c => c.Name == "Bobchar"));
    }

    // ── V02-013: no potions / gear swaps / walking away in a fight ───────────

    [Fact]
    public async Task UseItem_Equip_AndMoving_AreRefused_DuringASoloFight()
    {
        using var realm = await HubHarness.CreateAsync();
        var bob = realm.Connect("bob");
        Assert.True(await realm.Hub(bob).LoadCharacter("Bobchar"));
        Assert.True(await realm.PlaceAsync(bob, 2));
        var player = realm.Session.Get(bob.ConnectionId)!;
        player.Stats.BaseHealth = 100_000;
        player.CurrentHealth = player.MaxHealth / 2;
        Assert.True(ItemFactory.TryCreateItem("t1_healing_potion", out var potion) && potion is not null);
        Assert.True(player.Inventory.AddItem(potion!, player));

        Assert.True((await realm.Hub(bob).StartCombat(2)).Success);

        Assert.False(await realm.Hub(bob).UseItem("t1_healing_potion"));
        Assert.Single(player.Inventory.Items, i => i.Id == "t1_healing_potion");
        Assert.False(await realm.Hub(bob).UnequipItem("Weapon"));
        var exit = Myria.Lib.Core.Services.RoomService.GetRoomById(2)!.ExitIds.Values.First();
        Assert.False(await realm.Hub(bob).JoinRoom(exit));

        await realm.Hub(bob).AbandonCombat();
        Assert.True(await realm.Hub(bob).UseItem("t1_healing_potion"));
    }

    [Fact]
    public async Task ACharacterSavedDead_WakesUpAlive_SoItIsNotStuck()
    {
        using var realm = await HubHarness.CreateAsync();
        using (var db = realm.NewDb())
        {
            var row = db.Characters.Single(c => c.Name == "Bobchar");
            row.CurrentHealth = 0;
            await db.SaveChangesAsync();
        }
        var bob = realm.Connect("bob");

        Assert.True(await realm.Hub(bob).LoadCharacter("Bobchar"));

        var player = realm.Session.Get(bob.ConnectionId)!;
        Assert.True(player.IsAlive);
        Assert.Equal(player.MaxHealth, player.CurrentHealth);
    }

    // ── MONO-010 on main: the Merchant's Seal can be bought ──────────────────

    [Fact]
    public async Task MerchantSeal_CanBeBought_FromTheGeneralTrader()
    {
        using var realm = await HubHarness.CreateAsync();
        var bob = realm.Connect("bob");
        Assert.True(await realm.Hub(bob).LoadCharacter("Bobchar"));
        Assert.True(await realm.PlaceAsync(bob, 1));   // Royas: healer, smith, trader
        var player = realm.Session.Get(bob.ConnectionId)!;
        player.Money.TryAdd(10_000);

        var result = await realm.Hub(bob).BuyFromNpcShop("trader_default", PlayerShopService.SealItemId, 1);

        Assert.True(result.Success, result.Reason);
        Assert.Single(player.Inventory.Items, i => i.Id == PlayerShopService.SealItemId);
    }

    // ── V02-014: shop payout ─────────────────────────────────────────────────

    [Fact]
    public async Task BuyFromShop_IsRefused_WhenTheSellersPurseCantHoldThePayout()
    {
        using var realm = await HubHarness.CreateAsync();
        var alice = realm.Connect("alice");
        var bob = realm.Connect("bob");
        await realm.Hub(alice).LoadCharacter("Alicechar");
        await realm.Hub(bob).LoadCharacter("Bobchar");
        var seller = realm.Session.Get(alice.ConnectionId)!;
        var buyer = realm.Session.Get(bob.ConnectionId)!;

        int cityRoom = -1;
        foreach (var room in Myria.Lib.Core.Services.RoomService.AllRooms
                     .Where(r => Myria.Lib.Core.Services.Regestries.CityRegistry.GetCityByRoom(r) is not null))
            if (await realm.PlaceAsync(alice, room.Id)) { cityRoom = room.Id; break; }
        Assert.NotEqual(-1, cityRoom);

        Assert.True(ItemFactory.TryCreateItem("iron_ore", out var ore) && ore is not null);
        ore!.StackSize = 5;
        Assert.True(seller.Inventory.AddItem(ore, seller));
        await realm.Hub(alice).OpenShop();
        Assert.True(await realm.Hub(alice).DepositShopItem("iron_ore", 5));
        await realm.Hub(alice).SetShopItemPrice("iron_ore", 100);

        seller.Money.TryAdd(seller.Money.Capacity - seller.Money.Balance.BronzeTotal - 50);   // room for 50 only
        buyer.Money.TryAdd(1000);

        await realm.Hub(bob).BuyFromShop("Alicechar", "iron_ore", 1);

        Assert.Equal(1000, buyer.Money.Balance.BronzeTotal);                       // not charged
        Assert.DoesNotContain(buyer.Inventory.Items, i => i.Id == "iron_ore");
        using var check = realm.NewDb();
        Assert.Equal(5, check.PlayerShopItems.Single(i => i.ItemId == "iron_ore").Quantity);
    }
}
