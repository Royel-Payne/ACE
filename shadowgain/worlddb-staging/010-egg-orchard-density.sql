-- Shadowgain 234: Egg Orchard density + respawn - EO must out-earn the Matron Hive.
-- MARKER: SELECT (SELECT COUNT(*) FROM ace_world.weenie WHERE class_Id=900234)>0 AND (SELECT COUNT(*) FROM ace_world.landblock_instance WHERE guid=0x7002B000 AND weenie_Class_Id=7932)=1 AND (SELECT COUNT(*) FROM ace_world.landblock_instance WHERE guid=0x700C8000 AND weenie_Class_Id=900234)=1 AND (SELECT COUNT(*) FROM ace_world.landblock_instance WHERE guid=0x70064000 AND weenie_Class_Id=900235)=1 AND (SELECT value FROM ace_world.weenie_properties_int WHERE object_Id=31928 AND type=86)=200 AND (SELECT COUNT(*) FROM ace_world.landblock_instance WHERE landblock IN (0x002B,0x0064,0x00C8) AND (guid & 0xFFF) BETWEEN 0x800 AND 0x8FF)=282;
--
-- WHY. Black Breath on LIVE, 2026-12-02: EO East at the 1.3x ladder bonus only TIED the Hive (~200-240M XP/h vs 240M),
-- so EO's base is 25-35% below it. Same level-185 Slasher/Slayer in both; the difference is density. Each EO copy is
-- 159 single-mob spots on ONE shared "Linkable Monster Generator (4 Min.)" (7932); the Hive (0x6146) is 138 "Asheron
-- Invasion Extreme" scatter generators x 6 = up to 828. Usage XP scales with fights per hour, and a geared solo player
-- clears EO then waits on respawn. Chris, from retail: you left the Hives for EO the moment you could, because EO paid.
--
-- WHAT THIS FILE DOES, in each of Egg Orchard (0x002B), East (0x0064) and West (0x00C8):
--  1. RESPAWN. The landblock's link generator (guid 0x7LLLL000) is repointed from the world-wide 7932 to 900234, a copy
--     whose template profile delay is the knob. ACE's AddGeneratorLinks copies profile[0]'s Delay onto all 159 links,
--     so this retimes the original spots without touching any other dungeon. 7932 itself stays untouched.
--  2. DENSITY. Beside each of the 141 level-185 spots (Slasher, Slayer, Ripper; larvae excluded), a hidden "brood"
--     generator spawns that spot's mob type N more times, SCATTERED within the radius the way the Hive's generators do
--     (where_Create 2), so they don't stack on one point. Guid = the spot's guid + 0x800 (spots use 0x004-0x0A2).
--     Ripper broods carry the ripper's own "ninja" ambush chance (34014 on death) - intended retail encounter.
--
-- THE KNOBS live in ONE place, the generator profiles below: per landblock, how many extra per spot (init/max) and
-- the respawn delay in seconds, plus the three portal level gates at the end. Change the VALUES and restart.
-- 234 TIERS (Chris, 2026-12-02, after his TEST runs): the three copies become a ladder instead of one setting -
--   Egg Orchard 0x002B  STOCK: 159 spots, 240 s (7932), portal level 140 (stock). Only the 1.3x ladder bonus applies.
--   Egg Orchard East    +1 per spot, 180 s, portal level 180  (was +2/120 s on the first TEST pass; Chris: "2x ... bump
--                       the respawn time to 3-4 minutes")
--   Chris, 2026-12-02: "They should ladder.. Egg Orchard should be slower spawn than East, and West the fastest densist,
--   I just didn't think East and West should be too close to each other." 
--   Egg Orchard West    +3 per spot, 120 s, portal level 200  (fellowship scale; Chris, epic-only gear and no luminance,
--                       could not clear lower's first room solo: "we really need a fully Leg geared player to test that")
-- East has its own link generator (900235) so its original spots can respawn on a different clock.
--
-- Weenie ids: 900234 link generator; broods 900241-900249 = (EO, East, West) x (Slasher 31007, Slayer 31008, Ripper 31005).
-- Bodies cloned from 7932 and the Hive's 24411. Enum values from source: RegenLocationType Scatter=2, Specific=4;
-- RegenerationType Destruction=1; PropertyFloat RegenerationInterval=41, GeneratorRadius=43;
-- PropertyInt MaxGeneratedObjects=81, InitGeneratedObjects=82.
--
-- Rides the content folder (re-applied on every startup, after ACE's world update check). Idempotent: removes its own rows
-- first. No SQL user variables (ACE's loader connection disallows them).

-- ---------- clean up our own rows ----------
DELETE FROM ace_world.landblock_instance
 WHERE landblock IN (0x002B, 0x0064, 0x00C8) AND (guid & 0xFFF) BETWEEN 0x800 AND 0x8FF;
UPDATE ace_world.landblock_instance SET weenie_Class_Id = 7932
 WHERE guid IN (0x7002B000, 0x70064000, 0x700C8000);
-- every weenie property table cascades from weenie(class_Id)
DELETE FROM ace_world.weenie WHERE class_Id IN (900234, 900235) OR class_Id BETWEEN 900241 AND 900249;

-- ---------- the weenies ----------
INSERT INTO ace_world.weenie (class_Id, class_Name, type) VALUES
  (900234, 'ace900234-eolinkgen',           1),
  (900235, 'ace900235-eoeastlinkgen',       1),
  (900241, 'ace900241-eobrood-eo-slasher',  1), (900242, 'ace900242-eobrood-eo-slayer',  1), (900243, 'ace900243-eobrood-eo-ripper',  1),
  (900244, 'ace900244-eobrood-east-slasher',1), (900245, 'ace900245-eobrood-east-slayer',1), (900246, 'ace900246-eobrood-east-ripper',1),
  (900247, 'ace900247-eobrood-west-slasher',1), (900248, 'ace900248-eobrood-west-slayer',1), (900249, 'ace900249-eobrood-west-ripper',1);

-- 900234 = 7932's body
INSERT INTO ace_world.weenie_properties_int    (object_Id, type, value) SELECT 900234, type, value FROM ace_world.weenie_properties_int    WHERE object_Id = 7932;
INSERT INTO ace_world.weenie_properties_bool   (object_Id, type, value) SELECT 900234, type, value FROM ace_world.weenie_properties_bool   WHERE object_Id = 7932;
INSERT INTO ace_world.weenie_properties_float  (object_Id, type, value) SELECT 900234, type, value FROM ace_world.weenie_properties_float  WHERE object_Id = 7932;
INSERT INTO ace_world.weenie_properties_d_i_d  (object_Id, type, value) SELECT 900234, type, value FROM ace_world.weenie_properties_d_i_d  WHERE object_Id = 7932;
INSERT INTO ace_world.weenie_properties_string (object_Id, type, value) VALUES (900234, 1, 'Egg Orchard Link Generator');
INSERT INTO ace_world.weenie_properties_int    (object_Id, type, value) SELECT 900235, type, value FROM ace_world.weenie_properties_int    WHERE object_Id = 7932;
INSERT INTO ace_world.weenie_properties_bool   (object_Id, type, value) SELECT 900235, type, value FROM ace_world.weenie_properties_bool   WHERE object_Id = 7932;
INSERT INTO ace_world.weenie_properties_float  (object_Id, type, value) SELECT 900235, type, value FROM ace_world.weenie_properties_float  WHERE object_Id = 7932;
INSERT INTO ace_world.weenie_properties_d_i_d  (object_Id, type, value) SELECT 900235, type, value FROM ace_world.weenie_properties_d_i_d  WHERE object_Id = 7932;
INSERT INTO ace_world.weenie_properties_string (object_Id, type, value) VALUES (900235, 1, 'Egg Orchard East Link Generator');

-- broods = the Hive generator's (24411) body: hidden, ethereal, stuck
INSERT INTO ace_world.weenie_properties_int (object_Id, type, value)
  SELECT w.class_Id, p.type, p.value FROM ace_world.weenie w JOIN ace_world.weenie_properties_int p ON p.object_Id = 24411
   WHERE w.class_Id BETWEEN 900241 AND 900249 AND p.type NOT IN (81, 82);
INSERT INTO ace_world.weenie_properties_bool (object_Id, type, value)
  SELECT w.class_Id, p.type, p.value FROM ace_world.weenie w JOIN ace_world.weenie_properties_bool p ON p.object_Id = 24411
   WHERE w.class_Id BETWEEN 900241 AND 900249;
INSERT INTO ace_world.weenie_properties_float (object_Id, type, value)
  SELECT w.class_Id, p.type, p.value FROM ace_world.weenie w JOIN ace_world.weenie_properties_float p ON p.object_Id = 24411
   WHERE w.class_Id BETWEEN 900241 AND 900249 AND p.type NOT IN (41, 43);
INSERT INTO ace_world.weenie_properties_d_i_d (object_Id, type, value)
  SELECT w.class_Id, p.type, p.value FROM ace_world.weenie w JOIN ace_world.weenie_properties_d_i_d p ON p.object_Id = 24411
   WHERE w.class_Id BETWEEN 900241 AND 900249;
INSERT INTO ace_world.weenie_properties_string (object_Id, type, value)
  SELECT class_Id, 1, 'Egg Orchard Brood Generator' FROM ace_world.weenie WHERE class_Id BETWEEN 900241 AND 900249;
INSERT INTO ace_world.weenie_properties_float (object_Id, type, value)
  SELECT class_Id, 41, 60 FROM ace_world.weenie WHERE class_Id BETWEEN 900241 AND 900249;   -- heartbeat 60 s, as 7932
INSERT INTO ace_world.weenie_properties_float (object_Id, type, value)
  SELECT class_Id, 43, 6  FROM ace_world.weenie WHERE class_Id BETWEEN 900241 AND 900249;   -- scatter radius, metres

-- ---------- THE KNOBS ----------
-- (generator, probability, mob, delay s, init, max, when 1=Destruction, where)
INSERT INTO ace_world.weenie_properties_generator
  (object_Id, probability, weenie_Class_Id, delay, init_Create, max_Create, when_Create, where_Create, stack_Size, palette_Id, shade, obj_Cell_Id, origin_X, origin_Y, origin_Z, angles_W, angles_X, angles_Y, angles_Z)
VALUES
  -- original spots. Template only; spawns the placeholder 3666 like 7932 (stock 240 s).
  (900234, -1,  3666, 120, 1, 1, 1, 4, -1, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0),   -- West: 120 s
  (900235, -1,  3666, 180, 1, 1, 1, 4, -1, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0),   -- East: 180 s
  -- Egg Orchard (0x002B): defined but NOT placed (stock tier); kept so a future +1 is a one-line placement change
  (900241, -1, 31007, 120, 1, 1, 1, 2, -1, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0),
  (900242, -1, 31008, 120, 1, 1, 1, 2, -1, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0),
  (900243, -1, 31005, 120, 1, 1, 1, 2, -1, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0),
  -- Egg Orchard East (0x0064): +1 per spot, 180 s
  (900244, -1, 31007, 180, 1, 1, 1, 2, -1, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0),
  (900245, -1, 31008, 180, 1, 1, 1, 2, -1, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0),
  (900246, -1, 31005, 180, 1, 1, 1, 2, -1, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0),
  -- Egg Orchard West (0x00C8): +3 per spot
  (900247, -1, 31007, 120, 3, 3, 1, 2, -1, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0),
  (900248, -1, 31008, 120, 3, 3, 1, 2, -1, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0),
  (900249, -1, 31005, 120, 3, 3, 1, 2, -1, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0);

-- generator totals follow the profiles (MaxGeneratedObjects / InitGeneratedObjects)
INSERT INTO ace_world.weenie_properties_int (object_Id, type, value)
  SELECT object_Id, 81, max_Create  FROM ace_world.weenie_properties_generator WHERE object_Id BETWEEN 900241 AND 900249;
INSERT INTO ace_world.weenie_properties_int (object_Id, type, value)
  SELECT object_Id, 82, init_Create FROM ace_world.weenie_properties_generator WHERE object_Id BETWEEN 900241 AND 900249;

-- ---------- placement ----------
UPDATE ace_world.landblock_instance SET weenie_Class_Id = 900234
 WHERE guid = 0x700C8000 AND weenie_Class_Id = 7932;
UPDATE ace_world.landblock_instance SET weenie_Class_Id = 900235
 WHERE guid = 0x70064000 AND weenie_Class_Id = 7932;

-- one brood generator on top of every level-185 spot, same cell/position/facing, guid + 0x800
INSERT INTO ace_world.landblock_instance
  (guid, weenie_Class_Id, obj_Cell_Id, origin_X, origin_Y, origin_Z, angles_W, angles_X, angles_Y, angles_Z, is_Link_Child)
SELECT i.guid + 0x800,
       900241 + 3 * (CASE i.landblock WHEN 0x002B THEN 0 WHEN 0x0064 THEN 1 ELSE 2 END)
              +     (CASE i.weenie_Class_Id WHEN 31007 THEN 0 WHEN 31008 THEN 1 ELSE 2 END),
       i.obj_Cell_Id, i.origin_X, i.origin_Y, i.origin_Z, i.angles_W, i.angles_X, i.angles_Y, i.angles_Z, 0
  FROM ace_world.landblock_instance i
 WHERE i.landblock IN (0x0064, 0x00C8)                                  -- 234: plain Egg Orchard stays stock
   AND i.weenie_Class_Id IN (31005, 31007, 31008)
   AND (i.guid & 0xFFF) < 0x800;

-- ---------- level gates (PropertyInt MinLevel = 86) on the three entry portals; stock is 140 on all three ----------
UPDATE ace_world.weenie_properties_int SET value = 140 WHERE object_Id = 30964 AND type = 86;   -- Egg Orchard
UPDATE ace_world.weenie_properties_int SET value = 180 WHERE object_Id = 31926 AND type = 86;   -- Egg Orchard East
UPDATE ace_world.weenie_properties_int SET value = 200 WHERE object_Id = 31928 AND type = 86;   -- Egg Orchard West
