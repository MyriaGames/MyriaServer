using Microsoft.EntityFrameworkCore;
using Myria.Server.ClassicRealm.Data;
using Myria.Server.ClassicRealm.Models;

namespace Myria.Server.ClassicRealm.Services
{
    /// <summary>
    /// Deletes characters together with every row that points at them with a Restrict foreign key
    /// (friends, blocks, guild membership/rookie/invite/application rows, the player shop). Deleting
    /// only the character row failed with a foreign-key error as soon as the character had any of
    /// those, so character deletion - and with it account deletion - was impossible for anyone who
    /// had ever added a friend or joined a guild.
    /// </summary>
    public static class CharacterDeletion
    {
        public static async Task DeleteAsync(AppDbContext db, IReadOnlyCollection<Character> records)
        {
            if (records.Count == 0) return;
            var ids = records.Select(r => r.Id).ToList();

            await using var tx = await db.Database.BeginTransactionAsync();

            db.Friendships.RemoveRange(await db.Friendships
                .Where(f => ids.Contains(f.RequesterCharacterId) || ids.Contains(f.AddresseeCharacterId)).ToListAsync());
            db.Blocks.RemoveRange(await db.Blocks
                .Where(b => ids.Contains(b.BlockerCharacterId) || ids.Contains(b.BlockedCharacterId)).ToListAsync());
            db.GuildInvites.RemoveRange(await db.GuildInvites
                .Where(i => ids.Contains(i.InviterCharacterId) || ids.Contains(i.InviteeCharacterId)).ToListAsync());
            db.GuildApplications.RemoveRange(await db.GuildApplications
                .Where(a => ids.Contains(a.ApplicantCharacterId)).ToListAsync());
            db.GuildRookies.RemoveRange(await db.GuildRookies
                .Where(r => ids.Contains(r.CharacterId) || ids.Contains(r.RecruiterCharacterId)).ToListAsync());
            db.PlayerShops.RemoveRange(await db.PlayerShops
                .Where(s => ids.Contains(s.OwnerCharacterId)).ToListAsync());   // items cascade

            // A guild led by a deleted character goes to the highest-ranked remaining member (longest
            // in the guild first); with nobody left it is disbanded (settings, treasury, house cascade).
            var led = await db.Guilds.Where(g => ids.Contains(g.LeaderCharacterId)).ToListAsync();
            foreach (var guild in led)
            {
                var heir = await db.GuildMembers
                    .Where(m => m.GuildId == guild.Id && !ids.Contains(m.CharacterId))
                    .OrderByDescending(m => m.Rank).ThenBy(m => m.JoinedAt)
                    .FirstOrDefaultAsync();
                if (heir is null)
                    db.Guilds.Remove(guild);
                else
                {
                    heir.Rank = GuildRank.Leader;
                    guild.LeaderCharacterId = heir.CharacterId;
                }
            }

            db.GuildMembers.RemoveRange(await db.GuildMembers
                .Where(m => ids.Contains(m.CharacterId)).ToListAsync());

            await db.SaveChangesAsync();
            db.Characters.RemoveRange(records);
            await db.SaveChangesAsync();
            await tx.CommitAsync();
        }
    }
}
