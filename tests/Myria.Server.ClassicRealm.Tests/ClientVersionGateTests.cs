using Microsoft.AspNetCore.Http;
using Myria.Server.ClassicRealm.Services;
using Xunit;

namespace Myria.Server.ClassicRealm.Tests;

/// <summary>A 0.2.27 client kept playing against the 0.2.31 servers (2026-11-29): game clients older
/// than the installed server version are refused.</summary>
public class ClientVersionGateTests
{
    private static readonly Version Required = ClientVersionGate.Parse("0.2.32")!;

    [Theory]
    [InlineData(null, true)]          // clients before 0.2.32 send no version
    [InlineData("", true)]
    [InlineData("garbage", true)]
    [InlineData("0.2.27", true)]
    [InlineData("0.2.31", true)]
    [InlineData("0.2.32", false)]
    [InlineData("0.2.32.0", false)]   // a 4-part assembly version compares as major.minor.patch
    [InlineData("0.2.33", false)]
    [InlineData("0.3.0", false)]
    public void IsOutdated(string? client, bool outdated) =>
        Assert.Equal(outdated, ClientVersionGate.IsOutdated(client, Required));

    [Theory]
    [InlineData("/api/characters", true)]
    [InlineData("/api/guilds/mine", true)]
    [InlineData("/hubs/game/negotiate", true)]
    [InlineData("/api/admin/characters/bob", false)]   // auth server / admin site, no client version
    [InlineData("/", false)]
    public void Applies(string path, bool applies) =>
        Assert.Equal(applies, ClientVersionGate.Applies(new PathString(path)));

    [Fact]
    public void Required_PrefersConfig_ThenTheInstalledMarker_ElseNothing()
    {
        Assert.Equal(new Version(0, 2, 40), ClientVersionGate.Required("0.2.40", "0.2.32\n"));
        Assert.Equal(new Version(0, 2, 32), ClientVersionGate.Required(null, "0.2.32\n"));
        Assert.Null(ClientVersionGate.Required(null, null));                        // dev: not enforced
        Assert.Null(ClientVersionGate.Required(null, "dev (no marker)"));
    }
}
