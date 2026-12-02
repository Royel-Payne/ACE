using System;

using ACE.Common;
using ACE.Entity.Enum;
using ACE.Server.Entity;
using ACE.Server.Managers;

namespace ACE.Server.WorldObjects
{
    partial class Player
    {
        private const string StipendTimerQuest = "StipendTimer_0812";   // Monroe's own retail timer, kept so titles keep counting
        private const uint StipendWcid = 46423;

        /// <summary>
        /// Shadowgain 233: Monroe the Stipend Officer, on a shorter clock that banks what you missed.
        ///
        /// Retail: one stipend per 6 days, at most 4 per 27 days, and a missed week is simply lost. Chris, 2026-12-01: a
        /// 3-day timer, and let missed pickups accumulate - "this might be TOO much", so the bank is capped. Stipends now
        /// also buy a Sparkling Gem at Marid (two make the Scintillating Gem that feeds 233's boost), which is what gives
        /// them a lasting use. The bank replaces retail's monthly cap, so StipendsCollectedInAMonth no longer gates.
        ///
        /// Owed = floor(time since the last collection / stipend_interval_seconds), capped at stipend_bank_max. The
        /// clock is the existing StipendTimer_0812 quest's LastTimeCompleted, stamped ONCE per visit, so Monroe's stock
        /// title ladder (2, 5, 9 ... 51 visits) keeps working unchanged: it counts visits, and runs from his own
        /// check_for_title_awards emote after each one. Leftover time inside a period is dropped at a collection.
        ///
        /// Returns false to let Monroe's stock emotes run instead: for a character who has never collected (his
        /// welcome speech and first title live there) and whenever stipend_banking_enabled is off.
        /// </summary>
        public bool HandleStipendClaim(Creature npc)
        {
            if (!PropertyManager.GetBool("stipend_banking_enabled").Item)
                return false;

            var quest = QuestManager.GetQuest(StipendTimerQuest);
            if (quest == null || quest.NumTimesCompleted == 0)
                return false;

            var interval = Math.Max(60, PropertyManager.GetLong("stipend_interval_seconds").Item);
            var bankMax = Math.Max(1, PropertyManager.GetLong("stipend_bank_max").Item);

            var now = (long)Time.GetUnixTime();
            var elapsed = Math.Max(0, now - quest.LastTimeCompleted);
            var owed = (int)Math.Min(bankMax, elapsed / interval);

            if (owed < 1)
            {
                var wait = TimeSpan.FromSeconds(interval - elapsed);
                SendTell(npc.Name, $"Your next stipend is ready in {FormatWait(wait)}.");
                return true;
            }

            var items = new ItemsToReceive(this);
            items.Add(StipendWcid, owed);
            if (items.PlayerExceedsLimits)
            {
                SendTell(npc.Name, $"I have {owed} {(owed == 1 ? "stipend" : "stipends")} for you, but you have no room to carry {(owed == 1 ? "it" : "them")}. Make some space and come back.");
                return true;
            }

            SendTell(npc.Name, owed == 1 ? "Another stipend for your service." : $"You have been away a while. Here are {owed} stipends for your service.");
            GiveFromEmote(npc, StipendWcid, owed);
            QuestManager.Stamp(StipendTimerQuest);

            npc.EmoteManager.ExecuteEmoteSet(EmoteCategory.GotoSet, "check_for_title_awards", this, true);
            return true;
        }

        private static string FormatWait(TimeSpan t)
        {
            if (t.TotalDays >= 1) return $"{(int)t.TotalDays}d {t.Hours}h";
            if (t.TotalHours >= 1) return $"{(int)t.TotalHours}h {t.Minutes}m";
            return $"{Math.Max(1, (int)t.TotalMinutes)}m";
        }
    }
}
