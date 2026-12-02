-- Shadowgain 233: MOTD and login popup for the end-game content update. Shard config (not world), so this is applied once per
-- server with resyncproperties after it, not from the content folder. Real newlines, as the stored values use. ASCII only
-- (the 1999 client renders CP1252).
UPDATE ace_shard.config_properties_string SET value = 'Welcome to Shadowgain - power is earned, not bought. Every skill and attribute rises only through use.
Connect to our Discord chat: type @link in game. Join: discord.gg/BmFZs6N97J
Level 150+: Sereth Duskmantle in Arwic turns Scintillating Gems into permanently faster gains.' WHERE `key` = 'server_motd';
UPDATE ace_shard.config_properties_string SET value = 'Welcome to Shadowgain, where you do not buy power - you earn it, one action at a time. Every skill is already trained, and every skill and attribute rises only through use. You start weak. That is the point.

Past level 150 it opens up. Scintillating Gems turned in to Sereth Duskmantle in Arwic permanently speed your gains, the end-game hunting grounds pay more the deeper you push, and Enlightenment is worth chasing.' WHERE `key` = 'popup_motd';
SELECT `key`, ROW_COUNT() FROM ace_shard.config_properties_string WHERE `key` IN ('server_motd','popup_motd');
