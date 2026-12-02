using System;
using System.Linq;

using ACE.DatLoader;
using ACE.Entity.Enum;
using ACE.Entity.Enum.Properties;
using ACE.Server.WorldObjects;
using ACE.Server.Managers;
using ACE.Server.Network.GameMessages.Messages;

namespace ACE.Server.Entity
{
    public class Enlightenment
    {
        // https://asheron.fandom.com/wiki/Enlightenment

        // Reset your character to level 1, losing all experience and luminance but gaining a title, two points in vitality and one point in all of your skills.
        // In order to be eligible for enlightenment, you must be level 275, Master rank in a Society, and have all luminance auras with the exception of the skill credit auras.

        // As stated in the Spring 2014 patch notes, Enlightenment is a process for the most devoted players of Asheron's Call to continue enhancing characters which have been "maxed out" in terms of experience and abilities.
        // It was not intended to be a quest that every player would undertake or be interested in.

        // Requirements:
        // - Level 275
        // - Have all luminance auras (crafting aura included) except the 2 skill credit auras. (20 million total luminance)
        // - Have mastery rank in a society
        // - Have 25 unused pack spaces
        // - Max # of times for enlightenment: 5

        // You lose:
        // - All experience, reverting to level 1.
        // - All luminance, and luminance auras with the exception of the skill credit auras.
        // - The ability to use aetheria (until you attain sufficient level and re-open aetheria slots).
        // - The ability to gain luminance (until you attain level 200 and re-complete Nalicana's Test).
        // - The ability to equip and use items which have skill and level requirements beyond those of a level 1 character.
        //   Any equipped items are moved to your pack automatically.

        // You keep:
        // - All augmentations obtained through Augmentation Gems.
        // - Skill credits from luminance auras, Aun Ralirea, and Chasing Oswald quests.
        // - All quest flags with the exception of aetheria and luminance.

        // You gain:
        // - A new title each time you enlighten
        // - +2 to vitality
        // - +1 to all of your skills
        // - An attribute reset certificate

        public static void HandleEnlightenment(WorldObject npc, Player player)
        {
            if (!VerifyRequirements(player))
                return;

            DequipAllItems(player);

            RemoveAbility(player);

            AddPerks(npc, player);

            player.SaveBiotaToDatabase();
        }

        public static bool VerifyRequirements(Player player)
        {
            if (player.Level < 275)
            {
                player.Session.Network.EnqueueSend(new GameMessageSystemChat($"You must be level 275 for enlightenment.", ChatMessageType.Broadcast));
                return false;
            }

            if (!VerifyLumAugs(player))
            {
                player.Session.Network.EnqueueSend(new GameMessageSystemChat($"You must have all luminance auras for enlightenment.", ChatMessageType.Broadcast));
                return false;
            }

            if (!VerifySocietyMaster(player))
            {
                player.Session.Network.EnqueueSend(new GameMessageSystemChat($"You must be a Master of one of the Societies of Dereth for enlightenment.", ChatMessageType.Broadcast));
                return false;
            }

            if (player.GetFreeInventorySlots() < 25)
            {
                player.Session.Network.EnqueueSend(new GameMessageSystemChat($"You must have at least 25 free inventory slots in your main pack for enlightenment.", ChatMessageType.Broadcast));
                return false;
            }

            if (player.Enlightenment >= 5)
            {
                player.Session.Network.EnqueueSend(new GameMessageSystemChat($"You have already reached the maximum enlightenment level!", ChatMessageType.Broadcast));
                return false;
            }
            return true;
        }

        public static bool VerifySocietyMaster(Player player)
        {
            return player.SocietyRankCelhan == 1001 || player.SocietyRankEldweb == 1001 || player.SocietyRankRadblo == 1001;
        }

        public static bool VerifyLumAugs(Player player)
        {
            var lumAugCredits = 0;

            lumAugCredits += player.LumAugAllSkills;
            lumAugCredits += player.LumAugSurgeChanceRating;
            lumAugCredits += player.LumAugCritDamageRating;
            lumAugCredits += player.LumAugCritReductionRating;
            lumAugCredits += player.LumAugDamageRating;
            lumAugCredits += player.LumAugDamageReductionRating;
            lumAugCredits += player.LumAugItemManaUsage;
            lumAugCredits += player.LumAugItemManaGain;
            lumAugCredits += player.LumAugHealingRating;
            lumAugCredits += player.LumAugSkilledCraft;
            lumAugCredits += player.LumAugSkilledSpec;

            return lumAugCredits == 65;
        }

        public static void DequipAllItems(Player player)
        {
            var equippedObjects = player.EquippedObjects.Keys.ToList();

            foreach (var equippedObject in equippedObjects)
                player.HandleActionPutItemInContainer(equippedObject.Full, player.Guid.Full, 0);
        }

        public static void RemoveAbility(Player player)
        {
            RemoveSociety(player);
            RemoveLuminance(player);
            RemoveAetheria(player);
            RemoveAttributes(player);
            RemoveSkills(player);
            RemoveLevel(player);
        }

        public static void RemoveSociety(Player player)
        {
            player.QuestManager.Erase("SocietyMember");
            player.QuestManager.Erase("CelestialHandMember");
            player.QuestManager.Erase("EnlightenedCelestialHandMaster");
            player.QuestManager.Erase("EldrytchWebMember");
            player.QuestManager.Erase("EnlightenedEldrytchWebMaster");
            player.QuestManager.Erase("RadiantBloodMember");
            player.QuestManager.Erase("EnlightenedRadiantBloodMaster");

            if (player.SocietyRankCelhan == 1001)
                player.QuestManager.Stamp("EnlightenedCelestialHandMaster"); // after rejoining society, player can get promoted instantly to master when speaking to promotions officer
            if (player.SocietyRankEldweb == 1001)
                player.QuestManager.Stamp("EnlightenedEldrytchWebMaster");   // after rejoining society, player can get promoted instantly to master when speaking to promotions officer
            if (player.SocietyRankRadblo == 1001)
                player.QuestManager.Stamp("EnlightenedRadiantBloodMaster");  // after rejoining society, player can get promoted instantly to master when speaking to promotions officer

            player.Faction1Bits = null;
            player.Session.Network.EnqueueSend(new GameMessagePrivateUpdatePropertyInt(player, PropertyInt.Faction1Bits, 0));
            player.SocietyRankCelhan = null;
            player.Session.Network.EnqueueSend(new GameMessagePrivateUpdatePropertyInt(player, PropertyInt.SocietyRankCelhan, 0));
            player.SocietyRankEldweb = null;
            player.Session.Network.EnqueueSend(new GameMessagePrivateUpdatePropertyInt(player, PropertyInt.SocietyRankEldweb, 0));
            player.SocietyRankRadblo = null;
            player.Session.Network.EnqueueSend(new GameMessagePrivateUpdatePropertyInt(player, PropertyInt.SocietyRankRadblo, 0));
        }

        public static void RemoveLevel(Player player)
        {
            // Shadowgain 233: record the skill use-XP being carried across this awakening, so unified progression counts
            // level from zero again (see PropertyInt64.ShadowgainAwakenedUseXp). Skill XP only: attributes reset here.
            if (ACE.Server.Command.Handlers.ShadowgainRebalanceCommands.TryGetUseXp(player, out var skillXp, out _))
                player.SetProperty(PropertyInt64.ShadowgainAwakenedUseXp, skillXp);

            player.TotalExperience = 0;
            player.Session.Network.EnqueueSend(new GameMessagePrivateUpdatePropertyInt64(player, PropertyInt64.TotalExperience, player.TotalExperience ?? 0));

            player.Level = 1;
            player.Session.Network.EnqueueSend(new GameMessagePrivateUpdatePropertyInt(player, PropertyInt.Level, player.Level ?? 0));
        }

        public static void RemoveAetheria(Player player)
        {
            player.QuestManager.Erase("EFULNorthManaFieldUsed");
            player.QuestManager.Erase("EFULSouthManaFieldUsed");
            player.QuestManager.Erase("EFULEastManaFieldUsed");
            player.QuestManager.Erase("EFULWestManaFieldUsed");
            player.QuestManager.Erase("EFULCenterManaFieldUsed");

            player.QuestManager.Erase("EFMLNorthManaFieldUsed");
            player.QuestManager.Erase("EFMLSouthManaFieldUsed");
            player.QuestManager.Erase("EFMLEastManaFieldUsed");
            player.QuestManager.Erase("EFMLWestManaFieldUsed");
            player.QuestManager.Erase("EFMLCenterManaFieldUsed");

            player.QuestManager.Erase("EFLLNorthManaFieldUsed");
            player.QuestManager.Erase("EFLLSouthManaFieldUsed");
            player.QuestManager.Erase("EFLLEastManaFieldUsed");
            player.QuestManager.Erase("EFLLWestManaFieldUsed");
            player.QuestManager.Erase("EFLLCenterManaFieldUsed");

            player.AetheriaFlags = AetheriaBitfield.None;
            player.Session.Network.EnqueueSend(new GameMessagePrivateUpdatePropertyInt(player, PropertyInt.AetheriaBitfield, 0));

            player.SendMessage("Your mastery of Aetheric magics fades.", ChatMessageType.Broadcast);
        }

        public static void RemoveAttributes(Player player)
        {
            var propertyCount = Enum.GetNames(typeof(PropertyAttribute)).Length;
            for (var i = 1; i < propertyCount; i++)
            {
                var attribute = (PropertyAttribute)i;

                player.Attributes[attribute].Ranks = 0;
                player.Attributes[attribute].ExperienceSpent = 0;
                player.Session.Network.EnqueueSend(new GameMessagePrivateUpdateAttribute(player, player.Attributes[attribute]));
            }

            propertyCount = Enum.GetNames(typeof(PropertyAttribute2nd)).Length;
            for (var i = 1; i < propertyCount; i += 2)
            {
                var attribute = (PropertyAttribute2nd)i;

                player.Vitals[attribute].Ranks = 0;
                player.Vitals[attribute].ExperienceSpent = 0;
                player.Session.Network.EnqueueSend(new GameMessagePrivateUpdateVital(player, player.Vitals[attribute]));
            }

            player.SendMessage("Your attribute training fades.", ChatMessageType.Broadcast);
        }

        public static void RemoveSkills(Player player)
        {
            var propertyCount = Enum.GetNames(typeof(Skill)).Length;
            for (var i = 1; i < propertyCount; i++)
            {
                var skill = (Skill)i;

                // Shadowgain 095h (SUPERSEDED by 179, 2026-08-19): ~~fullWipe - Enlightenment sends
                // the character back to level 1 and wiping every skill IS the intent here, unlike the
                // Fianhe/Temple respec paths which now preserve earned ranks.~~
                //
                // Shadowgain 179: SKILLS ARE PRESERVED. Chris, on a use-only server: skills are the
                // long earned path here, and wiping them on enlightenment destroys the one thing the
                // whole design is about. Enlightenment now resets LEVEL + ATTRIBUTES + LUMINANCE +
                // AETHERIA and KEEPS SKILLS + AUGS. A level-1 character with rank-200 skills
                // afterwards is the intended outcome, not a bug. This is a DECISION - do not
                // "correct" it back to a wipe.
                //
                // fullWipe:false rather than deleting this call, and the difference matters. The
                // full-wipe branch does FOUR things: un-specialize (+credit refund), untrain the
                // untrainable, zero ExperienceSpent, zero Ranks. Only the last two are unwanted.
                // Dropping the call entirely would also keep every SPECIALIZATION - and since the
                // method overwrites AvailableSkillCredits with the heritage base immediately below,
                // a player would keep their specs AND get a full fresh credit pool on every
                // enlightenment, specialising more skills each cycle, forever.
                //
                // fullWipe:false routes to UnspecializeSkill -> DemoteSkillToTrained, which keeps
                // ExperienceSpent and RECOMPUTES the rank on the trained curve. That recompute is the
                // reason not to hand-roll this: a spec-curve rank left on a now-Trained skill would
                // disagree with the experience behind it.
                //
                // UntrainSkill refuses while all_skills_trained is on, which is correct - everything
                // lands on Trained, which is exactly the intent (Chris: "reset this (to all
                // trained)").
                //
                // The per-skill chat line this sends ~50 times is DELIBERATELY left in. Chris:
                // "players get a kick out of seeing everything they've worked hard on wiped
                // (kinda wiped)".
                // Shadowgain 179b (2026-08-19): ONLY DEMOTE SPECIALIZATIONS. Never touch a Trained
                // skill.
                //
                // 179 used ResetSkill(fullWipe:false) for every skill, which was wrong and was caught
                // on the first real TEST run. That method sends a SPECIALIZED skill to
                // UnspecializeSkill (correct - demote, keep ranks) but sends a TRAINED skill to
                // UntrainSkill - and on this server UntrainSkill does not merely untrain. Under
                // all_skills_trained it takes 093's DELIBERATE PRUNE branch: the skill is added to
                // ShadowgainPrunedSkills, and EnsureAllSkillsTrained skips anything on that list
                // forever. So the reconcile can never undo it.
                //
                // Measured on Black Breath: 26 skills written into the pruned list, 14 left Untrained
                // while still holding their ranks. They keep their XP, but they stop earning use-gain
                // AND they lose the +1-per-enlightenment perk, because GetAugBonus_Base gates on
                // AdvancementClass >= Trained. Enlightenment would quietly delete the single reason
                // players do it, on most of their skills.
                //
                // Skipping Trained skills also does the right thing for a skill the player pruned
                // BEFORE enlightening: it is already Untrained, so it is left alone and the prune
                // survives, which is 093's whole point.
                var creatureSkill = player.GetCreatureSkill(skill, false);

                if (creatureSkill == null || creatureSkill.AdvancementClass != SkillAdvancementClass.Specialized)
                    continue;

                player.ResetSkill(skill, false, fullWipe: false);
            }

            player.AvailableExperience = 0;
            player.Session.Network.EnqueueSend(new GameMessagePrivateUpdatePropertyInt64(player, PropertyInt64.AvailableExperience, 0));

            var heritageGroup = DatManager.PortalDat.CharGen.HeritageGroups[(uint)player.Heritage];
            var availableSkillCredits = 0;

            availableSkillCredits += (int)heritageGroup.SkillCredits; // base skill credits allowed

            availableSkillCredits += player.QuestManager.GetCurrentSolves("ArantahKill1");       // additional quest skill credit
            availableSkillCredits += player.QuestManager.GetCurrentSolves("OswaldManualCompleted");  // additional quest skill credit
            availableSkillCredits += player.QuestManager.GetCurrentSolves("LumAugSkillQuest");   // additional quest skill credits

            player.AvailableSkillCredits = availableSkillCredits;

            player.Session.Network.EnqueueSend(new GameMessagePrivateUpdatePropertyInt(player, PropertyInt.AvailableSkillCredits, player.AvailableSkillCredits ?? 0));
        }

        public static void RemoveLuminance(Player player)
        {
            player.QuestManager.Erase("OracleLuminanceRewardsAccess_1110");
            player.QuestManager.Erase("LoyalToShadeOfLadyAdja");
            player.QuestManager.Erase("LoyalToKahiri");
            player.QuestManager.Erase("LoyalToLiamOfGelid");
            player.QuestManager.Erase("LoyalToLordTyragar");

            player.LumAugDamageRating = 0;
            player.Session.Network.EnqueueSend(new GameMessagePrivateUpdatePropertyInt(player, PropertyInt.LumAugDamageRating, 0));
            player.LumAugDamageReductionRating = 0;
            player.Session.Network.EnqueueSend(new GameMessagePrivateUpdatePropertyInt(player, PropertyInt.LumAugDamageReductionRating, 0));
            player.LumAugCritDamageRating = 0;
            player.Session.Network.EnqueueSend(new GameMessagePrivateUpdatePropertyInt(player, PropertyInt.LumAugCritDamageRating, 0));
            player.LumAugCritReductionRating = 0;
            player.Session.Network.EnqueueSend(new GameMessagePrivateUpdatePropertyInt(player, PropertyInt.LumAugCritReductionRating, 0));
            //player.LumAugSurgeEffectRating = 0;
            player.Session.Network.EnqueueSend(new GameMessagePrivateUpdatePropertyInt(player, PropertyInt.LumAugSurgeEffectRating, 0));
            player.LumAugSurgeChanceRating = 0;
            player.Session.Network.EnqueueSend(new GameMessagePrivateUpdatePropertyInt(player, PropertyInt.LumAugSurgeChanceRating, 0));
            player.LumAugItemManaUsage = 0;
            player.Session.Network.EnqueueSend(new GameMessagePrivateUpdatePropertyInt(player, PropertyInt.LumAugItemManaUsage, 0));
            player.LumAugItemManaGain = 0;
            player.Session.Network.EnqueueSend(new GameMessagePrivateUpdatePropertyInt(player, PropertyInt.LumAugItemManaGain, 0));
            player.LumAugVitality = 0;
            player.Session.Network.EnqueueSend(new GameMessagePrivateUpdatePropertyInt(player, PropertyInt.LumAugVitality, 0));
            player.LumAugHealingRating = 0;
            player.Session.Network.EnqueueSend(new GameMessagePrivateUpdatePropertyInt(player, PropertyInt.LumAugHealingRating, 0));
            player.LumAugSkilledCraft = 0;
            player.Session.Network.EnqueueSend(new GameMessagePrivateUpdatePropertyInt(player, PropertyInt.LumAugSkilledCraft, 0));
            player.LumAugSkilledSpec = 0;
            player.Session.Network.EnqueueSend(new GameMessagePrivateUpdatePropertyInt(player, PropertyInt.LumAugSkilledSpec, 0));
            player.LumAugAllSkills = 0;
            player.Session.Network.EnqueueSend(new GameMessagePrivateUpdatePropertyInt(player, PropertyInt.LumAugAllSkills, 0));

            player.AvailableLuminance = null;
            player.Session.Network.EnqueueSend(new GameMessagePrivateUpdatePropertyInt64(player, PropertyInt64.AvailableLuminance, 0));
            player.MaximumLuminance = null;
            player.Session.Network.EnqueueSend(new GameMessagePrivateUpdatePropertyInt64(player, PropertyInt64.MaximumLuminance, 0));

            player.SendMessage("Your Luminance and Luminance Auras fade from your spirit.", ChatMessageType.Broadcast);
        }

        public static uint AttributeResetCertificate => 46421;

        public static void AddPerks(WorldObject npc, Player player)
        {
            // +1 to all skills
            // this could be handled through InitLevel, since we are always using deltas when modifying that field
            // (ie. +5/-5, instead of specifically setting to 5 trained / 10 specialized in SkillAlterationDevice)
            // however, it just feels safer to handle this dynamically in CreatureSkill, based on Enlightenment (similar to augs)
            //var enlightenment = player.Enlightenment + 1;
            //player.UpdateProperty(player, PropertyInt.Enlightenment, enlightenment);

            player.Enlightenment += 1;

            // Shadowgain 233: apply the per-awakening attribute bonus now, not at next login.
            player.NormalizeAttributeStartingValues();
            player.Session.Network.EnqueueSend(new GameMessagePrivateUpdatePropertyInt(player, PropertyInt.Enlightenment, player.Enlightenment));

            player.SendMessage("You have become enlightened and view the world with new eyes.", ChatMessageType.Broadcast);
            player.SendMessage("Your available skill credits have been adjusted.", ChatMessageType.Broadcast);
            player.SendMessage("You have risen to a higher tier of enlightenment!", ChatMessageType.Broadcast);

            var lvl = "";

            // add title
            switch (player.Enlightenment)
            {
                case 1:
                    player.AddTitle(CharacterTitle.Awakened);
                    lvl = "1st";
                    break;
                case 2:
                    player.AddTitle(CharacterTitle.Enlightened);
                    lvl = "2nd";
                    break;
                case 3:
                    player.AddTitle(CharacterTitle.Illuminated);
                    lvl = "3rd";
                    break;
                case 4:
                    player.AddTitle(CharacterTitle.Transcended);
                    lvl = "4th";
                    break;
                case 5:
                    player.AddTitle(CharacterTitle.CosmicConscious);
                    lvl = "5th";
                    break;
            }

            player.GiveFromEmote(npc, AttributeResetCertificate, 1);

            var msg = $"{player.Name} has achieved the {lvl} level of Enlightenment!";
            PlayerManager.BroadcastToAll(new GameMessageSystemChat(msg, ChatMessageType.WorldBroadcast));
            PlayerManager.LogBroadcastChat(Channel.AllBroadcast, null, msg);

            // +2 vitality
            // handled automatically via PropertyInt.Enlightenment * 2

            /*var vitality = player.LumAugVitality + 2;
            player.UpdateProperty(player, PropertyInt.LumAugVitality, vitality);*/
        }
    }
}
