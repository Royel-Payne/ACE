using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading.Tasks;

using ACE.Entity.Enum;
using ACE.Server.WorldObjects;

using ACE.Common.Logging;
using Microsoft.Extensions.Logging;

namespace ACE.Server.Managers
{
    /// <summary>
    /// Shadowgain 235: a permanent record of who plays where, and what each area pays.
    ///
    /// WHY. Chris, 2026-12-03, after spot-checking LIVE by hand the night 234 shipped: "is there not
    /// any type of logging already that keeps some player data? ... something that gives us a
    /// broader view and is permanent might be nice." There was not: sgaudit holds staff commands,
    /// ACE_Log rolls over in ~2 weeks and holds no characters, and the nightly dumps are one
    /// snapshot a day. The ladder pass needs what areas pay REAL players, not one tester.
    ///
    /// WHAT. Every activity_log_interval_seconds, one "pulse" line, then one line per online
    /// player (and per player who logged off with activity since the last pulse): level, total
    /// XP, current landblock/cell, fellowship, and per landblock since the last pulse:
    ///   kills       creatures this player had a damage share in, counted at the creature's landblock
    ///   kill_value  their base XP worth (XpOverride x damage share) - what the area pays per kill,
    ///               independent of kill_xp_grants_level and of modifiers
    ///   use_xp      unified-progression XP (GrantUnifiedProgressXP) - the REAL levelling source
    ///               while kill_xp_grants_level is off, as it is on LIVE and TEST since 193/194
    ///   kill_xp / fellow_xp / quest_xp / other_xp   XP credited through UpdateXpAndLevel, by type
    /// XP buckets count at the PLAYER's landblock.
    ///
    /// WHERE. /ace/Logs/sgactivity-YYYY-MM.jsonl, written directly rather than through serilog.json:
    /// a new Serilog sink means hand-editing every server's config (and the exclusion filter on
    /// the two main sinks), which is exactly the kind of per-host step that gets forgotten. One
    /// small append every few minutes needs none of it. Monthly files are the retention scheme:
    /// nothing rolls away; at ~6 players it is a few MB a month. Logs/ is on the host volume, so the
    /// nightly pull can carry it home.
    ///
    /// PRIVACY. This is presence data - who was online and where. It is staff-only by rule
    /// (memory: presence is gated, never public): it is never published, never fed to the bot,
    /// never put on the site.
    ///
    /// SAFETY. The XP and kill hooks sit on hot paths. Nothing here may throw into a caller, and
    /// when the dial is 0 the hooks return before taking the lock.
    /// </summary>
    public static class ShadowgainActivity
    {
        private static readonly ILogger log = LogManager.GetLogger(typeof(ShadowgainActivity));

        private const string LogDir = "/ace/Logs";

        private class AreaTally
        {
            public long Kills;
            public long KillValue;
            public long UseXp;
            public long KillXp;
            public long FellowXp;
            public long QuestXp;
            public long OtherXp;
        }

        private class PlayerTally
        {
            public string Name;
            public readonly Dictionary<uint, AreaTally> Areas = new Dictionary<uint, AreaTally>();
        }

        private static readonly object tallyLock = new object();
        private static Dictionary<uint, PlayerTally> tallies = new Dictionary<uint, PlayerTally>();

        private static DateTime lastPulse = DateTime.UtcNow;

        private static long IntervalSeconds => PropertyManager.GetLong("activity_log_interval_seconds").Item;

        private static AreaTally Area(Player player, uint landblock)
        {
            if (!tallies.TryGetValue(player.Guid.Full, out var pt))
            {
                pt = new PlayerTally { Name = player.Name };
                tallies[player.Guid.Full] = pt;
            }
            if (!pt.Areas.TryGetValue(landblock, out var at))
            {
                at = new AreaTally();
                pt.Areas[landblock] = at;
            }
            return at;
        }

        /// <summary>
        /// A creature died and this player earned kill credit for it (any damage share, own or pet).
        /// Counted at the CREATURE's landblock.
        /// </summary>
        public static void RecordKill(Player player, Creature victim, long killValue)
        {
            try
            {
                if (IntervalSeconds <= 0 || player == null || victim?.Location == null)
                    return;

                lock (tallyLock)
                {
                    var at = Area(player, victim.Location.Landblock);
                    at.Kills++;
                    if (killValue > 0)
                        at.KillValue += killValue;
                }
            }
            catch (Exception ex)
            {
                log.LogDebug(ex, "ShadowgainActivity.RecordKill");
            }
        }

        /// <summary>
        /// XP actually credited to this player (after modifiers and the fellowship split), at the
        /// player's own landblock.
        /// </summary>
        public static void RecordXp(Player player, long amount, XpType xpType)
        {
            try
            {
                if (IntervalSeconds <= 0 || player?.Location == null || amount <= 0)
                    return;

                lock (tallyLock)
                {
                    var at = Area(player, player.Location.Landblock);
                    switch (xpType)
                    {
                        case XpType.Proficiency: at.UseXp += amount; break;
                        case XpType.Kill: at.KillXp += amount; break;
                        case XpType.Fellowship: at.FellowXp += amount; break;
                        case XpType.Quest: at.QuestXp += amount; break;
                        default: at.OtherXp += amount; break;
                    }
                }
            }
            catch (Exception ex)
            {
                log.LogDebug(ex, "ShadowgainActivity.RecordXp");
            }
        }

        /// <summary>
        /// Called every world tick; writes a pulse once per interval. Gathers on the world thread,
        /// writes the file off it.
        /// </summary>
        public static void Tick()
        {
            try
            {
                var interval = IntervalSeconds;
                if (interval <= 0)
                {
                    lastPulse = DateTime.UtcNow;
                    return;
                }

                var now = DateTime.UtcNow;
                if ((now - lastPulse).TotalSeconds < interval)
                    return;

                var elapsed = (long)Math.Round((now - lastPulse).TotalSeconds);
                lastPulse = now;

                Dictionary<uint, PlayerTally> taken;
                lock (tallyLock)
                {
                    taken = tallies;
                    tallies = new Dictionary<uint, PlayerTally>();
                }

                var online = PlayerManager.GetAllOnline();
                var t = now.ToString("yyyy-MM-ddTHH:mm:ssZ");
                var sb = new StringBuilder(512 + online.Count * 256);

                sb.Append("{\"type\":\"pulse\",\"t\":\"").Append(t)
                  .Append("\",\"online\":").Append(online.Count)
                  .Append(",\"secs\":").Append(elapsed).Append("}\n");

                foreach (var p in online)
                {
                    taken.TryGetValue(p.Guid.Full, out var pt);
                    taken.Remove(p.Guid.Full);

                    sb.Append("{\"type\":\"player\",\"t\":\"").Append(t).Append("\",\"char\":");
                    AppendJsonString(sb, p.Name);
                    sb.Append(",\"guid\":\"0x").Append(p.Guid.Full.ToString("X8")).Append('"');
                    sb.Append(",\"online\":true");
                    sb.Append(",\"lvl\":").Append(p.Level ?? 0);
                    sb.Append(",\"xp\":").Append(p.TotalExperience ?? 0);
                    if (p.Location != null)
                        sb.Append(",\"lb\":\"").Append(p.Location.Landblock.ToString("X4"))
                          .Append("\",\"cell\":\"").Append(p.Location.Cell.ToString("X8")).Append('"');
                    if (p.Fellowship != null)
                        sb.Append(",\"fellow\":\"0x").Append(p.Fellowship.FellowshipLeaderGuid.ToString("X8"))
                          .Append("\",\"fsize\":").Append(p.Fellowship.FellowshipMembers.Count);
                    AppendAreas(sb, pt);
                    sb.Append("}\n");
                }

                // Activity from players who logged off during the interval - their last minutes count too.
                foreach (var kv in taken)
                {
                    sb.Append("{\"type\":\"player\",\"t\":\"").Append(t).Append("\",\"char\":");
                    AppendJsonString(sb, kv.Value.Name);
                    sb.Append(",\"guid\":\"0x").Append(kv.Key.ToString("X8")).Append("\",\"online\":false");
                    AppendAreas(sb, kv.Value);
                    sb.Append("}\n");
                }

                var path = Path.Combine(LogDir, $"sgactivity-{now:yyyy-MM}.jsonl");
                var text = sb.ToString();

                Task.Run(() =>
                {
                    try
                    {
                        File.AppendAllText(path, text, new UTF8Encoding(false));
                    }
                    catch (Exception ex)
                    {
                        log.LogWarning(ex, "ShadowgainActivity: could not append {Path}", path);
                    }
                });
            }
            catch (Exception ex)
            {
                log.LogWarning(ex, "ShadowgainActivity.Tick");
            }
        }

        private static void AppendAreas(StringBuilder sb, PlayerTally pt)
        {
            sb.Append(",\"areas\":{");
            if (pt != null)
            {
                var first = true;
                foreach (var kv in pt.Areas)
                {
                    var a = kv.Value;
                    if (!first) sb.Append(',');
                    first = false;
                    sb.Append('"').Append(kv.Key.ToString("X4")).Append("\":{\"kills\":").Append(a.Kills)
                      .Append(",\"kill_value\":").Append(a.KillValue)
                      .Append(",\"use_xp\":").Append(a.UseXp)
                      .Append(",\"kill_xp\":").Append(a.KillXp)
                      .Append(",\"fellow_xp\":").Append(a.FellowXp)
                      .Append(",\"quest_xp\":").Append(a.QuestXp)
                      .Append(",\"other_xp\":").Append(a.OtherXp).Append('}');
                }
            }
            sb.Append('}');
        }

        private static void AppendJsonString(StringBuilder sb, string s)
        {
            if (s == null) { sb.Append("null"); return; }
            sb.Append('"');
            foreach (var c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    default:
                        if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4"));
                        else sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
        }
    }
}
