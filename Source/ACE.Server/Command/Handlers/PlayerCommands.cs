using System;
using System.Collections.Generic;

using Microsoft.Extensions.Logging;

using ACE.Common;
using ACE.Common.Logging;
using ACE.Database;
using ACE.Entity;
using ACE.Entity.Enum;
using ACE.Entity.Enum.Properties;
using ACE.Server.Entity;
using ACE.Server.Entity.Actions;
using ACE.Server.Managers;
using ACE.Server.Network;
using ACE.Server.Network.GameEvent.Events;
using ACE.Server.Network.GameMessages.Messages;
using ACE.Server.WorldObjects;

namespace ACE.Server.Command.Handlers
{
    public static class PlayerCommands
    {
        private static readonly ILogger log = LogManager.GetLogger(System.Reflection.MethodBase.GetCurrentMethod().DeclaringType);

        /// <summary>
        /// Shadowgain 108: how much experience a skill has actually earned.
        ///
        /// Asked for by a player: *"we need a total xp command for skills. I'd like to query a skill
        /// to know how much xp it has earned"*. The data always existed - usage gain writes straight
        /// into ExperienceSpent - there was simply no way to see it.
        ///
        /// It matters more than convenience, because for a levelled character the CLIENT CANNOT SHOW
        /// THE TRUTH. 005 carries ranks past the client's XP table in InitLevel, since the client
        /// clamps Ranks at its own table maximum. Everything the panel derives from Ranks - most
        /// visibly "Experience To Raise" - is therefore wrong for any skill past the cap, and 66
        /// skills on the live shard are already carrying overflow. This reports the server's real
        /// numbers.
        /// </summary>
        [CommandHandler("myskills", AccessLevel.Player, CommandHandlerFlag.RequiresWorld, 0,
            "(Shadowgain) Show how much experience a skill has earned, and what the next rank costs.",
            "[skill name]\n"
            + "With no skill name, lists every skill you have, most experience first.\n"
            + "Example:  @myskills war magic")]
        public static void HandleMySkills(Session session, params string[] parameters)
        {
            var player = session.Player;

            if (parameters == null || parameters.Length == 0)
            {
                HandleMySkillsSummary(session, player);
                return;
            }

            var query = string.Join(" ", parameters).Trim();
            var wanted = Normalize(query);

            Skill? match = null;
            var partials = new List<Skill>();

            foreach (var candidate in SkillHelper.ValidSkills)
            {
                var name = Normalize(candidate.ToString());
                var sentence = Normalize(candidate.ToSentence());

                if (name == wanted || sentence == wanted)
                {
                    match = candidate;
                    break;
                }

                if (name.StartsWith(wanted) || sentence.StartsWith(wanted))
                    partials.Add(candidate);
            }

            // Exact wins outright; otherwise a prefix is only usable if it is unambiguous. Guessing
            // between "Item Tinkering" and "Item Enchantment" would be worse than asking.
            if (match == null)
            {
                if (partials.Count == 1)
                    match = partials[0];
                else if (partials.Count > 1)
                {
                    var names = new List<string>();
                    foreach (var p in partials)
                        names.Add(p.ToSentence());

                    session.Network.EnqueueSend(new GameMessageSystemChat(
                        $"\"{query}\" matches several skills: {string.Join(", ", names)}. Be more specific.",
                        ChatMessageType.Broadcast));
                    return;
                }
            }

            if (match == null)
            {
                session.Network.EnqueueSend(new GameMessageSystemChat(
                    $"No skill matches \"{query}\". Use @myskills with no name to list yours.",
                    ChatMessageType.Broadcast));
                return;
            }

            ReportSkill(session, player, match.Value);
        }

        private static string Normalize(string value)
        {
            return value.Replace(" ", "").Replace("-", "").Replace("'", "").ToLowerInvariant();
        }

        /// <summary>
        /// Shadowgain 117: the same problem 108 solved for skills, now for attributes.
        ///
        /// The client's attribute table has 190 entries because retail's ceiling IS innate 100 + 190
        /// ranks. Shadowgain wipes innate to 10 (013), so reaching attribute_max_value takes ~280
        /// ranks - 90 past the end of the table the panel indexes into. Everything it derives past
        /// rank 190, most visibly "experience to raise", is therefore garbage. Chris: *"it reads
        /// infinity before it reaches the ceiling."*
        ///
        /// Raising innate to 100 would fix that at the source and was deliberately REJECTED (116) -
        /// it works, but starting every attribute at 100 is not the game Greylock asked for. So the
        /// client cannot be made truthful here, and a command is the only place the truth exists.
        ///
        /// @mystats rather than folding it into @myskills: the name stays honest, @myskills keeps
        /// doing exactly what players already know it for, and this becomes the one entry point
        /// worth pointing somebody at. Redundancy is deliberate.
        /// </summary>
        [CommandHandler("mystats", AccessLevel.Player, CommandHandlerFlag.RequiresWorld, 0,
            "(Shadowgain) Your real attributes, vitals and skills - the numbers your panel cannot show.",
            "[ attributes | <name> ]\n"
            + "  (no argument)  - what is available and where to look\n"
            + "  attributes     - all six attributes and your vitals\n"
            + "  <name>         - detail for any attribute, vital or skill\n"
            + "Examples:  @mystats attributes    @mystats strength    @mystats war magic")]
        public static void HandleMyStats(Session session, params string[] parameters)
        {
            var player = session.Player;

            var query = parameters == null || parameters.Length == 0 ? "" : string.Join(" ", parameters).Trim();

            if (query.Length == 0)
            {
                ReportStatsIndex(session, player);
                return;
            }

            var wanted = Normalize(query);

            if (wanted == "attributes" || wanted == "attribute" || wanted == "attrs" || wanted == "stats")
            {
                ReportAttributes(session, player);
                return;
            }

            // Attributes and vitals first, then fall through to the skill matcher. No name is shared
            // between the three sets, so the order only decides which lookup answers, never which
            // answer is right.
            foreach (var attr in new[] { PropertyAttribute.Strength, PropertyAttribute.Endurance, PropertyAttribute.Coordination,
                                         PropertyAttribute.Quickness, PropertyAttribute.Focus, PropertyAttribute.Self })
            {
                if (Normalize(attr.ToString()) == wanted)
                {
                    ReportAttribute(session, player, attr, detailed: true);
                    return;
                }
            }

            foreach (var (label, vital) in Vitals(player))
            {
                if (Normalize(label) == wanted)
                {
                    ReportVital(session, label, vital);
                    return;
                }
            }

            HandleMySkills(session, parameters);
        }

        private static void ReportStatsIndex(Session session, Player player)
        {
            var trained = 0;
            var above0 = 0;

            foreach (var skill in SkillHelper.ValidSkills)
            {
                var cs = player.GetCreatureSkill(skill, false);

                if (cs == null || cs.AdvancementClass < SkillAdvancementClass.Trained)
                    continue;

                trained++;

                if (cs.Ranks > 0 || cs.TrueExperienceSpent > 0)
                    above0++;
            }

            session.Network.EnqueueSend(new GameMessageSystemChat(
                "Your character sheet cannot show everything this server tracks. This can.", ChatMessageType.Broadcast));

            session.Network.EnqueueSend(new GameMessageSystemChat(
                $"  @mystats attributes  - your six attributes and vitals, with real ranks (the panel stops counting early)", ChatMessageType.Broadcast));

            session.Network.EnqueueSend(new GameMessageSystemChat(
                $"  @myskills            - all {trained} trained skills, most experience first ({above0} above rank 0)", ChatMessageType.Broadcast));

            session.Network.EnqueueSend(new GameMessageSystemChat(
                "  @mystats <name>      - detail for any one of them, e.g. @mystats strength or @mystats war magic", ChatMessageType.Broadcast));
        }

        private static void ReportAttributes(Session session, Player player)
        {
            // The old header said "real ranks out of 280", which primed every line below it to be
            // read as a rank - including the value in the first column. Lead with the ceiling that
            // matches the number actually being shown.
            session.Network.EnqueueSend(new GameMessageSystemChat(
                $"Attributes - out of {PropertyManager.GetLong("attribute_max_value").Item:N0}, which every attribute can reach. "
                + "Past rank 190 your panel can no longer work out what the next point costs - @mystats <name> can.",
                ChatMessageType.Broadcast));

            foreach (var attr in new[] { PropertyAttribute.Strength, PropertyAttribute.Endurance, PropertyAttribute.Coordination,
                                         PropertyAttribute.Quickness, PropertyAttribute.Focus, PropertyAttribute.Self })
            {
                ReportAttribute(session, player, attr, detailed: false);
            }

            // Vitals earn nothing of their own - they are held at the same fraction of their ceiling
            // as the attribute that governs them, so they move when it moves. Saying so is the point:
            // otherwise "my Health is not going up" reads as a bug rather than as "raise Endurance".
            var lines = new List<string>();

            foreach (var (label, cv) in Vitals(player))
            {
                if (cv != null)
                    lines.Add($"{label} {cv.Base:N0}");
            }

            if (lines.Count > 0)
            {
                session.Network.EnqueueSend(new GameMessageSystemChat(
                    $"  Vitals: {string.Join(", ", lines)} - these follow their attribute rather than earning separately.",
                    ChatMessageType.Broadcast));
            }
        }

        private static void ReportAttribute(Session session, Player player, PropertyAttribute attribute, bool detailed)
        {
            if (!player.Attributes.TryGetValue(attribute, out var ca) || ca == null)
                return;

            var rank = Player.CalcAttributeRank(ca.ExperienceSpent);
            var maxRanks = Player.AttributeMaxRanks();
            var maxValue = PropertyManager.GetLong("attribute_max_value").Item;

            // Shadowgain 122: the SUMMARY quotes the value against the value ceiling, and nothing
            // else. It used to read "247   rank 237 / 280", which put two different ceilings on one
            // line with only one of them attached to a number - so the eye pairs "247" with "280"
            // and concludes the attribute caps at 280. It does not: 280 is the RANK ceiling, 290 is
            // the value ceiling (innate 10 + 280 earned ranks). Apex posted his in #general and the
            // ambiguity was the first thing anyone asked about.
            //
            // Rank stays in the DETAILED view, where it is load-bearing because the next-rank cost
            // is quoted right under it. Chris: *"everything else muddies the point."*
            var line = $"  {attribute,-13} {ca.Base,4:N0} / {maxValue:N0}";

            if (rank > 190)
                line += "   (past your panel's table)";

            session.Network.EnqueueSend(new GameMessageSystemChat(line, ChatMessageType.Broadcast));

            if (!detailed)
                return;

            session.Network.EnqueueSend(new GameMessageSystemChat(
                $"    rank {rank:N0} / {maxRanks:N0} earned - you start at {ca.StartingValue:N0}, so the value ceiling is {maxValue:N0}",
                ChatMessageType.Broadcast));

            session.Network.EnqueueSend(new GameMessageSystemChat(
                $"    experience earned: {ca.ExperienceSpent:N0}", ChatMessageType.Broadcast));

            if (rank >= maxRanks)
            {
                session.Network.EnqueueSend(new GameMessageSystemChat(
                    "    this attribute is at its ceiling - it is finished.", ChatMessageType.Broadcast));
                return;
            }

            var next = Player.AttributeRankCost(rank + 1);

            var remaining = next > ca.ExperienceSpent ? next - ca.ExperienceSpent : 0;

            session.Network.EnqueueSend(new GameMessageSystemChat(
                $"    to rank {rank + 1:N0}: {remaining:N0} more", ChatMessageType.Broadcast));
        }

        /// <summary>
        /// The three vitals, paired with the name a player would type. Keyed on MaxHealth/MaxStamina/
        /// MaxMana internally, which is not what anyone would guess - hence the label.
        /// </summary>
        private static IEnumerable<(string Label, ACE.Server.WorldObjects.Entity.CreatureVital Vital)> Vitals(Player player)
        {
            yield return ("Health", player.Health);
            yield return ("Stamina", player.Stamina);
            yield return ("Mana", player.Mana);
        }

        private static void ReportVital(Session session, string label, ACE.Server.WorldObjects.Entity.CreatureVital cv)
        {
            if (cv == null)
                return;

            session.Network.EnqueueSend(new GameMessageSystemChat(
                $"{label} - {cv.Current:N0} / {cv.MaxValue:N0}, base {cv.Base:N0}", ChatMessageType.Broadcast));

            session.Network.EnqueueSend(new GameMessageSystemChat(
                "  Vitals are not raised directly here - each is held at the same fraction of its ceiling as the attribute that governs it, so it rises when that attribute does.",
                ChatMessageType.Broadcast));
        }

        private static void HandleMySkillsSummary(Session session, Player player)
        {
            var rows = new List<(string Name, ulong Xp, string Line)>();

            foreach (var skill in SkillHelper.ValidSkills)
            {
                var cs = player.GetCreatureSkill(skill, false);

                if (cs == null || cs.AdvancementClass < SkillAdvancementClass.Trained)
                    continue;

                var rank = RealRank(cs);
                var spec = cs.AdvancementClass == SkillAdvancementClass.Specialized ? " (spec)" : "";

                // 109: the TRUE total. Past 4,294,967,295 the skill panel's own figure is a clamped
                // shadow, so this command is the only place the real number can be seen at all.
                var xp = cs.TrueExperienceSpent;

                rows.Add((skill.ToSentence(), xp,
                    $"{skill.ToSentence()}{spec} - rank {rank:N0}, {xp:N0} xp earned"));
            }

            rows.Sort((a, b) => b.Xp.CompareTo(a.Xp));

            session.Network.EnqueueSend(new GameMessageSystemChat(
                $"Experience earned per skill ({rows.Count} skills), most first. Use @myskills <name> for detail.",
                ChatMessageType.Broadcast));

            foreach (var row in rows)
                session.Network.EnqueueSend(new GameMessageSystemChat(row.Line, ChatMessageType.Broadcast));

            // Pruned skills are deliberately excluded above (they are below Trained), but their XP is
            // FROZEN rather than gone - saying so is the difference between a player thinking they
            // set a skill aside and a player thinking they destroyed it.
            var pruned = player.GetPrunedSkills();

            if (pruned.Count > 0)
            {
                session.Network.EnqueueSend(new GameMessageSystemChat(
                    $"{pruned.Count} skill(s) set aside, their experience held. @myskills <name> shows what is waiting.",
                    ChatMessageType.Broadcast));
            }
        }

        /// <summary>
        /// The rank the SERVER believes in. Past the client's table 005 clamps Ranks and carries the
        /// remainder in InitLevel, so CreatureSkill.Ranks alone under-reports a levelled skill.
        /// </summary>
        private static int RealRank(ACE.Server.WorldObjects.Entity.CreatureSkill cs)
        {
            if (!PropertyManager.GetBool("skill_uncap_ranks").Item)
                return cs.Ranks;

            return Player.CalcSkillRankUncapped(cs.AdvancementClass, cs.TrueExperienceSpent);
        }

        private static void ReportSkill(Session session, Player player, Skill skill)
        {
            var cs = player.GetCreatureSkill(skill, false);

            if (cs == null)
            {
                session.Network.EnqueueSend(new GameMessageSystemChat(
                    $"You have no {skill.ToSentence()} skill.", ChatMessageType.Broadcast));
                return;
            }

            var name = skill.ToSentence();

            if (cs.AdvancementClass < SkillAdvancementClass.Trained)
            {
                // Set aside (093 prune), or never trained. The XP distinguishes them, and the
                // distinction is the whole point - one is reversible progress, the other is nothing.
                if (cs.TrueExperienceSpent > 0)
                {
                    session.Network.EnqueueSend(new GameMessageSystemChat(
                        $"{name} is set aside. {cs.TrueExperienceSpent:N0} experience is held for it - re-train it, free, and it returns exactly as it was.",
                        ChatMessageType.Broadcast));
                }
                else
                {
                    session.Network.EnqueueSend(new GameMessageSystemChat(
                        $"{name} is not trained, and has earned no experience.", ChatMessageType.Broadcast));
                }
                return;
            }

            var rank = RealRank(cs);
            var state = cs.AdvancementClass == SkillAdvancementClass.Specialized ? "Specialized" : "Trained";

            session.Network.EnqueueSend(new GameMessageSystemChat(
                $"{name} ({state}) - base {cs.Base:N0}", ChatMessageType.Broadcast));

            var table = Player.GetSkillXPTable(cs.AdvancementClass);
            var topRank = table != null ? table.Count - 1 : 0;

            var rankLine = $"  rank {rank:N0}";

            if (table != null && rank > topRank)
                rankLine += $"  ({rank - topRank:N0} past the client's table - your panel cannot show these)";

            session.Network.EnqueueSend(new GameMessageSystemChat(rankLine, ChatMessageType.Broadcast));

            var xp = cs.TrueExperienceSpent;

            session.Network.EnqueueSend(new GameMessageSystemChat(
                $"  experience earned: {xp:N0}", ChatMessageType.Broadcast));

            // 109: past 4,294,967,295 the skill panel is showing a clamped shadow of this number,
            // and says so, because a player comparing the two would otherwise think one was broken.
            if (xp > uint.MaxValue)
            {
                session.Network.EnqueueSend(new GameMessageSystemChat(
                    $"  (your skill panel can only count to {uint.MaxValue:N0}, so it stopped there - this is the real total)",
                    ChatMessageType.Broadcast));
            }

            var nextXp = Player.CalcSkillXpForRank(cs.AdvancementClass, rank + 1);

            if (nextXp == null)
            {
                // 109 removed the wire-format ceiling that used to end skills here. What remains is
                // the storage limit on the 64-bit total, which is ~9.2 trillion ranks away - so this
                // is now effectively unreachable rather than something a player grinds into.
                session.Network.EnqueueSend(new GameMessageSystemChat(
                    "  this skill has earned all the experience it can hold - it is finished.",
                    ChatMessageType.Broadcast));
                return;
            }

            var remaining = nextXp.Value > xp ? nextXp.Value - xp : 0;

            session.Network.EnqueueSend(new GameMessageSystemChat(
                $"  to rank {rank + 1:N0}: {remaining:N0} more", ChatMessageType.Broadcast));
        }

        // pop
        [CommandHandler("pop", AccessLevel.Player, CommandHandlerFlag.None, 0,
            "Show current world population",
            "")]
        public static void HandlePop(Session session, params string[] parameters)
        {
            CommandHandlerHelper.WriteOutputInfo(session, $"Current world population: {PlayerManager.GetOnlineCount():N0}", ChatMessageType.Broadcast);
        }

        // quest info (uses GDLe formatting to match plugin expectations)
        [CommandHandler("myquests", AccessLevel.Player, CommandHandlerFlag.RequiresWorld, "Shows your quest log")]
        public static void HandleQuests(Session session, params string[] parameters)
        {
            if (!PropertyManager.GetBool("quest_info_enabled").Item)
            {
                session.Network.EnqueueSend(new GameMessageSystemChat("The command \"myquests\" is not currently enabled on this server.", ChatMessageType.Broadcast));
                return;
            }

            var quests = session.Player.QuestManager.GetQuests();

            if (quests.Count == 0)
            {
                session.Network.EnqueueSend(new GameMessageSystemChat("Quest list is empty.", ChatMessageType.Broadcast));
                return;
            }

            foreach (var playerQuest in quests)
            {
                var text = "";
                var questName = QuestManager.GetQuestName(playerQuest.QuestName);
                var quest = DatabaseManager.World.GetCachedQuest(questName);
                if (quest == null)
                {
                    //Console.WriteLine($"Couldn't find quest {playerQuest.QuestName}");
                    continue;
                }

                var minDelta = quest.MinDelta;
                if (QuestManager.CanScaleQuestMinDelta(quest))
                    minDelta = (uint)(quest.MinDelta * PropertyManager.GetDouble("quest_mindelta_rate").Item);

                text += $"{playerQuest.QuestName.ToLower()} - {playerQuest.NumTimesCompleted} solves ({playerQuest.LastTimeCompleted})";
                text += $"\"{quest.Message}\" {quest.MaxSolves} {minDelta}";

                session.Network.EnqueueSend(new GameMessageSystemChat(text, ChatMessageType.Broadcast));
            }
        }

        /// <summary>
        /// For characters/accounts who currently own multiple houses, used to select which house they want to keep
        /// </summary>
        [CommandHandler("house-select", AccessLevel.Player, CommandHandlerFlag.RequiresWorld, 1, "For characters/accounts who currently own multiple houses, used to select which house they want to keep")]
        public static void HandleHouseSelect(Session session, params string[] parameters)
        {
            HandleHouseSelect(session, false, parameters);
        }

        public static void HandleHouseSelect(Session session, bool confirmed, params string[] parameters)
        {
            if (!int.TryParse(parameters[0], out var houseIdx))
                return;

            // ensure current multihouse owner
            if (!session.Player.IsMultiHouseOwner(false))
            {
                log.LogWarning("{Name} tried to /house-select {HouseIdx}, but they are not currently a multi-house owner!", session.Player.Name, houseIdx);
                return;
            }

            // get house info for this index
            var multihouses = session.Player.GetMultiHouses();

            if (houseIdx < 1 || houseIdx > multihouses.Count)
            {
                session.Network.EnqueueSend(new GameMessageSystemChat($"Please enter a number between 1 and {multihouses.Count}.", ChatMessageType.Broadcast));
                return;
            }

            var keepHouse = multihouses[houseIdx - 1];

            // show confirmation popup
            if (!confirmed)
            {
                var houseType = $"{keepHouse.HouseType}".ToLower();
                var loc = HouseManager.GetCoords(keepHouse.SlumLord.Location);

                var msg = $"Are you sure you want to keep the {houseType} at\n{loc}?";
                if (!session.Player.ConfirmationManager.EnqueueSend(new Confirmation_Custom(session.Player.Guid, () => HandleHouseSelect(session, true, parameters)), msg))
                    session.Player.SendWeenieError(WeenieError.ConfirmationInProgress);
                return;
            }

            // house to keep confirmed, abandon the other houses
            var abandonHouses = new List<House>(multihouses);
            abandonHouses.RemoveAt(houseIdx - 1);

            foreach (var abandonHouse in abandonHouses)
            {
                var house = session.Player.GetHouse(abandonHouse.Guid.Full);

                HouseManager.HandleEviction(house, house.HouseOwner ?? 0, true);
            }

            // set player properties for house to keep
            var player = PlayerManager.FindByGuid(keepHouse.HouseOwner ?? 0, out bool isOnline);
            if (player == null)
            {
                log.LogError("{PlayerName}.HandleHouseSelect({HouseIdx}) - couldn't find HouseOwner {HouseOwner} for {KeepHouseName} ({Guid})", session.Player.Name, houseIdx, keepHouse.HouseOwner, keepHouse.Name, keepHouse.Guid);
                return;
            }

            player.HouseId = keepHouse.HouseId;
            player.HouseInstance = keepHouse.Guid.Full;

            player.SaveBiotaToDatabase();

            // update house panel for current player
            var actionChain = new ActionChain();
            actionChain.AddDelaySeconds(3.0f);  // wait for slumlord inventory biotas above to save
            actionChain.AddAction(session.Player, session.Player.HandleActionQueryHouse);
            actionChain.EnqueueChain();
        }

        [CommandHandler("debugcast", AccessLevel.Player, CommandHandlerFlag.RequiresWorld, "Shows debug information about the current magic casting state")]
        public static void HandleDebugCast(Session session, params string[] parameters)
        {
            var physicsObj = session.Player.PhysicsObj;

            var pendingActions = physicsObj.MovementManager.MoveToManager.PendingActions;
            var currAnim = physicsObj.PartArray.Sequence.CurrAnim;

            session.Network.EnqueueSend(new GameMessageSystemChat(session.Player.MagicState.ToString(), ChatMessageType.Broadcast));
            session.Network.EnqueueSend(new GameMessageSystemChat($"IsMovingOrAnimating: {physicsObj.IsMovingOrAnimating}", ChatMessageType.Broadcast));
            session.Network.EnqueueSend(new GameMessageSystemChat($"PendingActions: {pendingActions.Count}", ChatMessageType.Broadcast));
            session.Network.EnqueueSend(new GameMessageSystemChat($"CurrAnim: {currAnim?.Value.Anim.ID:X8}", ChatMessageType.Broadcast));
        }

        [CommandHandler("fixcast", AccessLevel.Player, CommandHandlerFlag.RequiresWorld, "Fixes magic casting if locked up for an extended time")]
        public static void HandleFixCast(Session session, params string[] parameters)
        {
            var magicState = session.Player.MagicState;

            if (magicState.IsCasting && DateTime.UtcNow - magicState.StartTime > TimeSpan.FromSeconds(5))
            {
                session.Network.EnqueueSend(new GameEventCommunicationTransientString(session, "Fixed casting state"));
                session.Player.SendUseDoneEvent();
                magicState.OnCastDone();
            }
        }

        [CommandHandler("castmeter", AccessLevel.Player, CommandHandlerFlag.RequiresWorld, "Shows the fast casting efficiency meter")]
        public static void HandleCastMeter(Session session, params string[] parameters)
        {
            if (parameters.Length == 0)
            {
                session.Player.MagicState.CastMeter = !session.Player.MagicState.CastMeter;
            }
            else
            {
                if (parameters[0].Equals("on", StringComparison.OrdinalIgnoreCase))
                    session.Player.MagicState.CastMeter = true;
                else
                    session.Player.MagicState.CastMeter = false;
            }
            session.Network.EnqueueSend(new GameMessageSystemChat($"Cast efficiency meter {(session.Player.MagicState.CastMeter ? "enabled" : "disabled")}", ChatMessageType.Broadcast));
        }

        private static List<string> configList = new List<string>()
        {
            "Common settings:\nConfirmVolatileRareUse, MainPackPreferred, SalvageMultiple, SideBySideVitals, UseCraftSuccessDialog",
            "Interaction settings:\nAcceptLootPermits, AllowGive, AppearOffline, AutoAcceptFellowRequest, DragItemOnPlayerOpensSecureTrade, FellowshipShareLoot, FellowshipShareXP, IgnoreAllegianceRequests, IgnoreFellowshipRequests, IgnoreTradeRequests, UseDeception",
            "UI settings:\nCoordinatesOnRadar, DisableDistanceFog, DisableHouseRestrictionEffects, DisableMostWeatherEffects, FilterLanguage, LockUI, PersistentAtDay, ShowCloak, ShowHelm, ShowTooltips, SpellDuration, TimeStamp, ToggleRun, UseMouseTurning",
            "Chat settings:\nHearAllegianceChat, HearGeneralChat, HearLFGChat, HearRoleplayChat, HearSocietyChat, HearTradeChat, HearPKDeaths, StayInChatMode",
            "Combat settings:\nAdvancedCombatUI, AutoRepeatAttack, AutoTarget, LeadMissileTargets, UseChargeAttack, UseFastMissiles, ViewCombatTarget, VividTargetingIndicator",
            "Character display settings:\nDisplayAge, DisplayAllegianceLogonNotifications, DisplayChessRank, DisplayDateOfBirth, DisplayFishingSkill, DisplayNumberCharacterTitles, DisplayNumberDeaths"
        };

        /// <summary>
        /// Mapping of GDLE -> ACE CharacterOptions
        /// </summary>
        private static Dictionary<string, string> translateOptions = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            // Common
            { "ConfirmVolatileRareUse", "ConfirmUseOfRareGems" },
            { "MainPackPreferred", "UseMainPackAsDefaultForPickingUpItems" },
            { "SalvageMultiple", "SalvageMultipleMaterialsAtOnce" },
            { "SideBySideVitals", "SideBySideVitals" },
            { "UseCraftSuccessDialog", "UseCraftingChanceOfSuccessDialog" },

            // Interaction
            { "AcceptLootPermits", "AcceptCorpseLootingPermissions" },
            { "AllowGive", "LetOtherPlayersGiveYouItems" },
            { "AppearOffline", "AppearOffline" },
            { "AutoAcceptFellowRequest", "AutomaticallyAcceptFellowshipRequests" },
            { "DragItemOnPlayerOpensSecureTrade", "DragItemToPlayerOpensTrade" },
            { "FellowshipShareLoot", "ShareFellowshipLoot" },
            { "FellowshipShareXP", "ShareFellowshipExpAndLuminance" },
            { "IgnoreAllegianceRequests", "IgnoreAllegianceRequests" },
            { "IgnoreFellowshipRequests", "IgnoreFellowshipRequests" },
            { "IgnoreTradeRequests", "IgnoreAllTradeRequests" },
            { "UseDeception", "AttemptToDeceiveOtherPlayers" },

            // UI
            { "CoordinatesOnRadar", "ShowCoordinatesByTheRadar" },
            { "DisableDistanceFog", "DisableDistanceFog" },
            { "DisableHouseRestrictionEffects", "DisableHouseRestrictionEffects" },
            { "DisableMostWeatherEffects", "DisableMostWeatherEffects" },
            { "FilterLanguage", "FilterLanguage" },
            { "LockUI", "LockUI" },
            { "PersistentAtDay", "AlwaysDaylightOutdoors" },
            { "ShowCloak", "ShowYourCloak" },
            { "ShowHelm", "ShowYourHelmOrHeadGear" },
            { "ShowTooltips", "Display3dTooltips" },
            { "SpellDuration", "DisplaySpellDurations" },
            { "TimeStamp", "DisplayTimestamps" },
            { "ToggleRun", "RunAsDefaultMovement" },
            { "UseMouseTurning", "UseMouseTurning" },

            // Chat
            { "HearAllegianceChat", "ListenToAllegianceChat" },
            { "HearGeneralChat", "ListenToGeneralChat" },
            { "HearLFGChat", "ListenToLFGChat" },
            { "HearRoleplayChat", "ListentoRoleplayChat" },
            { "HearSocietyChat", "ListenToSocietyChat" },
            { "HearTradeChat", "ListenToTradeChat" },
            { "HearPKDeaths", "ListenToPKDeathMessages" },
            { "StayInChatMode", "StayInChatModeAfterSendingMessage" },

            // Combat
            { "AdvancedCombatUI", "AdvancedCombatInterface" },
            { "AutoRepeatAttack", "AutoRepeatAttacks" },
            { "AutoTarget", "AutoTarget" },
            { "LeadMissileTargets", "LeadMissileTargets" },
            { "UseChargeAttack", "UseChargeAttack" },
            { "UseFastMissiles", "UseFastMissiles" },
            { "ViewCombatTarget", "KeepCombatTargetsInView" },
            { "VividTargetingIndicator", "VividTargetingIndicator" },

            // Character Display
            { "DisplayAge", "AllowOthersToSeeYourAge" },
            { "DisplayAllegianceLogonNotifications", "ShowAllegianceLogons" },
            { "DisplayChessRank", "AllowOthersToSeeYourChessRank" },
            { "DisplayDateOfBirth", "AllowOthersToSeeYourDateOfBirth" },
            { "DisplayFishingSkill", "AllowOthersToSeeYourFishingSkill" },
            { "DisplayNumberCharacterTitles", "AllowOthersToSeeYourNumberOfTitles" },
            { "DisplayNumberDeaths", "AllowOthersToSeeYourNumberOfDeaths" },
        };

        /// <summary>
        /// Manually sets a character option on the server. Use /config list to see a list of settings.
        /// </summary>
        [CommandHandler("config", AccessLevel.Player, CommandHandlerFlag.RequiresWorld, 1, "Manually sets a character option on the server.\nUse /config list to see a list of settings.", "<setting> <on/off>")]
        public static void HandleConfig(Session session, params string[] parameters)
        {
            if (!PropertyManager.GetBool("player_config_command").Item)
            {
                session.Network.EnqueueSend(new GameMessageSystemChat("The command \"config\" is not currently enabled on this server.", ChatMessageType.Broadcast));
                return;
            }

            // /config list - show character options
            if (parameters[0].Equals("list", StringComparison.OrdinalIgnoreCase))
            {
                foreach (var line in configList)
                    session.Network.EnqueueSend(new GameMessageSystemChat(line, ChatMessageType.Broadcast));

                return;
            }

            // translate GDLE CharacterOptions for existing plugins
            if (!translateOptions.TryGetValue(parameters[0], out var param) || !Enum.TryParse(param, out CharacterOption characterOption))
            {
                session.Network.EnqueueSend(new GameMessageSystemChat($"Unknown character option: {parameters[0]}", ChatMessageType.Broadcast));
                return;
            }

            var option = session.Player.GetCharacterOption(characterOption);

            // modes of operation:
            // on / off / toggle

            // - if none specified, default to toggle
            var mode = "toggle";

            if (parameters.Length > 1)
            {
                if (parameters[1].Equals("on", StringComparison.OrdinalIgnoreCase))
                    mode = "on";
                else if (parameters[1].Equals("off", StringComparison.OrdinalIgnoreCase))
                    mode = "off";
            }

            // set character option
            if (mode.Equals("on"))
                option = true;
            else if (mode.Equals("off"))
                option = false;
            else
                option = !option;

            session.Player.SetCharacterOption(characterOption, option);

            session.Network.EnqueueSend(new GameMessageSystemChat($"Character option {parameters[0]} is now {(option ? "on" : "off")}.", ChatMessageType.Broadcast));

            // update client
            session.Network.EnqueueSend(new GameEventPlayerDescription(session));
        }

        /// <summary>
        /// Force resend of all visible objects known to this player. Can fix rare cases of invisible object bugs.
        /// Can only be used once every 5 mins max.
        /// </summary>
        [CommandHandler("objsend", AccessLevel.Player, CommandHandlerFlag.RequiresWorld, "Force resend of all visible objects known to this player. Can fix rare cases of invisible object bugs. Can only be used once every 5 mins max.")]
        public static void HandleObjSend(Session session, params string[] parameters)
        {
            // a good repro spot for this is the first room after the door in facility hub
            // in the portal drop / staircase room, the VisibleCells do not have the room after the door
            // however, the room after the door *does* have the portal drop / staircase room in its VisibleCells (the inverse relationship is imbalanced)
            // not sure how to fix this atm, seems like it triggers a client bug..

            if (DateTime.UtcNow - session.Player.PrevObjSend < TimeSpan.FromMinutes(5))
            {
                session.Player.SendTransientError("You have used this command too recently!");
                return;
            }

            var creaturesOnly = parameters.Length > 0 && parameters[0].Contains("creature", StringComparison.OrdinalIgnoreCase);

            var knownObjs = session.Player.GetKnownObjects();

            foreach (var knownObj in knownObjs)
            {
                if (creaturesOnly && !(knownObj is Creature))
                    continue;

                session.Player.RemoveTrackedObject(knownObj, false);
                session.Player.TrackObject(knownObj);
            }
            session.Player.PrevObjSend = DateTime.UtcNow;
        }

        // show player ace server versions
        [CommandHandler("aceversion", AccessLevel.Player, CommandHandlerFlag.RequiresWorld, "Shows this server's version data")]
        public static void HandleACEversion(Session session, params string[] parameters)
        {
            if (!PropertyManager.GetBool("version_info_enabled").Item)
            {
                session.Network.EnqueueSend(new GameMessageSystemChat("The command \"aceversion\" is not currently enabled on this server.", ChatMessageType.Broadcast));
                return;
            }

            var msg = ServerBuildInfo.GetVersionInfo();

            session.Network.EnqueueSend(new GameMessageSystemChat(msg, ChatMessageType.WorldBroadcast));
        }

        // reportbug < code | content > < description >
        [CommandHandler("reportbug", AccessLevel.Player, CommandHandlerFlag.RequiresWorld, 2,
            "Generate a Bug Report",
            "<category> <description>\n" +
            "This command generates a URL for you to copy and paste into your web browser to submit for review by server operators and developers.\n" +
            "Category can be the following:\n" +
            "Creature\n" +
            "NPC\n" +
            "Item\n" +
            "Quest\n" +
            "Recipe\n" +
            "Landblock\n" +
            "Mechanic\n" +
            "Code\n" +
            "Other\n" +
            "For the first three options, the bug report will include identifiers for what you currently have selected/targeted.\n" +
            "After category, please include a brief description of the issue, which you can further detail in the report on the website.\n" +
            "Examples:\n" +
            "/reportbug creature Drudge Prowler is over powered\n" +
            "/reportbug npc Ulgrim doesn't know what to do with Sake\n" +
            "/reportbug quest I can't enter the portal to the Lost City of Frore\n" +
            "/reportbug recipe I cannot combine Bundle of Arrowheads with Bundle of Arrowshafts\n" +
            "/reportbug code I was killed by a Non-Player Killer\n"
            )]
        public static void HandleReportbug(Session session, params string[] parameters)
        {
            if (!PropertyManager.GetBool("reportbug_enabled").Item)
            {
                session.Network.EnqueueSend(new GameMessageSystemChat("The command \"reportbug\" is not currently enabled on this server.", ChatMessageType.Broadcast));
                return;
            }

            var category = parameters[0];
            var description = "";

            for (var i = 1; i < parameters.Length; i++)
                description += parameters[i] + " ";

            description = description.Trim();

            switch (category.ToLower())
            {
                case "creature":
                case "npc":
                case "quest":
                case "item":
                case "recipe":
                case "landblock":
                case "mechanic":
                case "code":
                case "other":
                    break;
                default:
                    category = "Other";
                    break;
            }

            var sn = ConfigManager.Config.Server.WorldName;
            var c = session.Player.Name;

            var st = "ACE";

            //var versions = ServerBuildInfo.GetVersionInfo();
            var databaseVersion = DatabaseManager.World.GetVersion();
            var sv = ServerBuildInfo.FullVersion;
            var pv = databaseVersion.PatchVersion;

            //var ct = PropertyManager.GetString("reportbug_content_type").Item;
            var cg = category.ToLower();

            var w = "";
            var g = "";

            if (cg == "creature" || cg == "npc" || cg == "item")
            {
                var objectId = new ObjectGuid();
                if (session.Player.HealthQueryTarget.HasValue || session.Player.ManaQueryTarget.HasValue || session.Player.CurrentAppraisalTarget.HasValue)
                {
                    if (session.Player.HealthQueryTarget.HasValue)
                        objectId = new ObjectGuid((uint)session.Player.HealthQueryTarget);
                    else if (session.Player.ManaQueryTarget.HasValue)
                        objectId = new ObjectGuid((uint)session.Player.ManaQueryTarget);
                    else
                        objectId = new ObjectGuid((uint)session.Player.CurrentAppraisalTarget);

                    //var wo = session.Player.CurrentLandblock?.GetObject(objectId);

                    var wo = session.Player.FindObject(objectId.Full, Player.SearchLocations.Everywhere);

                    if (wo != null)
                    {
                        w = $"{wo.WeenieClassId}";
                        g = $"0x{wo.Guid:X8}";
                    }
                }
            }

            var l = session.Player.Location.ToLOCString();

            var issue = description;

            var urlbase = $"https://www.accpp.net/bug?";

            var url = urlbase;
            if (sn.Length > 0)
                url += $"sn={Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(sn))}";
            if (c.Length > 0)
                url += $"&c={Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(c))}";
            if (st.Length > 0)
                url += $"&st={Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(st))}";
            if (sv.Length > 0)
                url += $"&sv={Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(sv))}";
            if (pv.Length > 0)
                url += $"&pv={Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(pv))}";
            //if (ct.Length > 0)
            //    url += $"&ct={Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(ct))}";
            if (cg.Length > 0)
            {
                if (cg == "npc")
                    cg = cg.ToUpper();
                else
                    cg = char.ToUpper(cg[0]) + cg.Substring(1);
                url += $"&cg={Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(cg))}";
            }
            if (w.Length > 0)
                url += $"&w={Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(w))}";
            if (g.Length > 0)
                url += $"&g={Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(g))}";
            if (l.Length > 0)
                url += $"&l={Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(l))}";
            if (issue.Length > 0)
                url += $"&i={Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(issue))}";

            var msg = "\n\n\n\n";
            msg += "Bug Report - Copy and Paste the following URL into your browser to submit a bug report\n";
            msg += "-=-\n";
            msg += $"{url}\n";
            msg += "-=-\n";
            msg += "\n\n\n\n";

            session.Network.EnqueueSend(new GameMessageSystemChat(msg, ChatMessageType.AdminTell));
        }
    }
}
