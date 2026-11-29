using Myria.Server.ClassicRealm.Models;
using Myria.Server.ClassicRealm.Services;
using Xunit;

namespace Myria.Server.ClassicRealm.Tests;

/// <summary>User decisions 2026-11-29 (v0.2): only the guild leader sells the guild house, and
/// rookies are always asked.</summary>
[Collection("RealmDb")]
public class GuildRuleTests
{
    private static async Task<(HubHarness realm, int aliceId, int bobId, int guildId)> GuildOfBobWithOfficerAliceAsync()
    {
        var realm = await HubHarness.CreateAsync();
        using var db = realm.NewDb();
        int aliceId = db.Characters.Single(c => c.Name == "Alicechar").Id;
        int bobId   = db.Characters.Single(c => c.Name == "Bobchar").Id;
        var (ok, error, guild) = await new GuildService(db).CreateGuildAsync(bobId, "Testers", "TST", null);
        Assert.True(ok, error);
        db.GuildMembers.Add(new GuildMember { GuildId = guild!.Id, CharacterId = aliceId, Rank = GuildRank.Officer });
        db.GuildProperties.Add(new GuildProperty { GuildId = guild.Id, Type = GuildPropertyType.House, CityRoomId = 1 });
        await db.SaveChangesAsync();
        return (realm, aliceId, bobId, guild.Id);
    }

    [Fact]
    public async Task OnlyTheLeader_CanListOrDelistTheGuildHouse()
    {
        var (realm, aliceId, bobId, _) = await GuildOfBobWithOfficerAliceAsync();
        using var _r = realm;
        using var db = realm.NewDb();
        var svc = new GuildPropertyService(db, new GuildConfig());

        Assert.False((await svc.ListHouseForSaleAsync(aliceId, 1)).success);    // Officer
        Assert.True((await svc.ListHouseForSaleAsync(bobId, 5000)).success);    // Leader
        Assert.False((await svc.DelistHouseAsync(aliceId)).success);
        Assert.True((await svc.DelistHouseAsync(bobId)).success);
    }

    [Fact]
    public async Task HiringARookie_SendsAnInvite_InsteadOfEnrollingThem()
    {
        var (realm, aliceId, _, guildId) = await GuildOfBobWithOfficerAliceAsync();
        using var _r = realm;
        using var db = realm.NewDb();
        // A third, low-level character to hire.
        var repo = new Myria.Server.ClassicRealm.Repositories.SqlCharacterRepository(db);
        await repo.SaveAsync("carol", new Myria.Lib.Core.Entities.Characters.Character("Carolchar", new Myria.Lib.Core.Entities.Stats()));

        var (ok, error, _, _) = await new GuildService(db).HireRookieAsync(aliceId, "Carolchar");

        Assert.True(ok, error);
        using var check = realm.NewDb();
        int carolId = check.Characters.Single(c => c.Name == "Carolchar").Id;
        Assert.Empty(check.GuildRookies.Where(r => r.CharacterId == carolId));
        var invite = Assert.Single(check.GuildInvites.Where(i => i.InviteeCharacterId == carolId));
        Assert.True(invite.IsRookieInvite);
        Assert.Equal(guildId, invite.GuildId);
    }
}
