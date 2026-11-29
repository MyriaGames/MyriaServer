using Microsoft.AspNetCore.Http;

namespace Myria.Server.ClassicRealm.Services
{
    /// <summary>
    /// Refuses game clients older than this server. Clients only update when they start, so a
    /// client left running (or one whose update failed) kept playing an old version against a newer
    /// server - with old rules and old data. The required version is the installed release
    /// (.installed_version, written by update-production.sh) or Clients:MinimumVersion; without
    /// either (local/dev runs) nothing is enforced.
    /// Clients send their version in <see cref="Header"/>; clients from before 0.2.32 send none and
    /// count as outdated. The answer is 426 with a plain-text explanation, which older clients show
    /// as-is in their error window.
    /// Keep identical in behaviour to Myria.Server.Auth's Services/ClientVersionGate.cs.
    /// </summary>
    public static class ClientVersionGate
    {
        public const string Header = "X-Myria-Client-Version";

        public static Version? Required(string? configured, string? installedMarker) =>
            Parse(configured) ?? Parse(installedMarker);

        public static Version? Parse(string? text)
        {
            if (string.IsNullOrWhiteSpace(text) || !Version.TryParse(text.Trim(), out var v)) return null;
            return new Version(v.Major, v.Minor, Math.Max(0, v.Build));   // compare major.minor.patch only
        }

        public static bool IsOutdated(string? clientVersion, Version required) =>
            Parse(clientVersion) is not { } v || v < required;

        /// <summary>Realm: every game endpoint and the hub, not the operator API (auth server and
        /// admin site call /api/admin without a client version).</summary>
        public static bool Applies(PathString path) =>
            (path.StartsWithSegments("/api") || path.StartsWithSegments("/hubs"))
            && !path.StartsWithSegments("/api/admin");

        public static string Message(Version required) =>
            $"Your Myria game is out of date - this server needs version {required} or newer. " +
            "Close the game and start it again: it installs the update when it starts.";

        public static void Use(WebApplication app, Version? required)
        {
            if (required is null) return;
            app.Use(async (ctx, next) =>
            {
                if (Applies(ctx.Request.Path) &&
                    IsOutdated(ctx.Request.Headers[Header].FirstOrDefault(), required))
                {
                    ctx.Response.StatusCode = StatusCodes.Status426UpgradeRequired;
                    ctx.Response.ContentType = "text/plain; charset=utf-8";
                    await ctx.Response.WriteAsync(Message(required));
                    return;
                }
                await next();
            });
        }
    }
}
