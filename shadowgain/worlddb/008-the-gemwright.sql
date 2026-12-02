-- Shadowgain 233: Sereth Duskmantle, the Shadow Gemwright - the Scintillating Gem turn-in for the permanent gain boost.
-- MARKER: SELECT (SELECT COUNT(*) FROM ace_world.weenie WHERE class_Id=900233)>0 AND (SELECT COUNT(*) FROM ace_world.landblock_instance WHERE guid=0x7C6A907C)>0 AND (SELECT COUNT(*) FROM ace_world.weenie_properties_emote WHERE object_Id=900233 AND category=1 AND weenie_Class_Id=6621)>0;
--
-- WHAT HE DOES. Hand him a Scintillating Gem (wcid 6621) at level 150+ and the character's skill, attribute and
-- kill-luminance gain rise permanently: +10% for each of the first 10, +1% for every one after, without end (dials
-- scint_boost_*). Dark Isle Corrupted Essences and Vissidal Gold Shallows Shredder Fins - trophies whose old XP
-- turn-ins are worthless past level 160 - buy the same turn-in in bundles. Chris, 2026-12-01: one progression
-- currency, several sources.
--
-- HOW. Every turn-in is a REFUSE emote keyed on the item, whose only action is IncrementIntStat on PropertyInt 9101
-- (ShadowgainScintTurnIns), carrying weenie_Class_Id = the item to take and stack_Size = how many make one turn-in.
-- EmoteManager hands that to Player.HandleScintTurnIn, which checks the level, counts the items, consumes, counts
-- and reports - all in the BINARY. Refuse (category 1) and not Give (6) on purpose: Give takes the item before any
-- check runs, Refuse only lets him examine it, so a refused turn-in can never cost the player anything.
-- Without the code this NPC is inert; without this file the code has no one to hand gems to. Ship together.
--
-- Enum values generated from source, never typed: EmoteCategory Refuse=1, Use=7; EmoteType IncrementIntStat=54,
-- Tell=10; PropertyInt.ShadowgainScintTurnIns=9101.
--
-- Body cloned from Qath al-Haddash, Rogue Scholar (32217): a standard Male Gharu'ndim (heritage 2, gender 1, setup
-- 0x02000001) - attributes and appearance, not his emotes or outfit (see below). The first donor, Talira Dain (25584),
-- was a spectral body (setup 0x0200004E, no heritage): purple ghost effects, "Human" on appraisal, and no clothes drawn.
-- SPAWN: guid 0x7C6A907C (next free tail slot in Arwic's static range), Chris's /loc beside Monroe and Marid,
-- the Stipend Officer and Vendor: 0xC6A9001C [76.073524 93.859978 42.005001].
--
-- Rides the content folder like every worlddb file: re-applied on every startup after ACE's world update check (233).
-- Idempotent: deletes its own rows first. No SQL user variables (ACE's loader connection disallows them), so the
-- action rows find their emote by (object, category, item) instead of LAST_INSERT_ID().

DELETE a FROM ace_world.weenie_properties_emote_action a
  JOIN ace_world.weenie_properties_emote e ON e.id = a.emote_Id
 WHERE e.object_Id = 900233;
DELETE FROM ace_world.weenie_properties_emote         WHERE object_Id = 900233;
DELETE FROM ace_world.weenie_properties_int           WHERE object_Id = 900233;
DELETE FROM ace_world.weenie_properties_bool          WHERE object_Id = 900233;
DELETE FROM ace_world.weenie_properties_float         WHERE object_Id = 900233;
DELETE FROM ace_world.weenie_properties_string        WHERE object_Id = 900233;
DELETE FROM ace_world.weenie_properties_d_i_d         WHERE object_Id = 900233;
DELETE FROM ace_world.weenie_properties_attribute     WHERE object_Id = 900233;
DELETE FROM ace_world.weenie_properties_attribute_2nd WHERE object_Id = 900233;
DELETE FROM ace_world.weenie_properties_position      WHERE object_Id = 900233;
DELETE FROM ace_world.weenie_properties_create_list   WHERE object_Id = 900233;
DELETE FROM ace_world.weenie                          WHERE class_Id  = 900233;

INSERT INTO ace_world.weenie (class_Id, class_Name, type)
VALUES (900233, 'ace900233-serethduskmantle', 10);    -- 10 = WeenieType.Creature

INSERT INTO ace_world.weenie_properties_int (object_Id, type, value)
  SELECT 900233, type, value FROM ace_world.weenie_properties_int WHERE object_Id = 32217;
INSERT INTO ace_world.weenie_properties_bool (object_Id, type, value)
  SELECT 900233, type, value FROM ace_world.weenie_properties_bool WHERE object_Id = 32217;
INSERT INTO ace_world.weenie_properties_float (object_Id, type, value)
  SELECT 900233, type, value FROM ace_world.weenie_properties_float WHERE object_Id = 32217;
INSERT INTO ace_world.weenie_properties_d_i_d (object_Id, type, value)
  SELECT 900233, type, value FROM ace_world.weenie_properties_d_i_d WHERE object_Id = 32217;
INSERT INTO ace_world.weenie_properties_attribute (object_Id, type, init_Level, level_From_C_P, c_p_Spent)
  SELECT 900233, type, init_Level, level_From_C_P, c_p_Spent
    FROM ace_world.weenie_properties_attribute WHERE object_Id = 32217;
INSERT INTO ace_world.weenie_properties_attribute_2nd (object_Id, type, init_Level, level_From_C_P, c_p_Spent, current_Level)
  SELECT 900233, type, init_Level, level_From_C_P, c_p_Spent, current_Level
    FROM ace_world.weenie_properties_attribute_2nd WHERE object_Id = 32217;

-- anything vendor-ish the donor might carry
DELETE FROM ace_world.weenie_properties_d_i_d WHERE object_Id = 900233 AND type = 57;             -- AlternateCurrency
DELETE FROM ace_world.weenie_properties_int   WHERE object_Id = 900233 AND type IN (74, 75, 76);  -- Merchandise*
DELETE FROM ace_world.weenie_properties_bool  WHERE object_Id = 900233 AND type = 39;             -- DealMagicalItems

INSERT INTO ace_world.weenie_properties_string (object_Id, type, value) VALUES
  (900233, 1, 'Sereth Duskmantle'),
  (900233, 5, 'Shadow Gemwright');                    -- 5 = Template, the title under the name

-- Worn outfit, explicit rather than cloned: Talira's Asheron's Supreme Raiment, crown and sollerets did not render on
-- the clone (TEST 2026-12-02: he stood in his smallclothes holding only the stone). Chris's call, "as a mean JOKE": the
-- man who takes your Scintillating Gems wears what they used to buy, in its ORIGINAL pre-nerf cut (6600/6606, base
-- AL 190; the patched "new" versions are 7658/7689 at 150), with gold plate hands and feet and an old purple Olthoi
-- helm. Palettes from ACE's PaletteTemplate enum, computed, not typed: Gold = 21 (LightGoldMetal = 34 drew BLUE on plate), Purple = 13. The suit's rows
-- carry the items' OWN palettes (coat 21/0.3, leggings 18/0.3): palette 0 in a create-list row overrides the item's default
-- and drew it in Neo-GSA colours. 6600/6606 are the true pre-patch pieces - no wield requirement; 14831-14834 and
-- 14839-14842 are Neo-GSA (level 30 required).
INSERT INTO ace_world.weenie_properties_create_list
  (object_Id, destination_Type, weenie_Class_Id, stack_Size, palette, shade, try_To_Bond)
VALUES
  (900233, 2,  6600, 1, 21, 0.3, 0),    -- Greater Amuli Shadow Coat (original), its own gold palette
  (900233, 2,  6606, 1, 18, 0.3, 0),    -- Greater Amuli Shadow Leggings (original), its own palette
  (900233, 2,    57, 1, 21, 0.3, 0),    -- Platemail Gauntlets, gold
  (900233, 2,   107, 1, 21, 0.3, 0),    -- Sollerets, gold
  (900233, 2,  3715, 1, 13, 0.5, 0),    -- Olthoi Helm (old helmolthoi), purple
  (900233, 2,  8904, 1,  0, 0,   0);    -- Focusing Stone, in hand

-- the emotes: Use (talk) explains; each Refuse routes one kind of turn-in to the server
INSERT INTO ace_world.weenie_properties_emote (object_Id, category, probability, weenie_Class_Id) VALUES
  (900233, 7, 1, NULL),       -- Use
  (900233, 1, 1, 6621),       -- Refuse: Scintillating Gem, 1 per turn-in
  (900233, 1, 1, 44470),      -- Refuse: Corrupted Essence (Dark Isle), 10 per turn-in
  (900233, 1, 1, 44469),      -- Refuse: Lesser Corrupted Essence (Dark Isle), 15 per turn-in
  (900233, 1, 1, 31904);      -- Refuse: Gold Shallows Shredder Fin (Vissidal), 20 per turn-in
-- 234 (Chris, 2026-12-02): Dark Isle is reached THROUGH flagged Vissidal, so it is the rarer access; both essences are
-- Corrupted 10; Lesser (level-185 mobs, vs 195-200 for the full one) 15. Fins 20. Trophies are banked one at a time (PropertyInt 9102-9104, binary).

INSERT INTO ace_world.weenie_properties_emote_action (emote_Id, `order`, type, delay, extent, message)
  SELECT id, 0, 10, 0, 1, 'A Scintillating Gem holds more than shadow. Bring me one once you have passed level 150 and I will bind what is in it to you, for good. The first ten change you the most; every one after still counts.'
    FROM ace_world.weenie_properties_emote WHERE object_Id = 900233 AND category = 7;
INSERT INTO ace_world.weenie_properties_emote_action (emote_Id, `order`, type, delay, extent, message)
  SELECT id, 1, 10, 1, 1, 'I will also take what the Dark Isle and Vissidal leave behind. Bring them as you find them and I will keep count: ten Corrupted Essences, fifteen Lesser Corrupted Essences, or twenty Gold Shallows Shredder Fins count as one gem.'
    FROM ace_world.weenie_properties_emote WHERE object_Id = 900233 AND category = 7;

INSERT INTO ace_world.weenie_properties_emote_action (emote_Id, `order`, type, delay, extent, stat, weenie_Class_Id, stack_Size)
  SELECT id, 0, 54, 0, 1, 9101, weenie_Class_Id,
         CASE weenie_Class_Id WHEN 6621 THEN 1 WHEN 44470 THEN 10 WHEN 44469 THEN 15 WHEN 31904 THEN 20 END
    FROM ace_world.weenie_properties_emote WHERE object_Id = 900233 AND category = 1;

-- the spawn
DELETE FROM ace_world.landblock_instance WHERE guid = 0x7C6A907C;

INSERT INTO ace_world.landblock_instance
  (guid, weenie_Class_Id, obj_Cell_Id, origin_X, origin_Y, origin_Z, angles_W, angles_X, angles_Y, angles_Z, is_Link_Child)
VALUES
  (0x7C6A907C, 900233, 0xC6A9001C, 76.073524, 93.859978, 42.005001, 0.176661, 0, 0, -0.984272, 0);
