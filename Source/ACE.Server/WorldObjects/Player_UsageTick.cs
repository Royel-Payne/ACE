using System;

using ACE.Entity.Enum;
using ACE.Entity.Enum.Properties;
using ACE.Server.Entity;
using ACE.Server.Managers;
using ACE.Server.Physics.Common;
using Microsoft.Extensions.Logging;

namespace ACE.Server.WorldObjects
{
    partial class Player
    {
        /// <summary>
        /// Shadowgain 008/009: where the player was when a movement-driven award last fired.
        /// Net displacement is measured against THIS, not against the previous heartbeat, which is
        /// what makes running in a tight circle worthless - you have to actually get somewhere.
        /// </summary>
        private ACE.Entity.Position LastUsageTickPosition;

        /// <summary>
        /// Shadowgain 008/009: distinct cells visited since the last movement award, used INDOORS.
        /// Dungeon coordinates are cell-local - each room has its own origin - so PositionX/Y do not
        /// accumulate as you travel and a displacement test can never pass underground. Counting
        /// distinct cells is the meaningful measure of "actually went somewhere" down there.
        /// </summary>
        private readonly System.Collections.Generic.HashSet<uint> UsageTickCellsVisited = new System.Collections.Generic.HashSet<uint>();

        /// <summary>
        /// Shadowgain 010: stamina spent since the last Endurance payout. Accumulated rather than
        /// awarded per point, because stamina drains a point at a time and per-point awards would be
        /// both noisy and dominated by the minimum-award floor.
        /// </summary>
        private uint StaminaSpentSinceTick;

        /// <summary>
        /// Shadowgain 010: called from UpdateVitalDelta whenever a player spends stamina.
        /// </summary>
        public void TrackStaminaSpent(uint amount)
        {
            // saturate rather than wrap; the tick clears this every ~5s anyway
            if (StaminaSpentSinceTick < uint.MaxValue - amount)
                StaminaSpentSinceTick += amount;
        }

        /// <summary>
        /// Shadowgain 010: pays out Endurance for stamina burned since the last tick.
        ///
        /// Difficulty is the stamina SPENT, which is external to Endurance - the cost of a swing or
        /// an evade comes from the weapon and the action, not from the attribute being raised. (Max
        /// stamina derives from Endurance, but the amount *spent* does not, so the anti-runaway rule
        /// holds.) The ratio still self-limits against Endurance's own Base.
        /// </summary>
        private void AwardExertionEndurance()
        {
            var spent = StaminaSpentSinceTick;

            StaminaSpentSinceTick = 0;

            if (spent == 0 || !PropertyManager.GetBool("endurance_from_exertion").Item)
                return;

            var scale = PropertyManager.GetDouble("endurance_exertion_multiplier").Item;

            var difficulty = (uint)Math.Max(1, Math.Round(spent * scale));

            AwardAttributeUsageXP(PropertyAttribute.Endurance, difficulty);

            if (PropertyManager.GetBool("attribute_debug_logging").Item)
                log.LogInformation("{Text:l}", $"[EXERTION] {Name} | stamina spent={spent} -> difficulty={difficulty}");
        }

        /// <summary>
        /// Shadowgain 008 + 009: the shared movement tick, called from Heartbeat (~5s).
        ///
        /// Entries 008 (Quickness/Run from travel) and 009 (Strength from hauling while
        /// overburdened) are implemented together because they need identical plumbing: a
        /// net-displacement check that cannot be farmed by standing still or circling.
        /// </summary>
        public void UsageMovementTick()
        {
            var debug = PropertyManager.GetBool("attribute_debug_logging").Item;

            if (Location == null || IsDead)
                return;

            // NOTE: deliberately not gating on Teleporting. PlayerEnterWorld sets it true and only
            // OnTeleportComplete clears it, so a logged-in player can sit with it stuck true - which
            // silently disabled every movement award. Oversized jumps are filtered by distance below,
            // which handles actual teleports anyway.
            if (LastUsageTickPosition == null)
            {
                LastUsageTickPosition = new ACE.Entity.Position(Location);

                if (debug)
                    log.LogInformation("{Text:l}", $"[MOVETICK] {Name} | anchor set");

                return;
            }

            // ---- INDOOR PATH -------------------------------------------------------------------
            // Underground, positions are cell-local: each room has its own coordinate origin, so
            // running through a dungeon never accumulates displacement and the outdoor test can
            // never fire. Chris confirmed live - no ticks at all inside a dungeon. Count distinct
            // cells entered instead. A 2-room shuffle can only ever reach 2 distinct cells, so the
            // threshold still resists pacing back and forth.
            if (Location.Indoors)
            {
                UsageTickCellsVisited.Add(Location.Cell);

                var cellsNeeded = (int)Math.Max(2, PropertyManager.GetLong("movement_gain_indoor_cells").Item);

                if (UsageTickCellsVisited.Count < cellsNeeded)
                {
                    if (debug)
                        log.LogInformation("{Text:l}", $"[MOVETICK] {Name} | SKIP=indoorCells | {UsageTickCellsVisited.Count}/{cellsNeeded} distinct cells");

                    return;
                }

                if (debug)
                    log.LogInformation("{Text:l}", $"[MOVETICK] {Name} | AWARD=indoor | {UsageTickCellsVisited.Count} distinct cells");

                UsageTickCellsVisited.Clear();
                LastUsageTickPosition = new ACE.Entity.Position(Location);

                AwardMovementGains();
                AwardOverburdenStrength();
                return;
            }

            // outdoors from here - reset the indoor tracker so leaving a dungeon starts clean
            UsageTickCellsVisited.Clear();

            // Cross-landblock distance is only trustworthy OUTDOORS. Position.DistanceTo falls back to
            // (landblockX - landblockX) * 192 + offset, which assumes the outdoor grid - ACE's own
            // source says "verify this is working correctly if one of these is indoors" and evidently
            // never did. Dungeon landblocks are not on that grid, so a measurement spanning an
            // indoor/outdoor boundary is meaningless, and was producing a large bogus distance that
            // fired an award for merely walking out of a dungeon.
            //
            // Inside a dungeon the landblock does not change, so plain 3D distance applies and travel
            // is credited normally. Outdoor travel across landblocks is fine too. Only the boundary
            // is untrustworthy - there we re-anchor and skip.
            if (Location.LandblockId != LastUsageTickPosition.LandblockId
                && (Location.Indoors || LastUsageTickPosition.Indoors))
            {
                if (debug)
                    log.LogInformation("{Text:l}", $"[MOVETICK] {Name} | SKIP=indoorBoundary | re-anchoring, cross-landblock distance is unreliable indoors");

                LastUsageTickPosition = new ACE.Entity.Position(Location);
                return;
            }

            var distance = Location.DistanceTo(LastUsageTickPosition);

            // A teleport/recall is not travel. Reset the anchor and award nothing, so portalling
            // around the world cannot be used as a movement grind.
            var maxDistance = PropertyManager.GetDouble("movement_gain_max_distance").Item;

            if (distance > maxDistance)
            {
                if (debug)
                    log.LogInformation("{Text:l}", $"[MOVETICK] {Name} | SKIP=teleport | distance={distance:N1} > {maxDistance:N1}");

                LastUsageTickPosition = new ACE.Entity.Position(Location);
                return;
            }

            // THE anti-AFK rule. Standing still gives 0 distance; running in a circle returns you to
            // roughly where you started, so displacement stays under the threshold and pays nothing.
            var minDisplacement = PropertyManager.GetDouble("movement_gain_min_displacement").Item;

            if (distance < minDisplacement)
            {
                if (debug)
                    log.LogInformation("{Text:l}", $"[MOVETICK] {Name} | SKIP=tooClose | distance={distance:N1} < {minDisplacement:N1}");

                return;
            }

            if (debug)
                log.LogInformation("{Text:l}", $"[MOVETICK] {Name} | AWARD | distance={distance:N1} (min {minDisplacement:N1})");

            LastUsageTickPosition = new ACE.Entity.Position(Location);

            AwardMovementGains();
            AwardOverburdenStrength();
        }

        /// <summary>
        /// Shadowgain 008: travel raises Quickness and the Run skill.
        /// Difficulty is a flat configured value, NOT derived from Quickness or Run - deriving it
        /// from the thing being raised is the 003 Shield runaway. The ratio still self-limits,
        /// because the divisor is the attribute/skill's own Base.
        /// </summary>
        private void AwardMovementGains()
        {
            var difficulty = (uint)Math.Max(1, PropertyManager.GetLong("movement_gain_difficulty").Item);

            AwardAttributeUsageXP(PropertyAttribute.Quickness, difficulty);

            var runSkill = GetCreatureSkill(Skill.Run);

            if (runSkill != null)
                Proficiency.OnSuccessUse(this, runSkill, difficulty);
        }

        /// <summary>
        /// Shadowgain 009: Strength rises ONLY while overburdened - carrying a normal load pays
        /// nothing. You have to actually be over capacity and suffering for it.
        ///
        /// Difficulty is the overburden AMOUNT (units over capacity), not burden percentage.
        /// Percentage would be self-referential: capacity derives from Strength, so a percentage
        /// would shift as Strength changed. The absolute amount is safe, and self-limiting in the
        /// right direction - capacity grows with Strength, so a fixed load overburdens you less
        /// over time and pays less. To keep gaining you must carry more.
        ///
        /// Being overburdened already costs 30% of Run, Jump, Melee Defense and Missile Defense,
        /// so this is a real trade rather than a free passive.
        /// </summary>
        private void AwardOverburdenStrength()
        {
            if (!PropertyManager.GetBool("burden_strength_gain").Item)
                return;

            // Uses the same capacity the game itself uses for the burden penalty, so gain lines up
            // exactly with the state the client reports ("You are currently overburdened by N").
            var capacity = EncumbranceSystem.EncumbranceCapacity((int)Strength.Current, AugmentationIncreasedCarryingCapacity);

            var carried = EncumbranceVal ?? 0;

            if (carried <= capacity)
                return;

            var overburdenUnits = carried - capacity;

            // SCALE CORRECTION. Burden is measured in units of a few thousand, while every other
            // difficulty in the system is a skill/defence value in the tens - melee reads ~72, the
            // movement tick 30. Feeding raw burden in made difficulty ~30x out of scale: a first
            // test paid 4132 xp and took Strength from rank 0 to 10 in ONE tick. The ratio cap
            // cannot save that, because it bounds the multiplier, not the difficulty itself.
            var divisor = Math.Max(1.0, PropertyManager.GetDouble("burden_strength_divisor").Item);

            var overburden = (uint)Math.Max(1, Math.Round(overburdenUnits / divisor));

            AwardAttributeUsageXP(PropertyAttribute.Strength, overburden);
        }
    }
}
