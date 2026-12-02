using System;

using Microsoft.Extensions.Logging;

using ACE.Database;
using ACE.Entity.Enum;
using ACE.Entity.Enum.Properties;
using ACE.Entity.Models;
using ACE.Server.Managers;
using ACE.Server.Network.GameMessages.Messages;

namespace ACE.Server.WorldObjects
{
    partial class Player
    {
        /// <summary>
        /// Shadowgain 233: one turn-in at the gem NPC, called from EmoteManager's IncrementIntStat when the stat is
        /// PropertyInt.ShadowgainScintTurnIns.
        ///
        /// The NPC's world data only ROUTES: a Refuse emote keyed on the item, whose single action is IncrementIntStat
        /// 9101 with WeenieClassId = the item to take and StackSize = how many make one turn-in (1 Scintillating Gem; a
        /// bundle of Dark Isle or Vissidal trophies). Everything that can go wrong is decided here, BEFORE anything is
        /// taken, so a refusal always leaves the player's inventory untouched:
        ///   - below scint_boost_min_level: refused, item kept
        ///   - fewer than StackSize of the item: refused, item kept, told how many are needed
        ///   - otherwise: consume, count +1, report the new total
        /// Refuse (not Give) is what makes "kept" possible: the client hands the item over only for display, and
        /// nothing leaves the pack unless this code consumes it.
        /// </summary>
        public void HandleScintTurnIn(WorldObject npc, uint? itemWcid, int? itemsPerTurnIn)
        {
            var wcid = itemWcid ?? 6621;          // Scintillating Gem
            var need = Math.Max(1, itemsPerTurnIn ?? 1);
            var npcName = npc?.Name ?? "The gemwright";

            var weenie = DatabaseManager.World.GetCachedWeenie(wcid);
            var itemName = weenie?.GetName() ?? "item";
            var itemPlural = weenie?.GetPluralName() ?? itemName + "s";

            var minLevel = PropertyManager.GetLong("scint_boost_min_level").Item;
            if ((Level ?? 1) < minLevel)
            {
                SendTell(npcName, $"Come back when you have reached level {minLevel}. Until then, this would be wasted on you.");
                return;
            }

            // 234: trophies are taken as handed over and banked toward the next turn-in.
            if (need > 1 && ScintBankFor(wcid) is PropertyInt bankProp && ShadowgainGivenItem?.WeenieClassId == wcid)
            {
                HandleScintTrophy(npc, npcName, ShadowgainGivenItem, wcid, need, bankProp, itemName, itemPlural);
                return;
            }

            var have = GetNumInventoryItemsOfWCID(wcid);
            if (have < need)
            {
                SendTell(npcName, need == 1
                    ? $"You need a {itemName} for this."
                    : $"I need {need} {itemPlural} at a time. You have {have}.");
                return;
            }

            if (!TryConsumeFromInventoryWithNetworking(wcid, need))
            {
                log.LogWarning("{Text:l}", $"[SHADOWGAIN 233] {Name} turn-in: consume of {need} x {wcid} failed with {have} in inventory; nothing counted");
                SendTell(npcName, "Something went wrong with the exchange. Nothing was taken.");
                return;
            }

            // the "dink" players expect when an NPC takes what they handed over. The stock Give path plays it; our
            // Refuse-then-consume route has to play it itself, and only on an actual take (Chris, TEST 2026-12-02).
            npc?.EnqueueBroadcast(new GameMessageSound(npc.Guid, Sound.ReceiveItem));

            AwardScintTurnIns(npcName, 1, $"{need} x {itemName} ({wcid})");
        }

        /// <summary>
        /// 234: the object a player just handed to an NPC whose Refuse emote is running. Set and cleared around
        /// ExecuteEmoteSet in the give path; null at any other time.
        /// </summary>
        internal WorldObject ShadowgainGivenItem;

        /// <summary>234: which bank counter a trophy uses. Null = not a banked trophy (old all-at-once behaviour).</summary>
        private static PropertyInt? ScintBankFor(uint wcid) => wcid switch
        {
            31904 => PropertyInt.ShadowgainScintBankFins,
            44470 => PropertyInt.ShadowgainScintBankEssences,
            44469 => PropertyInt.ShadowgainScintBankLesserEssences,
            _ => null
        };

        /// <summary>
        /// 234: take exactly what was handed over (one fin, or the whole stack of essences handed), add it to that
        /// trophy's bank, and convert every full bundle into a turn-in. The remainder stays banked for next time.
        /// Chris, 2026-12-02: fins do not stack, so the NPC must accept them one at a time and keep count.
        /// </summary>
        private void HandleScintTrophy(WorldObject npc, string npcName, WorldObject given, uint wcid, int need, PropertyInt bankProp, string itemName, string itemPlural)
        {
            var amount = given.StackSize ?? 1;

            if (!TryConsumeFromInventoryWithNetworking(given, amount))
            {
                log.LogWarning("{Text:l}", $"[SHADOWGAIN 234] {Name} trophy turn-in: consume of {amount} x {wcid} failed; nothing banked");
                SendTell(npcName, "Something went wrong with the exchange. Nothing was taken.");
                return;
            }

            npc?.EnqueueBroadcast(new GameMessageSound(npc.Guid, Sound.ReceiveItem));

            var bank = (GetProperty(bankProp) ?? 0) + amount;
            var awards = bank / need;
            bank %= need;
            SetProperty(bankProp, bank);

            log.LogInformation("{Text:l}", $"[SHADOWGAIN 234] {Name} (level {Level}) handed {amount} x {itemName} ({wcid}) to {npcName}: bank {bank}/{need}, {awards} turn-in(s)");

            if (awards > 0)
                AwardScintTurnIns(npcName, awards, $"{awards * need} x {itemName} ({wcid})");

            if (bank > 0 || awards == 0)
                SendTell(npcName, $"I am holding {bank} of the {need} {itemPlural} I need for the next one.");
        }

        private void AwardScintTurnIns(string npcName, int awards, string what)
        {
            var count = (GetProperty(PropertyInt.ShadowgainScintTurnIns) ?? 0) + awards;
            SetProperty(PropertyInt.ShadowgainScintTurnIns, count);

            var boost = ScintBoostFor(count);
            var majorCount = PropertyManager.GetLong("scint_boost_major_count").Item;
            var stage = count <= majorCount ? $"{count} of {majorCount} major" : $"{count} total";

            SendTell(npcName, $"It is done. Your skill, attribute and luminance gains are now increased by {boost:P0} ({stage}).");

            if (!PropertyManager.GetBool("scint_boost_enabled").Item)
                Session.Network.EnqueueSend(new GameMessageSystemChat("(The gem boost is switched off on this server right now. Your turn-in is recorded and will count when it is on.)", ChatMessageType.Broadcast));

            log.LogInformation("{Text:l}", $"[SHADOWGAIN 233] {Name} (level {Level}) turned in {what} at {npcName}: turn-ins {count}, boost {boost:P1}");
        }

        private void SendTell(string fromName, string message)
        {
            Session.Network.EnqueueSend(new GameMessageSystemChat($"{fromName} tells you, \"{message}\"", ChatMessageType.Tell));
        }
    }
}
