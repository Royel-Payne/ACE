-- Shadowgain 233: stipends on a banked 3-day clock (Monroe), and a Sparkling Gem at the stipend vendor (Marid).
-- MARKER: SELECT (SELECT COUNT(*) FROM ace_world.weenie_properties_bool WHERE object_Id=46424 AND type=9106 AND value=1)>0 AND (SELECT COUNT(*) FROM ace_world.weenie_properties_create_list WHERE object_Id=46425 AND destination_Type=4 AND weenie_Class_Id=6622)>0 AND (SELECT COUNT(*) FROM ace_world.weenie_properties_int WHERE object_Id=6622 AND type=19 AND value=2)>0;
--
-- MONROE (46424, Stipend Officer, Arwic). PropertyBool 9106 ShadowgainStipendOfficer marks him so Creature.ActOnUse
-- hands his use to Player.HandleStipendClaim: one stipend per stipend_interval_seconds (3 days), missed pickups banked
-- up to stipend_bank_max (4). His retail emotes stay in place and still run for a first-ever visit and whenever
-- stipend_banking_enabled is off, so this file alone changes nothing until the dial is on.
--
-- MARID (46425, Stipend Vendor). Sells for AlternateCurrency = Stipend (DID 57 = 46423), charging each item's Value
-- (int 19) in stipends, as The Fence does in MMD (006). The Sparkling Gem (6622) goes on his shelf at 2 stipends with
-- infinite stock. Two Sparkling Gems combine into the Scintillating Gem that Sereth Duskmantle turns into 233's boost,
-- so this is the slow, steady route to the boost (Chris, 2026-12-01: "gives stipends a continued use").
-- Its Value was 0, and it cannot be sold (bool 69 false), so raising it to 2 changes nothing else.
--
-- Rides the content folder (re-applied on every startup). Idempotent.

DELETE FROM ace_world.weenie_properties_bool WHERE object_Id = 46424 AND type = 9106;
INSERT INTO ace_world.weenie_properties_bool (object_Id, type, value) VALUES (46424, 9106, 1);

DELETE FROM ace_world.weenie_properties_create_list
 WHERE object_Id = 46425 AND destination_Type = 4 AND weenie_Class_Id = 6622;
INSERT INTO ace_world.weenie_properties_create_list
  (object_Id, destination_Type, weenie_Class_Id, stack_Size, palette, shade, try_To_Bond)
VALUES (46425, 4, 6622, -1, 0, 0, 0);

UPDATE ace_world.weenie_properties_int SET value = 2 WHERE object_Id = 6622 AND type = 19;
