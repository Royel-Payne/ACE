using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Timers;

using Microsoft.Extensions.Logging;

using ACE.Common.Logging;
using ACE.Database;

namespace ACE.Server.Managers
{
    public static class PropertyManager
    {
        private static readonly ILogger log = LogManager.GetLogger(System.Reflection.MethodBase.GetCurrentMethod().DeclaringType);

        // caching internally to the server
        private static readonly ConcurrentDictionary<string, ConfigurationEntry<bool>> CachedBooleanSettings = new ConcurrentDictionary<string, ConfigurationEntry<bool>>();
        private static readonly ConcurrentDictionary<string, ConfigurationEntry<long>> CachedLongSettings = new ConcurrentDictionary<string, ConfigurationEntry<long>>();
        private static readonly ConcurrentDictionary<string, ConfigurationEntry<double>> CachedDoubleSettings = new ConcurrentDictionary<string, ConfigurationEntry<double>>();
        private static readonly ConcurrentDictionary<string, ConfigurationEntry<string>> CachedStringSettings = new ConcurrentDictionary<string, ConfigurationEntry<string>>();

        private static Timer _workerThread;

        /// <summary>
        /// Initializes the PropertyManager.
        /// Run this only once per server instance.
        /// </summary>
        /// <param name="loadDefaultValues">Should we use the DefaultPropertyManager to load the default properties for keys?</param>
        public static void Initialize(bool loadDefaultValues = true)
        {
            if (loadDefaultValues)
                DefaultPropertyManager.LoadDefaultProperties();

            LoadPropertiesFromDB();

            if (Program.IsRunningInContainer && !GetString("content_folder").Equals("/ace/Content"))
                ModifyString("content_folder", "/ace/Content");

            _workerThread = new Timer(300000);
            _workerThread.Elapsed += DoWork;
            _workerThread.AutoReset = true;
            _workerThread.Start();
        }


        /// <summary>
        /// Loads the variables from the database directly into the cache.
        /// </summary>
        private static void LoadPropertiesFromDB()
        {
            foreach (var i in DatabaseManager.ShardConfig.GetAllBools())
                CachedBooleanSettings[i.Key] = new ConfigurationEntry<bool>(false, i.Value, i.Description);

            foreach (var i in DatabaseManager.ShardConfig.GetAllLongs())
                CachedLongSettings[i.Key] = new ConfigurationEntry<long>(false, i.Value, i.Description);

            foreach (var i in DatabaseManager.ShardConfig.GetAllDoubles())
                CachedDoubleSettings[i.Key] = new ConfigurationEntry<double>(false, i.Value, i.Description);

            foreach (var i in DatabaseManager.ShardConfig.GetAllStrings())
                CachedStringSettings[i.Key] = new ConfigurationEntry<string>(false, i.Value, i.Description);
        }

        /// <summary>
        /// Resyncs the variables with the database manually.
        /// Disables the timer so that the elapsed event cannot run during the update operation.
        /// </summary>
        public static void ResyncVariables()
        {
            _workerThread.Stop();

            DoWork(null, null);

            _workerThread.Start();
        }

        /// <summary>
        /// Stops updating the cached store from the database.
        /// </summary>
        public static void StopUpdating()
        {
            if (_workerThread != null)
                _workerThread.Stop();
        }


        /// <summary>
        /// Retrieves a boolean property from the cache or database
        /// </summary>
        /// <param name="key">The string key for the property</param>
        /// <param name="fallback">The value to return if the property cannot be found.</param>
        /// <param name="cacheFallback">Whether or not the fallback property should be cached.</param>
        /// <returns>A boolean value representing the property</returns>
        public static Property<bool> GetBool(string key, bool fallback = false, bool cacheFallback = true)
        {
            // first, check the cache. If the key exists in the cache, grab it regardless of its modified value
            // then, check the database. if the key exists in the database, grab it and cache it
            // finally, set it to a default of false.
            if (CachedBooleanSettings.ContainsKey(key))
                return new Property<bool>(CachedBooleanSettings[key].Item, CachedBooleanSettings[key].Description);

            var dbValue = DatabaseManager.ShardConfig.GetBool(key);

            bool useFallback = dbValue?.Value == null;

            var value = dbValue?.Value ?? fallback;

            if (!useFallback || cacheFallback)
                CachedBooleanSettings[key] = new ConfigurationEntry<bool>(useFallback, value, dbValue?.Description);

            return new Property<bool>(value, dbValue?.Description);
        }

        /// <summary>
        /// Modifies a boolean value in the cache and marks it for being synced on the next cycle.
        /// </summary>
        /// <param name="key">The string key for the property</param>
        /// <param name="newVal">The value to replace the old value with</param>
        /// <returns>true if the property was modified, false if no property exists with the given key</returns>
        public static bool ModifyBool(string key, bool newVal)
        {
            if (!DefaultPropertyManager.DefaultBooleanProperties.ContainsKey(key))
                return false;

            if (CachedBooleanSettings.ContainsKey(key))
                CachedBooleanSettings[key].Modify(newVal);
            else
                CachedBooleanSettings[key] = new ConfigurationEntry<bool>(true, newVal, DefaultPropertyManager.DefaultBooleanProperties[key].Description);

            return true;
        }

        public static void ModifyBoolDescription(string key, string description)
        {
            if (CachedBooleanSettings.ContainsKey(key))
                CachedBooleanSettings[key].ModifyDescription(description);
            else
                log.LogWarning("Attempted to modify {Key} which did not exist in the BOOL cache.", key);
        }

        /// <summary>
        /// Retreives an integer property from the cache or database
        /// </summary>
        /// <param name="key">The string key for the property</param>
        /// <param name="fallback">The value to return if the property cannot be found.</param>
        /// <param name="cacheFallback">Whether or not the fallback property should be cached</param>
        /// <returns>An integer value representing the property</returns>
        public static Property<long> GetLong(string key, long fallback = 0, bool cacheFallback = true)
        {
            if (CachedLongSettings.ContainsKey(key))
                return new Property<long>(CachedLongSettings[key].Item, CachedLongSettings[key].Description);

            var dbValue = DatabaseManager.ShardConfig.GetLong(key);

            bool useFallback = dbValue?.Value == null;

            var value = dbValue?.Value ?? fallback;

            if (!useFallback || cacheFallback)
                CachedLongSettings[key] = new ConfigurationEntry<long>(useFallback, value, dbValue?.Description);

            return new Property<long>(value, dbValue?.Description);
        }

        /// <summary>
        /// Modifies an integer value in the cache and marks it for being synced on the next cycle.
        /// </summary>
        /// <param name="key">The string key for the property</param>
        /// <param name="newVal">The value to replace the old value with</param>
        /// <returns>true if the property was modified, false if no property exists with the given key</returns>
        public static bool ModifyLong(string key, long newVal)
        {
            if (!DefaultPropertyManager.DefaultLongProperties.ContainsKey(key))
                return false;

            if (CachedLongSettings.ContainsKey(key))
                CachedLongSettings[key].Modify(newVal);
            else
                CachedLongSettings[key] = new ConfigurationEntry<long>(true, newVal, DefaultPropertyManager.DefaultLongProperties[key].Description);
            return true;
        }

        public static void ModifyLongDescription(string key, string description)
        {
            if (CachedLongSettings.ContainsKey(key))
                CachedLongSettings[key].ModifyDescription(description);
            else
                log.LogWarning("Attempted to modify {Key} which did not exist in the LONG cache.", key);
        }

        /// <summary>
        /// Retrieves a float property from the cache or database
        /// </summary>
        /// <param name="key">The string key for the property</param>
        /// <param name="fallback">The value to return if the property cannot be found.</param>
        /// <param name="cacheFallback">Whether or not the fallpack property should be cached</param>
        /// <returns>A float value representing the property</returns>
        public static Property<double> GetDouble(string key, double fallback = 0.0f, bool cacheFallback = true)
        {
            if (CachedDoubleSettings.ContainsKey(key))
                return new Property<double>(CachedDoubleSettings[key].Item, CachedDoubleSettings[key].Description);

            var dbValue = DatabaseManager.ShardConfig.GetDouble(key);

            bool useFallback = dbValue?.Value == null;

            var value = dbValue?.Value ?? fallback;

            if (!useFallback || cacheFallback)
                CachedDoubleSettings[key] = new ConfigurationEntry<double>(useFallback, value, dbValue?.Description);

            return new Property<double>(value, dbValue?.Description);
        }

        /// <summary>
        /// Modifies a float value in the cache and marks it for being synced on the next cycle.
        /// </summary>
        /// <param name="key">The string key for the property</param>
        /// <param name="newVal">The value to replace the old value with</param>
        public static bool ModifyDouble(string key, double newVal, bool init = false)
        {
            if (!DefaultPropertyManager.DefaultDoubleProperties.ContainsKey(key))
                return false;
            if (CachedDoubleSettings.ContainsKey(key))
                CachedDoubleSettings[key].Modify(newVal);
            else
                CachedDoubleSettings[key] = new ConfigurationEntry<double>(true, newVal, DefaultPropertyManager.DefaultDoubleProperties[key].Description);

            if (!init)
            {
                switch (key)
                {
                    case "cantrip_drop_rate":
                        Factories.Tables.CantripChance.ApplyNumCantripsMod();
                        break;
                    case "minor_cantrip_drop_rate":
                    case "major_cantrip_drop_rate":
                    case "epic_cantrip_drop_rate":
                    case "legendary_cantrip_drop_rate":
                        Factories.Tables.CantripChance.ApplyCantripLevelsMod();
                        break;
                }
            }
            return true;
        }

        public static void ModifyDoubleDescription(string key, string description)
        {
            if (CachedDoubleSettings.ContainsKey(key))
                CachedDoubleSettings[key].ModifyDescription(description);
            else
                log.LogWarning("Attempted to modify the description of {Key} which did not exist in the DOUBLE cache.", key);
        }

        /// <summary>
        /// Retreives a string property from the cache or database
        /// </summary>
        /// <param name="key">The string key for the property</param>
        /// <param name="fallback">The value to return if the property cannot be found.</param>
        /// <param name="cacheFallback">Whether or not the fallback value will be cached.</param>
        /// <returns>A string value representing the property</returns>
        public static Property<string> GetString(string key, string fallback = "", bool cacheFallback = true)
        {
            if (CachedStringSettings.ContainsKey(key))
                return new Property<string>(CachedStringSettings[key].Item, CachedStringSettings[key].Description);

            var dbValue = DatabaseManager.ShardConfig.GetString(key);

            bool useFallback = dbValue?.Value == null;

            var value = dbValue?.Value ?? fallback;

            if (!useFallback || cacheFallback)
                CachedStringSettings[key] = new ConfigurationEntry<string>(useFallback, value, dbValue?.Description);

            return new Property<string>(value, dbValue?.Description);
        }

        /// <summary>
        /// Modifies a string value in the cache and marks it for being synced on the next cycle
        /// </summary>
        /// <param name="key">The string key for the property</param>
        /// <param name="newVal">The value to replace the old value with</param>
        /// <returns>true if the property was modified, false if no property exists with the given key</returns>
        public static bool ModifyString(string key, string newVal)
        {
            if (!DefaultPropertyManager.DefaultStringProperties.ContainsKey(key))
                return false;

            if (CachedStringSettings.ContainsKey(key))
                CachedStringSettings[key].Modify(newVal);
            else
                CachedStringSettings[key] = new ConfigurationEntry<string>(true, newVal, DefaultPropertyManager.DefaultStringProperties[key].Description);
            return true;
        }

        public static void ModifyStringDescription(string key, string description)
        {
            if (CachedStringSettings.ContainsKey(key))
                CachedStringSettings[key].ModifyDescription(description);
            else
                log.LogWarning("Attempted to modify {Key} which did not exist in the STRING cache.", key);
        }


        /// <summary>
        /// Writes all of the updated boolean values from the cache into the database.
        /// </summary>
        private static void WriteBoolToDB()
        {
            foreach (var i in CachedBooleanSettings.Where(r => r.Value.Modified))
            {
                // this probably should be upsert. This does 2 queries per modified datapoint.
                // perhaps run a transaction to queue all the queries at once.
                if (DatabaseManager.ShardConfig.BoolExists(i.Key))
                    DatabaseManager.ShardConfig.SaveBool(new Database.Models.Shard.ConfigPropertiesBoolean { Key = i.Key, Value = i.Value.Item, Description = i.Value.Description });
                else
                    DatabaseManager.ShardConfig.AddBool(i.Key, i.Value.Item, i.Value.Description);
            }
        }

        /// <summary>
        /// Writes all of the updated integer values from the cache into the database.
        /// </summary>
        private static void WriteLongToDB()
        {
            foreach (var i in CachedLongSettings.Where(r => r.Value.Modified))
            {
                // todo: see boolean section for caveat in this approach
                if (DatabaseManager.ShardConfig.LongExists(i.Key))
                    DatabaseManager.ShardConfig.SaveLong(new Database.Models.Shard.ConfigPropertiesLong { Key = i.Key, Value = i.Value.Item, Description = i.Value.Description });
                else
                    DatabaseManager.ShardConfig.AddLong(i.Key, i.Value.Item, i.Value.Description);
            }
        }

        /// <summary>
        /// Writes all of the updated float values from the cache into the database.
        /// </summary>
        private static void WriteDoubleToDB()
        {
            foreach (var i in CachedDoubleSettings.Where(r => r.Value.Modified))
            {
                // todo: see boolean section for caveat in this approach
                if (DatabaseManager.ShardConfig.DoubleExists(i.Key))
                    DatabaseManager.ShardConfig.SaveDouble(new Database.Models.Shard.ConfigPropertiesDouble { Key = i.Key, Value = i.Value.Item, Description = i.Value.Description });
                else
                    DatabaseManager.ShardConfig.AddDouble(i.Key, i.Value.Item, i.Value.Description);
            }
        }

        /// <summary>
        /// Writes all of the updated string values from the cache into the database.
        /// </summary>
        private static void WriteStringToDB()
        {
            foreach (var i in CachedStringSettings.Where(r => r.Value.Modified))
            {
                // todo: see boolean section for caveat in this approach
                if (DatabaseManager.ShardConfig.StringExists(i.Key))
                    DatabaseManager.ShardConfig.SaveString(new Database.Models.Shard.ConfigPropertiesString { Key = i.Key, Value = i.Value.Item, Description = i.Value.Description });
                else
                    DatabaseManager.ShardConfig.AddString(i.Key, i.Value.Item, i.Value.Description);
            }
        }

        private static void DoWork(Object source, ElapsedEventArgs e)
        {
            var startTime = DateTime.UtcNow;

            // first, check for variables updated on the server-side. Write those to the DB.
            // then, compare variables to DB and update from DB as necessary. (needs to minimize r/w)

            WriteBoolToDB();
            WriteLongToDB();
            WriteDoubleToDB();
            WriteStringToDB();

            // next, we need to fetch all of the variables from the DB and compare them quickly.
            LoadPropertiesFromDB();

            log.LogDebug("PropertyManager DoWork took {TotalMilliseconds:N0} ms", (DateTime.UtcNow - startTime).TotalMilliseconds);
        }
        public static string ListProperties()
        {
            string props = "Boolean properties:\n";
            foreach (var item in DefaultPropertyManager.DefaultBooleanProperties)
                props += string.Format("\t{0}: {1} (current is {2}, default is {3})\n", item.Key, item.Value.Description, GetBool(item.Key).Item, item.Value.Item);

            props += "\nLong properties:\n";
            foreach (var item in DefaultPropertyManager.DefaultLongProperties)
                props += string.Format("\t{0}: {1} (current is {2}, default is {3})\n", item.Key, item.Value.Description, GetLong(item.Key).Item, item.Value.Item);

            props += "\nDouble properties:\n";
            foreach (var item in DefaultPropertyManager.DefaultDoubleProperties)
                props += string.Format("\t{0}: {1} (current is {2}, default is {3})\n", item.Key, item.Value.Description, GetDouble(item.Key).Item, item.Value.Item);

            props += "\nString properties:\n";
            foreach (var item in DefaultPropertyManager.DefaultStringProperties)
                props += string.Format("\t{0}: {1} (default is hidden)\n", item.Key, item.Value.Description);

            return props;
        }
    }

    public struct Property<T>
    {
        public Property(T item, string description) : this()
        {
            Item = item;
            Description = description;
        }

        public T Item { get; }
        public string Description { get; }
    }

    class ConfigurationEntry<T>
    {
        public bool Modified;
        public T Item;
        public string Description;

        public ConfigurationEntry(bool modified, T item)
        {
            Modified = modified;
            Item = item;
        }

        public ConfigurationEntry(bool modified, T item, string description)
        {
            Modified = modified;
            Item = item;
            Description = description;
        }

        public void Modify(T item)
        {
            Item = item;
            Modified = true;
        }

        public void ModifyDescription(string description)
        {
            Description = description;
            Modified = true;
        }

        public override string ToString()
        {
            return Item + " " + Modified;
        }
    }

    public static class DefaultPropertyManager
    {
        private static ReadOnlyDictionary<A,V> DictOf<A, V>()
        {
            return new ReadOnlyDictionary<A, V>(new Dictionary<A, V>());
        }

        private static ReadOnlyDictionary<A, V> DictOf<A, V>(params (A, V)[] pairs)
        {
            return new ReadOnlyDictionary<A, V>(pairs.ToDictionary
            (
                tup => tup.Item1,
                tup => tup.Item2
            ));
        }

        public static void LoadDefaultProperties()
        {
            // Place any default properties to load in here

            //bool
            foreach (var item in DefaultBooleanProperties)
                PropertyManager.ModifyBool(item.Key, item.Value.Item);

            //float
            foreach (var item in DefaultDoubleProperties)
                PropertyManager.ModifyDouble(item.Key, item.Value.Item, true);

            //int
            foreach (var item in DefaultLongProperties)
                PropertyManager.ModifyLong(item.Key, item.Value.Item);

            //string
            foreach (var item in DefaultStringProperties)
                PropertyManager.ModifyString(item.Key, item.Value.Item);
        }

        // ==================================================================================
        // To change these values for the server,
        // please use the /modifybool, /modifylong, /modifydouble, and /modifystring commands
        // ==================================================================================

        public static readonly ReadOnlyDictionary<string, Property<bool>> DefaultBooleanProperties =
            DictOf(
                ("account_login_boots_in_use", new Property<bool>(true, "if FALSE, oldest connection to account is not booted when new connection occurs")),
                ("advanced_combat_pets", new Property<bool>(false, "(non-retail function) If enabled, Combat Pets can cast spells")),
                ("advocate_fane_auto_bestow", new Property<bool>(false, "If enabled, Advocate Fane will automatically bestow new advocates to advocate_fane_auto_bestow_level")),
                ("aetheria_heal_color", new Property<bool>(false, "If enabled, changes the aetheria healing over time messages from the default retail red color to green")),
                ("allow_combat_mode_crafting", new Property<bool>(false, "If enabled, allows players to do crafting (recipes) from all stances. Forces players to NonCombat first, then continues to recipe action.")),
                ("allow_door_hold", new Property<bool>(true, "enables retail behavior where standing on a door while it is closing keeps the door as ethereal until it is free from collisions, effectively holding the door open for other players")),
                ("allow_fast_chug", new Property<bool>(true, "enables retail behavior where a player can consume food and drink faster than normal by breaking animation")),
                ("allow_highres_dat", new Property<bool>(false, "enables client to use highres dat for graphics")),
                ("allow_jump_loot", new Property<bool>(true, "enables retail behavior where a player can quickly loot items while jumping, bypassing the 'crouch down' animation")),
                ("allow_negative_dispel_resist", new Property<bool>(true, "enables retail behavior where #-# negative dispels can be resisted")),
                ("allow_negative_rating_curve", new Property<bool>(true, "enables retail behavior where negative DRR from void dots didn't switch to the reverse rating formula, resulting in a possibly unintended curve that quickly ramps up as -rating goes down, eventually approaching infinity / divide by 0 for -100 rating. less than -100 rating would produce negative numbers.")),
                ("allow_pkl_bump", new Property<bool>(true, "enables retail behavior where /pkl checks for entry collisions, bumping the player position over if standing on another PKLite. This effectively enables /pkl door skipping from retail")),
                ("allow_summoning_killtask_multicredit", new Property<bool>(true, "enables retail behavior where a summoner can get multiple killtask credits from a monster")),
                ("assess_creature_mod", new Property<bool>(false, "(non-retail function) If enabled, re-enables former skill formula, when assess creature skill is not trained or spec'ed")),
                ("attribute_augmentation_safety_cap", new Property<bool>(true, "if TRUE players are not able to use attribute augmentations if the innate value of the target attribute is >= 96. All normal restrictions to these augmentations still apply.")),
                ("chat_disable_general", new Property<bool>(false, "disable general global chat channel")),
                ("chat_disable_lfg", new Property<bool>(false, "disable lfg global chat channel")),
                ("chat_disable_olthoi", new Property<bool>(false, "disable olthoi global chat channel")),
                ("chat_disable_roleplay", new Property<bool>(false, "disable roleplay global chat channel")),
                ("chat_disable_trade", new Property<bool>(false, "disable trade global chat channel")),
                ("chat_echo_only", new Property<bool>(false, "global chat returns to sender only")),
                ("chat_echo_reject", new Property<bool>(false, "global chat returns to sender on reject")),
                ("chat_inform_reject", new Property<bool>(true, "global chat informs sender on reason for reject")),
                ("chat_log_abuse", new Property<bool>(false, "log abuse chat")),
                ("chat_log_admin", new Property<bool>(false, "log admin chat")),
                ("chat_log_advocate", new Property<bool>(false, "log advocate chat")),
                ("chat_log_allegiance", new Property<bool>(false, "log allegiance chat")),
                ("chat_log_audit", new Property<bool>(true, "log audit chat")),
                ("chat_log_debug", new Property<bool>(false, "log debug chat")),
                ("chat_log_fellow", new Property<bool>(false, "log fellow chat")),
                ("chat_log_general", new Property<bool>(false, "log general chat")),
                ("chat_log_global", new Property<bool>(false, "log global broadcasts")),
                ("chat_log_help", new Property<bool>(false, "log help chat")),
                ("chat_log_lfg", new Property<bool>(false, "log LFG chat")),
                ("chat_log_olthoi", new Property<bool>(false, "log olthoi chat")),
                ("chat_log_qa", new Property<bool>(false, "log QA chat")),
                ("chat_log_roleplay", new Property<bool>(false, "log roleplay chat")),
                ("chat_log_sentinel", new Property<bool>(false, "log sentinel chat")),
                ("chat_log_society", new Property<bool>(false, "log society chat")),
                ("chat_log_trade", new Property<bool>(false, "log trade chat")),
                ("chat_log_townchans", new Property<bool>(false, "log advocate town chat")),
                ("chat_requires_account_15days", new Property<bool>(false, "global chat privileges requires accounts to be 15 days or older")),
                ("chess_enabled", new Property<bool>(true, "if FALSE then chess will be disabled")),
                ("use_cloak_proc_custom_scale", new Property<bool>(false, "If TRUE, the calculation for cloak procs will be based upon the values set by the server oeprator.")),
                ("client_movement_formula", new Property<bool>(false, "If enabled, server uses DoMotion/StopMotion self-client movement methods instead of apply_raw_movement")),
                ("container_opener_name", new Property<bool>(false, "If enabled, when a player tries to open a container that is already in use by someone else, replaces 'someone else' in the message with the actual name of the player")),
                ("corpse_decay_tick_logging", new Property<bool>(false, "If ENABLED then player corpse ticks will be logged")),
                ("corpse_destroy_pyreals", new Property<bool>(true, "If FALSE then pyreals will not be completely destroyed on player death")),
                ("craft_exact_msg", new Property<bool>(false, "If TRUE, and player has crafting chance of success dialog enabled, shows them an additional message in their chat window with exact %")),
                ("creature_name_check", new Property<bool>(true, "if enabled, creature names in world database restricts player names during character creation")),
                ("creatures_drop_createlist_wield", new Property<bool>(false, "If FALSE then Wielded items in CreateList will not drop. Retail defaulted to TRUE but there are currently data errors")),
                ("fastbuff", new Property<bool>(true, "If TRUE, enables the fast buffing trick from retail.")),
                ("fellow_busy_no_recruit", new Property<bool>(true, "if FALSE, fellows can be recruited while they are busy, different from retail")),
                ("fellow_kt_killer", new Property<bool>(true, "if FALSE, fellowship kill tasks will share with the fellowship, even if the killer doesn't have the quest")),
                ("fellow_kt_landblock", new Property<bool>(false, "if TRUE, fellowship kill tasks will share with landblock range (192 distance radius, or entire dungeon)")),
                ("fellow_quest_bonus", new Property<bool>(false, "if TRUE, applies EvenShare formula to fellowship quest reward XP (300% max bonus, defaults to false in retail)")),
                ("fix_chest_missing_inventory_window", new Property<bool>(false, "Very non-standard fix. This fixes an acclient bug where unlocking a chest, and then quickly opening it before the client has received the Locked=false update from server can result in the chest opening, but with the chest inventory window not displaying. Bug has a higher chance of appearing with more network latency.")),
                ("gateway_ties_summonable", new Property<bool>(true, "if disabled, players cannot summon ties from gateways. defaults to enabled, as in retail")),
                ("gearknight_core_plating", new Property<bool>(true, "if disabled, Gear Knight players are not required to use core plating devices for armor and clothing. defaults to enabled, as in retail")),
                ("house_15day_account", new Property<bool>(true, "if disabled, houses can be purchased with accounts created less than 15 days old")),
                ("house_30day_cooldown", new Property<bool>(true, "if disabled, houses can be purchased without waiting 30 days between each purchase")),
                ("house_hook_limit", new Property<bool>(true, "if disabled, house hook limits are ignored")),
                ("house_hookgroup_limit", new Property<bool>(true, "if disabled, house hook group limits are ignored")),
                ("house_per_char", new Property<bool>(false, "if TRUE, allows 1 house per char instead of 1 house per account")),
                ("house_purchase_free", new Property<bool>(false, "(Shadowgain 224) If TRUE, houses cost nothing to buy: SlumLord.GetBuyItems returns an empty list, the single funnel every consumer goes through (purchase panel, VerifyPurchase, item consumption, HouseData), so the client's offer is ignored and nothing is consumed. Every check in the buy path degrades to a vacuous pass on an empty list - verified, there is no minimum-cost assertion. Chosen over stripping HouseBuy create-list rows from the world DB, which NREs on a zero-row slumlord and is silently reverted by world-DB updates. Does not touch the other buy gates (per-account limit, MinLevel, mansion dials, 30-day cooldown). Defaults FALSE so shipping changes nothing until set")),
                ("house_purchase_requirements", new Property<bool>(true, "if disabled, requirements to purchase/rent house are not checked")),
                ("mansion_requires_monarch", new Property<bool>(true, "(Shadowgain 182) Whether buying a mansion still requires being the monarch of an allegiance. Stock ACE enforces this unconditionally with no dial, and on a low-population server it is not a difficulty gate but an impossibility - a solo player has no allegiance at all, so they fail before rank is even considered. Pairs with mansion_min_rank: both mansion gates are allegiance-shaped and both must be off for a small server to sell a mansion. Affects the 8 mansion slumlords only; cottages, villas and apartments carry no allegiance requirement. Deliberately separate from house_purchase_requirements, which despite its description is never consulted at purchase time and would also drop the level-50 check. Defaults TRUE so shipping changes nothing until set")),
                ("house_rent_enabled", new Property<bool>(true, "If FALSE then rent is not required")),
                ("iou_trades", new Property<bool>(false, "(non-retail function) If enabled, IOUs can be traded for objects that are missing in DB but added/restored later on")),
                ("item_dispel", new Property<bool>(false, "if enabled, allows players to dispel items. defaults to end of retail, where item dispels could only target creatures")),
                ("lifestone_broadcast_death", new Property<bool>(true, "if true, player deaths are additionally broadcast to other players standing near the destination lifestone")),
                ("loot_quality_mod", new Property<bool>(true, "if FALSE then the loot quality modifier of a Death Treasure profile does not affect loot generation")),
                ("npc_hairstyle_fullrange", new Property<bool>(false, "if TRUE, allows generated creatures to use full range of hairstyles. Retail only allowed first nine (0-8) out of 51")),
                ("offline_xp_passup_limit", new Property<bool>(true, "if FALSE, allows unlimited xp to passup to offline characters in allegiances")),
                ("olthoi_play_disabled", new Property<bool>(false, "if false, allows players to create and play as olthoi characters")),
                ("override_encounter_spawn_rates", new Property<bool>(false, "if enabled, landblock encounter spawns are overidden by double properties below.")),
                ("permit_corpse_all", new Property<bool>(false, "If TRUE, /permit grants permittees access to all corpses of the permitter. Defaults to FALSE as per retail, where /permit only grants access to 1 locked corpse")),
                ("persist_movement", new Property<bool>(false, "If TRUE, persists autonomous movements such as turns and sidesteps through non-autonomous server actions. Retail didn't appear to do this, but some players may prefer this.")),
                ("pet_stow_replace", new Property<bool>(false, "pet stowing for different pet devices becomes a stow and replace. defaults to retail value of false")),
                ("player_config_command", new Property<bool>(false, "If enabled, players can use /config to change their settings via text commands")),
                ("player_receive_immediate_save", new Property<bool>(false, "if enabled, when the player receives items from an NPC, they will be saved immediately")),
                ("proficiency_debug_logging", new Property<bool>(false, "(Shadowgain) If enabled, Proficiency.OnSuccessUse logs every award AND every gate-blocked attempt: skill, difficulty vs lastDifficulty, which condition triggered, timeScale, pp granted, and rank/xp before-after. The only unambiguous measure of passive skill gain - the skill's ExperienceSpent field is also written by manual XP spending, so the DB alone cannot separate them")),
                ("pk_server", new Property<bool>(false, "set this to TRUE for darktide servers")),
                ("pk_server_safe_training_academy", new Property<bool>(false, "set this to TRUE to disable pk fighting in training academy and time to exit starter town safely")),
                ("pkl_server", new Property<bool>(false, "set this to TRUE for pink servers")),
                ("quest_info_enabled", new Property<bool>(false, "toggles the /myquests player command")),
                ("rares_real_time", new Property<bool>(true, "allow for second chance roll based on an rng seeded timestamp for a rare on rare eligible kills that do not generate a rare, rares_max_seconds_between defines maximum seconds before second chance kicks in")),
                ("rares_real_time_v2", new Property<bool>(false, "chances for a rare to be generated on rare eligible kills are modified by the last time one was found per each player, rares_max_days_between defines maximum days before guaranteed rare generation")),
                ("runrate_add_hooks", new Property<bool>(false, "if TRUE, adds some runrate hooks that were missing from retail (exhaustion done, raise skill/attribute")),
                ("reportbug_enabled", new Property<bool>(false, "toggles the /reportbug player command")),
                ("require_spell_comps", new Property<bool>(true, "if FALSE, spell components are no longer required to be in inventory to cast spells. defaults to enabled, as in retail")),
                ("attribute_debug_logging", new Property<bool>(false, "(Shadowgain) If enabled, Player.AwardAttributeUsageXP logs every attribute award: attribute, whether it was the secondary of an overlapping pair, difficulty vs current, ratio, multiplier, pp granted, and rank/xp before-after. The attribute equivalent of proficiency_debug_logging")),
                ("attribute_gain_usage_only", new Property<bool>(true, "(Shadowgain) If enabled, players cannot raise an attribute by spending pooled experience - attributes rise only through use. Levelling from kills is unaffected. Entry 003 left this open deliberately because attributes had no usage gain yet; 004 added it")),
                ("vital_ranks_follow_attributes", new Property<bool>(true, "(Shadowgain) If enabled, a vital's rank component is held at the same proportion of its rank ceiling as its governing attribute is of the attribute ceiling - so maxing Endurance maxes Health at the same moment. Required alongside vital_gain_usage_only: retail content difficulty assumes players raised BOTH the attribute and the vital, so removing purchasable vital ranks without this leaves characters permanently undertuned. Only ever raises ranks, never strips them")),
                ("vital_stamina_multi_source", new Property<bool>(true, "(Shadowgain) If enabled, Stamina ranks track the HIGHEST of Endurance, Strength or Coordination rather than Endurance alone. Retail keys stamina off Endurance, but under usage-based gain Endurance rises only from being HIT - so an evasive character would be starved of the resource their own attacking spends fastest. Disable for strict retail behaviour")),
                ("vital_gain_usage_only", new Property<bool>(true, "(Shadowgain) If enabled, players cannot raise Health/Stamina/Mana by spending pooled experience. Vital MaxValue = StartingValue + Ranks + attribute-derived component; Ranks are the XP-bought part. With skills and attributes both closed to XP, this was the last place pooled XP could buy power, and all of it would have funnelled here. Disabled, vitals grow purely from their governing attribute - Endurance for health/stamina, Self for mana - which rise by use")),
                ("skill_uncap_ranks", new Property<bool>(true, "(Shadowgain 005) If enabled, skill ranks continue PAST the top of the dat XP table instead of hard-stopping at table.Count-1, using a geometric continuation of the table's own final step. Required for 'effectively unlimited' progression. Skills only - attributes stay capped, since 004's vitals-follow-attributes math depends on the 190/196 ceilings")),
                ("attribute_overcap_allow", new Property<bool>(false, "(Shadowgain 005) DANGER, default OFF. If enabled, attributes may also climb past their table cap, scaled by attribute_overcap_multiplier. Off because 004 ties vital ranks to the attribute ceiling (190 attr / 196 vital) - uncapping attributes breaks that proportion and the balance built on it")),
                ("burden_capacity_floor_enabled", new Property<bool>(true, "(Shadowgain 009) If enabled, carry capacity has a Strength-independent floor (burden_capacity_floor). Upstream capacity is purely 150 x Strength, which stranded any character whose playstyle never raises Strength - a caster could become permanently unable to carry their own loot. Strength still governs everything above the floor")),
                ("burden_strength_gain", new Property<bool>(true, "(Shadowgain 009) If enabled, Strength rises while OVERburdened - carrying a normal load pays nothing. Difficulty is the overburden amount in units. Self-limiting: capacity grows with Strength, so a fixed load overburdens you less over time and pays less, and you must carry more to keep gaining. Being overburdened already costs 30% of Run/Jump/Melee Defense/Missile Defense, so it is a real trade")),
                ("endurance_from_exertion", new Property<bool>(true, "(Shadowgain 010) If enabled, Endurance also rises from stamina SPENT - swinging, evading, jumping, healing kits - not only from taking damage. Without it a high-defence build is trapped: never hit, so Endurance never grows, so Health stays low, so it can never safely fight anything that would hit it. Stamina spend is the one signal every active playstyle produces, evasive builds included")),
                ("specialty_gain_from_use", new Property<bool>(true, "(Shadowgain 007) If enabled, the combat specialty skills train from use: Recklessness and Sneak Attack when their damage modifier actually applies, Dirty Fighting when its proc roll succeeds, Deception on a landed sneak attack (it is what grants the front-facing sneak chance), and Dual Wield while fighting two-weapon. These fire constantly in play but previously trained nothing, because upstream only hooked the weapon and defense skills")),
                ("fellowship_gain_require_distinct_account", new Property<bool>(true, "(Shadowgain 204) THE ANTI-MULE GUARD. When true a fellow only counts toward the buff if their account differs from the earner's, so a fellowship of one player's own alts is worth exactly nothing. Chris runs mules, which is precisely why this defaults ON. Turn it off only to test the curve solo - never on LIVE")),
                ("fellowship_gain_enabled", new Property<bool>(false, "(Shadowgain 204) Master switch for the fellowship skill-gain buff. SHIPS OFF: with this false the multiplier is a hard 1.0 and behaviour is identical to before 204, so the build is a non-event until it is deliberately enabled. Exists because unifying levels killed the reason to fellowship at all - kill XP no longer drives level, and the old fellowship point was SHARING kill XP. This restores an incentive to group WITHOUT sharing: it multiplies your own award, it never pools or transfers, so nobody levels off someone else's practice (the failure 193 Bug 6 and 201 both exist to prevent)")),
                ("monster_sticky_position_sync", new Property<bool>(false, "(Shadowgain 234) Retail's position updates for a melee attacker stuck (sticky) to its target: an ORDINARY position with every sticky attack (acre collision.md 3.15.9 (g): 93 of 93 in the retail corpus). OFF = stock ACE: one position per approach, sent as a teleport (the client placement-teleports the creature), then none while it is stuck - in packed rings the client's creatures go inert between ACE's 1.2-2.1 s sticky re-arms (client timeout 1.0 s) and their leash is never re-anchored, so they drift from the server: no room to swing, or out of reach. Takes effect on the next swing; no restart. SHIPS OFF.")),
                ("area_award_enabled", new Property<bool>(false, "(Shadowgain 233) Master switch for the end-game hunting ladder: skill, attribute and kill-luminance gain are multiplied by the area_award_multipliers entry for the landblock the player stands in. OFF = 1.0 everywhere. SHIPS OFF; on for TEST, LIVE turns it on at deploy Phase 6.")),
                ("stipend_banking_enabled", new Property<bool>(false, "(Shadowgain 233) Monroe the Stipend Officer (PropertyBool 9106 marker, worldDB 009) pays on stipend_interval_seconds instead of retail's 6 days, banks missed pickups up to stipend_bank_max, and drops retail's 4-per-27-days cap. A first-ever visit still runs his stock welcome and title. OFF = his stock emotes, exactly retail. SHIPS OFF; on for TEST, LIVE turns it on at deploy Phase 6.")),
                ("scint_boost_enabled", new Property<bool>(false, "(Shadowgain 233) Master switch for the Scintillating Gem gain boost. While on, each gem a character has turned in (PropertyInt 9101) adds to its skill, attribute and kill-luminance gain: the first scint_boost_major_count pay scint_boost_major_pct each, every later one pays scint_boost_tail_pct, without end. Additive with the trinket and Quick Learner (one multiplier, 1 + sum). OFF = the boost reads 0 everywhere and the turn-in count is kept, so flipping it back on restores every character's boost exactly. SHIPS OFF; on for TEST, and LIVE turns it on at deploy Phase 6.")),
                ("trinket_xp_bonus_applies_to_use", new Property<bool>(false, "(Shadowgain 211) If enabled, the trinket XP enchantments (Augmented Understanding I/II/III, SpellCategory.TrinketXPRaising, +2/4/6%) also multiply SKILL, ATTRIBUTE and CRAFTING-TURN-IN gain, not just the quest XP they already move. SHIPS OFF. The item was written as a kill-XP booster and 194 removed the thing it boosted - EarnXP returns at the top for XpType.Kill while kill_xp_grants_level is 0, before the bonus is ever read - so it silently stopped doing what its own description claims. This restores the item's intent on the lane that now matters rather than adding a new buff. Applied AT THE SOURCE (the award itself) and never in GrantUnifiedProgressXP: boosting the level side alone would break the 199/200 invariant that TotalExperience equals skill xp plus attribute xp, and sg-unify-levels recomputes and WRITES that total at every migration, which would erase the accumulated bonus and could drop levels. Tiers do NOT stack - GetXPBonus takes only the highest power level in the category, so I+II+III pays 6%, not 12%. Currently worth a flat 4% to the 39 characters carrying the free Pathwarden trinket; 6% needs a Major imbue on a loot trinket at 33% success")),
                ("armor_set_transfer_enabled", new Property<bool>(false, "(Shadowgain 209) EXPERIMENTAL, ships OFF. Enables moving an armour Attribute Set from a donor piece onto another piece of the SAME coverage, replacing the target set, via a Tailoring-style two-step: carving tool on the donor draws the set into an applicator, applicator onto the piece you keep. The Armor Tinkering check is on EXTRACTION ONLY and is destructive - fail it and the DONOR is gone with no applicator; application is then guaranteed so the piece you care about is never at risk. Fitted difficulty 224 / factor 0.019: 400 buffed = 96.6%, 350 = 91.6%, 300 = 80.9%, 250 = 62.1%, 200 = 38.8%, 150 = 19.7%, and it keeps climbing above 400 - 450 is 98.7%, 99% arrives near 475. Live Armor Tinkering bases measured 195-272, so players sit mid-curve with real risk. Set bonuses cap at 5 pieces, which is the intended power ceiling")),
                ("armor_set_transfer_t2_enabled", new Property<bool>(false, "(Shadowgain 213) EXPERIMENTAL, ships OFF. TIER 2 of the armour set transfer: moves a set onto armour of ANY coverage, not just the donor's own. A SECOND recipe alongside 209 rather than a loosening of it - separate tool weenie (900213), separate dial, and tier-2 applicators are marked with PropertyBool 9103 so 209's coverage guard stays exactly as it was. TWO gates, both against armor_set_transfer_t2_difficulty, both destructive: EXTRACTION is the raw skill wall (GetSkillChance(skill + LumAugSkilledCraft, difficulty), no divisor - at 650 that is ~0.7% without a rare buff and ~76%+ with one, so the wall itself demands the rare) and a failure destroys the DONOR; APPLY is the imbue roll (the same chance / 3, plus a flat 5 points per Charmed Smith - a 33/38% ceiling however high the skill climbs) and a failure destroys the TARGET armour and the applicator. Destructive by design; 209 was the mechanical guide, not the scope")),
                ("dualwield_offhand_credits_weapon_skill", new Property<bool>(true, "(Shadowgain 187) If enabled, an attack credits the XP to the weapon actually swung rather than to whichever of that weapon skill and Dual Wield is LOWER. GetCurrentWeaponSkill answers a different question - what do I roll against - and its dual-wield downgrade is correct retail behaviour for to-hit, damage and shield difficulty, all of which still use it and are unaffected by this dial. It was wrong only for the XP site. Measured on LIVE: Apex had 181 FinesseWeapons awards against 181 DualWield, exactly half his swings crediting a skill he was not training, while a two-hander banked every swing. Dual Wield still trains via the specialty hook on every dual-wield swing. Set false to restore the old behaviour without a restart")),
                ("unified_progression_enabled", new Property<bool>(true, "(Shadowgain 193) If enabled, skill AND attribute usage XP also grants TotalExperience, so character level is derived from use rather than from kills. 192 found level already comes from TotalExperience via CheckForLevelup, so this changes what FEEDS that total rather than re-pointing the derivation - the client XP bar, /xp, fellowship and Enlightenment all keep working. Granted via GrantXP (not EarnXP, which would re-apply xp_modifier and ProgressionSpeed on top of the award that already went through them), as XpType.Proficiency with ShareType.None, since use-based XP is personal and must not split to a fellowship or pass up an allegiance. Pair with xp_modifier = 0 to stop kills granting level directly; killing still advances you because killing IS skill use")),
                ("quest_xp_to_reserve_only", new Property<bool>(true, "(Shadowgain 193) If enabled, quest XP grants AvailableExperience ONLY and never TotalExperience, so quests buy augmentations rather than levels. Under unified progression level means accumulated USE, and high-tier quest XP is exactly how a character reached the cap quickly before - so letting quests feed level would reopen the gap 190 measured. No new property was needed for the reserve pool: AvailableExperience already IS retail unassigned XP, AugmentationDevice spends it directly, and the level-up message already describes it as spendable only on augmentation gems. Quest attribute trickle (quest_attribute_xp_enabled) is a separate dial and still runs first")),
                ("kill_xp_grants_level", new Property<bool>(false, "(Shadowgain 193) If DISABLED, kills grant no character XP at all - progression comes from use, and killing still advances you because killing IS skill use. Exists as its own dial because the first attempt suppressed kills by setting xp_modifier to 0, which also destroyed QUEST XP: quest rewards flow through the same EarnXP multiplier and were multiplied to zero before reaching the reserve-pool redirect, so turn-ins paid nothing. A global dial repurposed as a per-type switch hits every type that shares it. Set true to restore kill XP alongside unified progression, which would let level be earned two ways at once")),
                ("dualwield_specialty_attribute_gain_enabled", new Property<bool>(true, "(Shadowgain 187b) If enabled, the DualWield specialty award also trains its attributes. Exists to offset dualwield_offhand_credits_weapon_skill, which correctly moves off-hand credit to the weapon skill but thereby removes Coordination-PRIMARY income: DualWield is Coordination-primary while every weapon skill pays Coordination only as secondary. Without this, #2 is a large Strength/Quickness gain and a roughly 17 percent Coordination LOSS for dual-wielders - a new complaint from the players who reported the original bug. SCOPED TO DualWield ON PURPOSE: Recklessness, SneakAttack, DirtyFighting and Deception are deliberately NOT paid, because they ride on a swing whose weapon skill already awards attributes (proven on TEST: DualWield and HeavyWeapons award counts match exactly, same swing), so paying them would multiply rather than close a gap, and would hit every melee build. Scale with dualwield_specialty_attribute_weight")),
                ("progression_marker_enabled", new Property<bool>(true, "(Shadowgain 021) If enabled, a character that has NEVER taken the fast progression lane carries a name prefix (progression_marker_prefix - a dagger since 023, NOT the `*` this originally shipped with). Built like the admin `+` - the server rewrites the name before sending - so it shows in chat, radar and appraisal with no client modification. A name prefix rather than a title because titles live in the CLIENT's language dat: only the 872 strings already shipped there can ever be displayed, and none of them fit")),
                ("progression_lane_choice_enabled", new Property<bool>(true, "(Shadowgain 181) Whether players may ENTER the fast progression lane with /masochist off. Default true, so nothing changes until it is deliberately closed. Setting it false refuses the switch outright and stops /masochist and /paths advertising a door that is shut. Returning to the hard lane is ALWAYS allowed regardless, so a player who chose fast while it was open can never be stranded there by this dial flipping afterwards. Exists because the obvious alternative - setting progression_speed_fast equal to progression_speed_hard - is a trap rather than a switch: SetProgressionLane still trips ShadowgainForfeitedMarker, which is never cleared, so a player would permanently burn their mark and Honour Roll place in exchange for nothing")),
                ("quest_attribute_xp_enabled", new Property<bool>(true, "(Shadowgain 092) If enabled, completing a quest ALSO grants attribute progress, on top of the level XP it already pays. Skills stay use-only and are untouched. This exists because the redesign removed the thing quest XP bought, leaving questing a strictly worse way to play than farming. The grant is denominated in RANKS, not XP: quest payouts span 75 to 1.7 billion xp in ace_world, so any percentage of the reward would grant the modal quest zero and a top-tier quest around a hundred ranks. Solver only - fellowship shares arrive re-typed as XpType.Fellowship and never qualify")),
                ("quest_attribute_tier_scaling_enabled", new Property<bool>(false, "(Shadowgain 092) If enabled, bigger quests grant proportionally more attribute progress, by mapping the reward onto the seven order-of-magnitude payout bands present in ace_world and scaling across them by quest_attribute_tier_factor. OFF by default, in which case every turn-in grants the same base step regardless of size. Whatever this produces is still clamped by quest_attribute_max_ranks, which is not optional - that clamp is the single thing stopping a big-tier quest from reintroducing the windfall this design removed")),
                ("craft_quest_rank_xp_enabled", new Property<bool>(false, "(Shadowgain 174) If enabled, the crafting turn-in tasks grant skill progress denominated in RANKS instead of the flat xp written into the emote. Covers Alchemy, Cooking, Fletching, Lockpick and the four tinkering skills; Salvaging is deliberately excluded because its existing path already works. Exists because a flat award cannot track this curve at any size: a full clear of every task pays 195,000 xp per cycle against rank thresholds of 1.3M at r100, 54M at r150 and 346M at r175, so flat xp reaches about rank 125 in two months and then needs roughly 197 days for the next 25 ranks. Measured consequence on LIVE: of 22 level-50+ characters, not one has a single rank of Cooking. Ships OFF so it can be switched on and watched")),
                ("craft_quest_tier_scaling_enabled", new Property<bool>(false, "(Shadowgain 174) If enabled, a bigger crafting task grants proportionally more, across three bands spanning the real 5,000 to 100,000 task range, scaled by craft_quest_tier_factor. OFF by default on purpose: with it off every task pays the same step, which is what makes the LOW tiers enterable, and the 173 finding was that the bottom rung is the barrier rather than the top. Turn it on if the tier ladder needs to mean something again. Whatever it produces is still clamped by craft_quest_max_ranks")),
                ("lockpick_rank_xp_enabled", new Property<bool>(false, "(Shadowgain 176) If enabled, a successful lockpick may be paid in RANKS rather than the flat xp the proficiency formula produces - whichever is LARGER, so it is never a downgrade. Exists because Lockpick is the one usage skill whose difficulty input is fixed by world data rather than by the content the player chooses: the hardest lock in the game is 500, and 119 discards anything above Base x 3 anyway, so the award pins near 3,000 xp per pick while a rank climbs past 50,000,000. Measured 884,783 picks for rank 0 to 200 as it stands. The flat path still wins below about rank 100; this only takes over above the crossover where a fixed number stops tracking the curve. Ships OFF")),
                ("skill_credits_from_levels", new Property<bool>(true, "(Shadowgain 090) If enabled, every character's skill credits are rebuilt at creation and at enter-world from what they have earned: Total = the DAT's CharacterLevelSkillCreditList summed over levels 1..current, plus the three credit-granting quests; Available = that, minus the upgrade cost of every skill currently Specialized. Heritage credits (52, or 68 Olthoi) are EXCLUDED - they are considered consumed by all_skills_trained, which is what pays for every skill being Trained for free, so only level-earned credits fund specialization. This is what restores the credits existing characters earned while the economy was suppressed, and it is a recompute rather than a one-shot migration: it is idempotent, self-heals drift, and removes any credit refunded for untraining a skill that was never bought. Dormant unless all_skills_trained is on and disable_specialization is off")),
                ("all_skills_trained", new Property<bool>(true, "(Shadowgain 013) If enabled, every valid skill is forced to Trained on character creation and on enter-world, free of skill-credit cost. Proficiency.OnSuccessUse requires Trained, so an Untrained skill can never rise through use - which is the whole experiment. Ranks and XP are untouched, so this grants eligibility rather than progress")),
                ("disable_specialization", new Property<bool>(false, "(Shadowgain 013, DEFAULT REVERSED BY 090) A KILL SWITCH, off by default since the 090 release went live on 2026-08-11. Specialization is part of the intended end state: bought at a Temple with credits earned by levelling, never granted at creation. Turn this ON only to withdraw the feature - it stops SpecializeSkill at the single chokepoint creation, the Temple and Asheron's Castle all funnel through, and resumes demoting any specialization to Trained on enter-world. It also suppresses the level-up credit grant and re-enables the login credit wipe, so leaving it on strands the credit economy. Note it is not a rollback in either direction: turning it on demotes what players bought, and turning it back off does not restore it. The creation-time wipe is NOT governed by this - 090 decoupled it, so nobody starts specialized regardless")),
                ("attributes_start_at_ten", new Property<bool>(true, "(Shadowgain 013) If enabled, every attribute's StartingValue is reset to 10 on creation and enter-world, discarding the creation allocation - earned Ranks are never touched. Also switches attribute rank costs to the stretched curve so a start-10 attribute can reach attribute_max_value. In stock ACE the ceiling is StartingValue + 190 ranks, so a creation-maxed attribute tops out ~90 points above a dumped one and play can never close the gap; this makes all six reach the same number")),
                ("specialty_gain_from_pet_kills", new Property<bool>(true, "(Shadowgain 007) If enabled, Summoning trains from a combat pet's own share of a kill, weighted by how much damage the pet personally dealt - a summon parked out of the fight earns nothing. This is the primary Summoning path: device activation alone cannot bridge Summoning 50 (Mud Golem Essence, the only entry-tier device) to 220 (Sandstone Golem), with nothing in between and only a few charges per device")),
                ("weapon_xp_damage_mode", new Property<bool>(false, "(Shadowgain 219) If enabled, combat skill XP is paid per HIT in proportion to damage: the 195 strike-index factors are superseded and every landed hit - extra strikes and cleave included - pays (damage / target max health) x weapon_xp_kill_norm, criticals x (1 + weapon_xp_crit_bonus), overkill clamped to the health actually remaining. Spell projectiles pay by the same rule. Equal DPS pays equally per minute whatever the weapon speed (removes 193's fast-weapon bias), per-kill XP is bounded by the target's HP (gear speeds kills instead of inflating XP per kill, and the 189 pack-density cleave runaway cannot return), and Recklessness/SneakAttack/DirtyFighting/DualWield inherit the factor through their existing call sites. OFF = exactly the 193/195 per-attack behavior; this is the rollback switch")),
                ("safe_spell_comps", new Property<bool>(false, "if TRUE, disables spell component burning for everyone")),
                ("skill_gain_allow_pvp", new Property<bool>(false, "(Shadowgain 119) If enabled, actions against ANOTHER PLAYER train skills, attributes and combat specialties as normal. Default FALSE. Jkurs reported this one himself and asked for it to be patched - 'i would disable pkl gains btw. i duno why thats allowed lmao'. Player_Combat.OnDamageTarget and OnEvade called the award path with no check on who the other party was; attack difficulty is the TARGET's effective defence and evade difficulty is the ATTACKER's weapon skill, so two accounts could train each other. It compounded with the unbounded-difficulty bug (see skill_gain_difficulty_bound): a low-skill alt hitting a developed main was precisely the 100k-per-hit case, since a developed character has high defence. Behind a dial rather than hardcoded because PvP training is a legitimate design choice somebody might want later. Self-targeted actions are never blocked by this - self-buffs, self-heals and self-appraisal are ordinary play")),
                ("skill_gain_normalize_magic_difficulty", new Property<bool>(true, "(Shadowgain) If enabled, war-magic PROJECTILE skill gain uses the target's Magic Defense as its difficulty instead of Spell.PowerMod. PowerMod is Math.Max(Power,25) - spell-driven and identical for every low-level spell - which makes the difficulty-relative modifier inert for casters and freezes their progression. The non-projectile magic path already uses target Magic Defense")),
                ("mana_conversion_trains_self", new Property<bool>(true, "(Shadowgain 147) If enabled, Mana Conversion trains SELF as its primary attribute and Focus as secondary - swapping the dat formula, which is Focus primary + Self secondary. THE ONLY DELIBERATE DEPARTURE FROM THE DAT in the skill-to-attribute mapping. 019 routed Life Magic and Mana Conversion to Self because the dat makes Self the primary of no magic school at all, leaving it a 0.25-weight passenger on every cast; 022 then made the mapping data-driven and undid that, and 019's warning comment stayed in the file describing behaviour that no longer existed. Measured on LIVE 2026-08-15: Self averaged rank 104 to Focus's 121, weighted award units 35,816 against 81,603 - a 2.28x gap. Mana Conversion alone is 41% of all magic award events, so flipping just it moves the ratio to 0.81x; flipping Life Magic as well overshoots to 0.69x and makes Focus the new laggard. Disable to return to the pure dat formula")),
                ("magic_gain_requires_player_cast", new Property<bool>(true, "(Shadowgain 140) If enabled, magic skill and attribute usage gain is awarded ONLY for spells the PLAYER casts - never for spells an ITEM casts. Reported by Jkurs 2026-08-15: a cape with a War Ring proc raises War Magic, runed weapons raise Life Magic, purely by being worn and swung. On a use-only server that is passive skill farming with no action behind it. Gated on the existing IsWeaponSpell flag, which means a spell that lives on the item rather than in the player's spellbook - so ordinary casting while holding a wand is untouched. TWO separate paths carried this: SpellProjectile (procs that fire a bolt) and Player_Magic.CreatePlayerSpell (non-projectile item casts and equip auras). Mana Conversion is included because an item cast spends the ITEM's mana, not the player's")),
                ("skill_gain_normalize_shield_difficulty", new Property<bool>(true, "(Shadowgain) If enabled, Shield skill gain uses the ATTACKER's weapon skill as its difficulty instead of the defender's own Shield skill. Upstream passed the defender's own skill (marked '?' in its source), which yields a difficulty/skill ratio of exactly 1.0 - harmless under the old 15-minute gate, but a runaway once gain fires on every block, since the award then equals the whole current skill and grows with it")),
                ("skill_gain_usage_only", new Property<bool>(true, "(Shadowgain) If enabled, players cannot raise a skill's RANK by spending pooled experience - skills rise only through use. Training a NEW skill with a skill credit is unaffected and still works, as does levelling from kills; only the buy-ranks-with-XP shortcut is removed")),
                ("salvage_handle_overages", new Property<bool>(false, "in retail, if 2 salvage bags were combined beyond 100 structure, the overages would be lost")),
                ("show_ammo_buff", new Property<bool>(false, "shows active enchantments such as blood drinker on equipped missile ammo during appraisal")),
                ("show_aura_buff", new Property<bool>(false, "shows active aura enchantments on wielded items during appraisal")),
                ("show_dat_warning", new Property<bool>(false, "if TRUE, will alert player (dat_warning_msg) when client attempts to download from server and boot them from game, disabled by default")),
                ("show_dot_messages", new Property<bool>(false, "enabled, shows combat messages for DoT damage ticks. defaults to disabled, as in retail")),
                ("show_first_login_gift", new Property<bool>(false, "if TRUE, will show on first login that the player earned bonus item (Blackmoor's Favor and/or Asheron's Benediction), disabled by default because msg is kind of odd on an emulator")),
                ("show_mana_conv_bonus_0", new Property<bool>(true, "if disabled, only shows mana conversion bonus if not zero, during appraisal of casting items")),
                ("smite_uses_takedamage", new Property<bool>(false, "if enabled, smite applies damage via TakeDamage")),
                ("spellcast_recoil_queue", new Property<bool>(false, "if true, players can queue the next spell to cast during recoil animation")),
                ("spell_projectile_ethereal", new Property<bool>(false, "broadcasts all spell projectiles as ethereal to clients only, and manually send stop velocity on collision. can fix various issues with client missing target id.")),
                ("suicide_instant_death", new Property<bool>(false, "if enabled, @die command kills player instantly. defaults to disabled, as in retail")),
                ("taboo_table", new Property<bool>(true, "if enabled, taboo table restricts player names during character creation")),
                ("tailoring_intermediate_uieffects", new Property<bool>(false, "If true, tailoring intermediate icons retain the magical/elemental highlight of the original item")),
                ("trajectory_alt_solver", new Property<bool>(false, "use the alternate trajectory solver for missiles and spell projectiles")),
                ("universal_masteries", new Property<bool>(true, "if TRUE, matches end of retail masteries - players wielding almost any weapon get +5 DR, except if the weapon \"seems tough to master\". " +
                                                                 "if FALSE, players start with mastery of 1 melee and 1 ranged weapon type based on heritage, and can later re-select these 2 masteries")),
                ("unlimited_sequence_gaps", new Property<bool>(false, "upon startup, allows server to find all unused guids in a range instead of a set hard limit")),
                ("use_generator_rotation_offset", new Property<bool>(true, "enables or disables using the generator's current rotation when offseting relative positions")),
                ("use_portal_max_level_requirement", new Property<bool>(true, "disable this to ignore the max level restriction on portals")),
                ("use_turbine_chat", new Property<bool>(true, "enables or disables global chat channels (General, LFG, Roleplay, Trade, Olthoi, Society, Allegience)")),
                ("use_wield_requirements", new Property<bool>(true, "disable this to bypass wield requirements. mostly for dev debugging")),
                ("version_info_enabled", new Property<bool>(false, "toggles the /aceversion player command")),
                ("vendor_shop_uses_generator", new Property<bool>(false, "enables or disables vendors using generator system in addition to createlist to create artificial scarcity")),
                ("world_closed", new Property<bool>(false, "enable this to startup world as a closed to players world")),
                ("discord_relay_enabled", new Property<bool>(false, "(Shadowgain 031) If enabled, PUBLIC chat is written as JSON lines to /ace/Logs/chatrelay.jsonl for the Discord bot to tail and post. ALLOWLIST, not denylist: only General, Trade, LFG and Roleplay are ever emitted, so any channel type added later defaults to not relayed. Allegiance, Society, Olthoi, the private Channel-enum channels (fellow/patron/vassals/monarch/staff) and local say are never touched. The server never talks to Discord itself - it only writes the file. DEFAULT OFF: turn it on once the bot is actually running, otherwise the file just grows unread")),
                ("discord_bug_reports_enabled", new Property<bool>(true, "(Shadowgain 031) If enabled, players can file a bug with the in-game @bug command, which writes to /ace/Logs/sgevents.jsonl for the bot to post to #bugs. The report never appears in public chat. Independent of discord_relay_enabled so bug collection keeps working even with the chat relay switched off - the reports are still captured on disk when no bot is running")),
                ("audit_commands_enabled", new Property<bool>(true, "(Shadowgain 045) If enabled, every AUTHORISED privileged command (any command whose required access level is above Player) is written as a JSON line to /ace/Logs/sgaudit.jsonl, which the Discord bot mirrors into a read-only #audit channel. Dial changes additionally record before -> after. DEFAULTS ON: an audit trail that ships off is not a trail. NOT tunable from /sg-dial even though it is a Shadowgain dial - /sg-dial is Advocate, and anyone who can silence the audit that watches them makes it worthless. Change it from the server console or as Admin. Arguments to password-bearing commands are redacted before writing")),
                ("discord_inbound_enabled", new Property<bool>(false, "(Shadowgain 033) If enabled, VERIFIED Discord users can speak into General chat by typing in the relay channel (034 removed the /say command in favour of reading the channel directly). This is the only write path from outside the world, which is why it ships OFF and is turned on deliberately. GENERAL ONLY - never Trade, LFG, Roleplay, Allegiance, Society or Olthoi. The server validates every line rather than trusting the bot: the character must belong to the claimed account, a GAGGED character is silenced here (the bot cannot see gag state), and the rate limit and length cap are enforced server-side. Lines are marked with discord_inbound_prefix so nobody can mistake one for a player standing next to them"))
                );

        public static readonly ReadOnlyDictionary<string, Property<long>> DefaultLongProperties =
            DictOf(
                ("char_delete_time", new Property<long>(3600, "the amount of time in seconds a deleted character can be restored")),
                ("discord_relay_max_message", new Property<long>(400, "(Shadowgain 031) Maximum characters of a single relayed chat line before it is truncated with an ellipsis. Guards the Discord message limit and stops one pasted wall of text from dominating the channel. 0 disables truncation")),
                ("multibox_max_sessions_per_ip", new Property<long>(-1, "(Shadowgain 044) Maximum CONCURRENT sessions from one IP address for any IP without an entry in multibox_ip_overrides. -1 means unlimited. SHIPS AT -1 so deploying this changes nothing and no one can be locked out; arm it by setting 1 only AFTER the exemptions are in place. Replaces the startup-only Config.js MaximumAllowedSessionsPerIPAddress so the cap is live and DB-persistent. NOT settable from /sg-dial, which is Advocate - use the Admin-only /sg-multibox, since anyone who can raise their own session cap is not capped")),
                ("discord_bug_cooldown_seconds", new Property<long>(60, "(Shadowgain 031) Minimum seconds between @bug reports from the same character. Anti-spam: the funnel writes to a file a human reads, so an unthrottled command is an invitation to flood it. Applies per character, not per account")),
                ("discord_inbound_rate_seconds", new Property<long>(3, "(Shadowgain 033) Minimum seconds between Discord -> game lines from the same ACCOUNT. Per account rather than per character so alt-hopping cannot reset it. Enforced on the SERVER, not in the bot, because a rate limit the sender controls is not a rate limit. 0 disables throttling")),
                ("chat_requires_account_time_seconds", new Property<long>(0, "the amount of time in seconds an account is required to have existed for for global chat privileges")),
                ("chat_requires_player_age", new Property<long>(0, "the amount of time in seconds a player is required to have played for global chat privileges")),
                ("chat_requires_player_level", new Property<long>(0, "the level a player is required to have for global chat privileges")),
                ("corpse_spam_limit", new Property<long>(15, "the number of corpses a player is allowed to leave on a landblock at one time")),
                ("default_subscription_level", new Property<long>(1, "retail defaults to 1, 1 = standard subscription (same as 2 and 3), 4 grants ToD pre-order bonus item Asheron's Benediction")),
                ("fellowship_even_share_level", new Property<long>(50, "level when fellowship XP sharing is no longer restricted")),
                ("mansion_min_rank", new Property<long>(6, "overrides the default allegiance rank required to own a mansion")),
                ("max_chars_per_account", new Property<long>(11, "retail defaults to 11, client supports up to 20")),
                ("pk_timer", new Property<long>(20, "the number of seconds where a player cannot perform certain actions (ie. teleporting) after becoming involved in a PK battle")),
                ("activity_log_interval_seconds", new Property<long>(0, "(Shadowgain 235) Every N seconds, append a pulse to /ace/Logs/sgactivity-YYYY-MM.jsonl: each online player's level, total XP, landblock and fellowship, plus per-landblock kills and credited XP (own kill / fellowship / quest / other) since the last pulse. Staff-only presence data, never published. Feeds the ladder/balance pass. 0 = off. Chris, 2026-12-03: build it, hold it for the next balance pass; 300 on TEST.")),
                ("shutdown_pacify_seconds", new Property<long>(0, "(Shadowgain 234) In the last N seconds of a server shutdown countdown, monsters stop fighting players and their combat pets: they drop them as targets, are not woken by them, and stand down; one broadcast marks the moment. Protects unattended (VTank) characters from being beaten on through the countdown tail and the log-off, during which ACE cuts a logging-out player's defense to 0.8. A cancelled shutdown ends it at once. 0 = off (stock ACE). Chris, 2026-12-02: 3-5 minutes; 240 on TEST.")),
                ("player_save_interval", new Property<long>(300, "the number of seconds between automatic player saves")),
                ("rares_max_days_between", new Property<long>(45, "for rares_real_time_v2: the maximum number of days a player can go before a rare is generated on rare eligible creature kills")),
                ("rares_max_seconds_between", new Property<long>(5256000, "for rares_real_time: the maximum number of seconds a player can go before a second chance at a rare is allowed on rare eligible creature kills that did not generate a rare")),
                ("attribute_gain_min_award", new Property<long>(1, "(Shadowgain) Minimum attribute XP granted by a single qualifying action, after the difficulty modifier. Keeps every action worth something even against trivial opposition")),
                ("attribute_max_value", new Property<long>(290, "(Shadowgain 013) The shared ceiling every attribute can reach through use, once attributes_start_at_ten is on. 290 is retail's true max (100 creation + 190 ranks), pinned from the dat AttributeXpList rather than guessed. Since every attribute now starts at 10, this implies 280 earnable ranks against a table defining only 190 - so the cost curve is STRETCHED across the wider range rather than extended past its end. Extending was impossible, not merely undesirable: the table's final step (308,765,680) exceeds the entire remaining uint headroom above its 4,019,438,644 total (275,528,651), so continuing at table pace buys zero further ranks. Stretching keeps the total cost of a maxed attribute exactly what retail charges, and keeps cost per rank monotonic")),
                ("burden_capacity_floor", new Property<long>(3000, "(Shadowgain 009) Strength-independent carry capacity ADDED to the usual 150 x Strength, when burden_capacity_floor_enabled is on. Additive rather than a minimum on purpose: a max()-style floor would make Strength 10 and Strength 33 identical carriers, so raising Strength would buy a weak character nothing until they passed it. Added, Strength always matters. A starting point, not a tuned balance target")),
                ("jump_gain_difficulty", new Property<long>(40, "(Shadowgain 008) Base difficulty for Jump skill gain, scaled by jump extent (0-1) so a tap-jump is worth proportionally little. External to the Jump skill itself")),
                ("movement_gain_indoor_cells", new Property<long>(3, "(Shadowgain 008/009) Distinct dungeon cells that must be entered before an indoor movement award fires. Indoor coordinates are cell-local, so displacement cannot be measured underground and cells-visited is used instead. 3 means pacing between two rooms never qualifies")),
                ("movement_gain_difficulty", new Property<long>(30, "(Shadowgain 008) Flat difficulty awarded per qualifying movement tick, feeding Quickness and the Run skill. Deliberately flat and external - deriving it from Quickness or Run would be the 003 Shield runaway. The ratio still self-limits because the divisor is the stat's own Base")),
                ("salvage_gain_per_workmanship", new Property<long>(8, "(Shadowgain 007 - SUPERSEDED BY 103, no longer read by any code) Salvaging difficulty per point of workmanship. Replaced because it capped at 10 x 8 = 80 while skill is uncapped, so past that ceiling the difficulty/Base ratio fell forever and salvaging stalled around rank 100. Salvage difficulty is now workmanship x the material modifier (10-250), the same table tinkering uses. Kept only so an existing config row does not read as a missing dial; use salvage_gain_multiplier instead")),
                ("armor_set_transfer_t2_difficulty", new Property<long>(650, "(Shadowgain 213) Armor Tinkering difficulty for the TIER 2 any-coverage set transfer. ONE number drives BOTH gates: extraction succeeds on the raw logistic against it (destroying the donor on failure), and apply rolls the same logistic / 3 plus Charmed Smith (destroying the target and applicator on failure). Measured, not guessed: Armor Tinkering is (Focus + Endurance) / 2, and THREE rare gems feed it - Smithy's Crystal (+250 to the skill) and Prodigal Focus / Prodigal Endurance (+250 each to the attributes, +250 to the skill between them); each REPLACES a cast +45 rather than adding, since all share SpellCategory 55 and only the top layer counts. At 650 the top real tinkerer extracts at ~0.7% with no rare and ~76% with any one rare route - the rule Chris asked for: A RARE MUST BE BURNED. A dial because skills are uncapped here and the wall erodes as ranks climb; accepted, since the 33/38% apply ceiling never moves")),
                ("skill_gain_min_award", new Property<long>(1, "(Shadowgain) Minimum skill XP granted by a single successful use, after the difficulty modifier. Keeps 'every action gives a slight gain' true even against trivial targets. Set 0 to allow zero-value awards")),
                ("summoning_taper_knee_rank", new Property<long>(220, "(Shadowgain 219) Summoning rank at which the pet-path top-end taper begins: full growth at and below it, halving every summoning_taper_halflife ranks above it. 220 is the top of the trained table, so the whole retail-shaped climb keeps full pace and only overcap ranks taper. Exists because 218 measured Summoning at 37.8% of all server skill XP (52-63% of the top characters' own sheets): its difficulty is a kill-XP share, the only stream priced in a unit that grows with content without bound. Consequence of 0 (disable): the share resumes compounding, and Summoning alone carries about a quarter of top-tier level pace")),
                ("craft_quest_lockout_seconds", new Property<long>(0, "(Shadowgain 175) Overrides the repeat lockout on the CRAFTING TASK quests only - the Collector, Gromnie and SiraluunClaw families, 62 quests, all of which store MinDelta 72000 (20 hours). 0 (the default) means use each quest's own stored value, so nothing changes until this is deliberately set; a positive value is an absolute number of seconds. craft_quest_rank_fraction moves how MUCH a turn-in pays, this moves how OFTEN one can be made - independent levers, and the frequency one is what enables a weekend push. Chris: 'if anyone wants to spend the weekend leveling this it should be allowed. These are fluff skills, not the long path.' Deliberately bypasses quest_mindelta_rate rather than stacking with it, so the number means what it says. Never touches any other quest - the Tusker chamber statues that also award craft skills have no quest row at all")),
                ("lockpick_rank_reference_difficulty", new Property<long>(500, "(Shadowgain 176) The lock difficulty that counts as a full-value pick for the rank grant. 500 is the hardest lock actually placed in the world, so a lock at 250 pays half and an ordinary door at 50 pays a tenth. The scale is clamped at 1.0, so nothing above this can pay extra - which together with 175b (the award reads the lock's own ResistLockpick, not the enchanted one) is what stops Incantation of Strengthen Lock manufacturing its own reward. A value of 0 or less falls back to 500")),
                ("summoning_killtask_multicredit_cap", new Property<long>(2, "if allow_summoning_killtask_multicredit is enabled, the maximum # of killtask credits a player can receive from 1 kill")),
                ("enlightenment_attribute_bonus_per", new Property<long>(0, "(Shadowgain 233) Added to all six attributes' starting value for each awakening (enlightenment), on top of the normal ceiling: it lives in StartingValue, which Player_Reconcile rewrites to 10 + this x awakenings on every login. 0 = retail (none). Proposed 10 at deploy Phase 6: melee damage scales 1.1% per Strength point, so +10 is ~+3% per awakening near end-game Strength, and vitals follow.")),
                ("enlightenment_health_bonus_per", new Property<long>(2, "(Shadowgain 233) Max health per awakening (enlightenment). Retail 2. Proposed 20 at deploy Phase 6.")),
                ("enlightenment_skill_bonus_per", new Property<long>(1, "(Shadowgain 233) Bonus to every trained skill per awakening (enlightenment). Retail 1. Proposed 10 at deploy Phase 6. Chris, 2026-12-01: keep the cap of 5, make each one powerful.")),
                ("stipend_bank_max", new Property<long>(4, "(Shadowgain 233) Most stipends Monroe will hold for a player who missed pickups. Chris, 2026-12-01: let missed pickups accumulate, but not without limit. 4 at a 3-day interval = 12 days away before anything is lost.")),
                ("stipend_interval_seconds", new Property<long>(259200, "(Shadowgain 233) Seconds per stipend at Monroe while stipend_banking_enabled is on. 259200 = 3 days (retail 518400 = 6 days).")),
                ("scint_boost_major_count", new Property<long>(10, "(Shadowgain 233) How many Scintillating Gem turn-ins pay the large boost (scint_boost_major_pct each) before the tail rate takes over. Chris, 2026-12-01: a quick payoff, then a slower one.")),
                ("scint_boost_min_level", new Property<long>(150, "(Shadowgain 233) Minimum character level to turn a Scintillating Gem in. Enforced by the NPC's emote (InqIntStat Level) AND by the server hook, which is the one that reads this dial: below it the gem is handed back untouched.")),
                ("teleport_visibility_fix", new Property<long>(0, "Fixes some possible issues with invisible players and mobs. 0 = default / disabled, 1 = players only, 2 = creatures, 3 = all world objects"))
                );

        public static readonly ReadOnlyDictionary<string, Property<double>> DefaultDoubleProperties =
            DictOf(

                ("cantrip_drop_rate", new Property<double>(1.0, "Scales the chance for cantrips to drop in each tier. Defaults to 1.0, as per end of retail")),
                ("cloak_cooldown_seconds", new Property<double>(5.0, "The number of seconds between possible cloak procs.")),
                ("cloak_max_proc_base", new Property<double>(0.25, "The max proc chance of a cloak.")),
                ("cloak_max_proc_damage_percentage", new Property<double>(0.30, "The damage percentage at which cloak proc chance plateaus.")),
                ("cloak_min_proc", new Property<double>(0, "The minimum proc chance of a cloak.")),
                ("minor_cantrip_drop_rate", new Property<double>(1.0, "Scales the chance for minor cantrips to drop, relative to other cantrip levels in the tier. Defaults to 1.0, as per end of retail")),
                ("major_cantrip_drop_rate", new Property<double>(1.0, "Scales the chance for major cantrips to drop, relative to other cantrip levels in the tier. Defaults to 1.0, as per end of retail")),
                ("epic_cantrip_drop_rate", new Property<double>(1.0, "Scales the chance for epic cantrips to drop, relative to other cantrip levels in the tier. Defaults to 1.0, as per end of retail")),
                ("legendary_cantrip_drop_rate", new Property<double>(1.0, "Scales the chance for legendary cantrips to drop, relative to other cantrip levels in the tier. Defaults to 1.0, as per end of retail")),

                ("advocate_fane_auto_bestow_level", new Property<double>(1, "the level that advocates are automatically bestowed by Advocate Fane if advocate_fane_auto_bestow is true")),
                ("aetheria_drop_rate", new Property<double>(1.0, "Modifier for Aetheria drop rate, 1 being normal")),
                ("chess_ai_start_time", new Property<double>(-1.0, "the number of seconds for the chess ai to start. defaults to -1 (disabled)")),
                ("encounter_delay", new Property<double>(1800, "the number of seconds a generator profile for regions is delayed from returning to free slots")),
                ("encounter_regen_interval", new Property<double>(600, "the number of seconds a generator for regions at which spawns its next set of objects")),
                ("fast_missile_modifier", new Property<double>(1.2, "The speed multiplier applied to fast missiles. Defaults to retail value of 1.2")),
                ("ignore_magic_armor_pvp_scalar", new Property<double>(1.0, "Scales the effectiveness of IgnoreMagicArmor (ie. hollow weapons) in pvp battles. 1.0 = full effectiveness / ignore all enchantments on armor (default), 0.5 = half effectiveness / use half enchantments from armor, 0.0 = no effectiveness / use full enchantments from armor")),
                ("ignore_magic_resist_pvp_scalar", new Property<double>(1.0, "Scales the effectiveness of IgnoreMagicResist (ie. hollow weapons) in pvp battles. 1.0 = full effectiveness / ignore all resistances from life enchantments (default), 0.5 = half effectiveness / use half resistances from life enchantments, 0.0 = no effectiveness / use full resistances from life enchantments")),
                ("luminance_modifier", new Property<double>(1.0, "Scales the amount of luminance received by players")),
                ("melee_max_angle", new Property<double>(0.0, "for melee players, the maximum angle before a TurnTo is required. retail appeared to have required a TurnTo even for the smallest of angle offsets.")),
                ("mob_awareness_range", new Property<double>(1.0, "Scales the distance the monsters become alerted and aggro the players")),
                ("pk_new_character_grace_period", new Property<double>(300, "the number of seconds, in addition to pk_respite_timer, that a player killer is set to non-player killer status after first exiting training academy")),
                ("pk_respite_timer", new Property<double>(300, "the number of seconds that a player killer is set to non-player killer status after dying to another player killer")),
                ("quest_lum_modifier", new Property<double>(1.0, "Scale multiplier for amount of quest luminance received by players.  Quest lum is also modified by 'luminance_modifier'.")),
                ("quest_mindelta_rate", new Property<double>(1.0, "scales all quest min delta time between solves, 1 being normal")),
                ("quest_xp_modifier", new Property<double>(1.0, "Scale multiplier for amount of quest XP received by players.  Quest XP is also modified by 'xp_modifier'.")),
                ("rare_drop_rate_percent", new Property<double>(0.04, "Adjust the chance of a rare to spawn as a percentage. Default is 0.04, or 1 in 2,500. Max is 100, or every eligible drop.")),
                ("arcane_lore_gain_multiplier", new Property<double>(1.0, "(Shadowgain 007, raised 0.25 -> 1.0 in 114) Multiplier on Arcane Lore gain from appraising or activating magic items. Arcane Lore gates item activation, so growing too fast unlocks item effects early - the original 0.25 guarded that. IT SQUARES: this scales the DIFFICULTY passed to Proficiency, and difficulty feeds both the award and the difficulty/base ratio, so 0.25 was a 16x brake rather than the 4x it reads as. Measured on LIVE 2026-08-13: the highest-level player (150, 276 appraisals in a day) sat at base 179 and needed 153 DAYS for +21 base and 8,416 for the 250 that ~18% of live loot requires - the stated target of 'few items still a challenge by 80-90' was unreachable, not merely slow. Early unlocking stays guarded by the squaring itself: a low-level character only has low-difficulty items to appraise, so their awards stay small without any extra brake")),
                ("attribute_gain_difficulty_bound", new Property<double>(3.0, "(Shadowgain 119) Upper bound on the DIFFICULTY ITSELF, as a multiple of the attribute's Base. Mirrors skill_gain_difficulty_bound - read that one first. Attributes carry their OWN copy of the unbounded-difficulty bug: AwardAttributeUsageXP is a parallel formula to Proficiency.OnSuccessUse, with the same ratio clamp and the same free difficulty out front, so fixing only the skill path would have left the half Apex actually demonstrated wide open ('You can make an alt and turn off masochist. Can have it 200+ attributes in minutes'). MEASURED from 130,189 attribute awards over 24h on LIVE 2026-08-13: p99.9 ratio was 2.43 and exactly TWO awards exceeded 3.0, so this clips essentially nothing legitimate. Set 0 to disable")),
                ("attribute_gain_difficulty_cap", new Property<double>(2.0, "(Shadowgain) Upper clamp on the attribute difficulty-relative modifier (difficulty / currentAttribute). Mirrors skill_gain_difficulty_cap")),
                ("attribute_gain_difficulty_floor", new Property<double>(0.05, "(Shadowgain) Lower clamp on the attribute difficulty-relative modifier - the anti-farm floor. Mirrors skill_gain_difficulty_floor")),
                ("attribute_gain_mental_multiplier", new Property<double>(1.0, "(Shadowgain) Extra multiplier applied to Focus and Self on top of attribute_gain_multiplier. Greylock wanted the mental attributes slowest to master; shipped at 1.0 so the dial exists without baking in a balance target")),
                ("attribute_gain_multiplier", new Property<double>(1.0, "(Shadowgain) Global multiplier on ALL usage-based attribute gain - the primary attribute grind-rate dial. Separate from skill_gain_multiplier so skills and attributes can be paced independently")),
                ("attribute_gain_overlap_factor", new Property<double>(0.25, "(Shadowgain) Fraction of a full award given to the SECONDARY attribute of an overlapping mapping - e.g. a heavy weapon hit raises Strength fully and Coordination by this fraction. 0 disables overlap entirely")),
                ("skill_overcap_rank_cost", new Property<double>(1000000.0, "(Shadowgain 005 - SUPERSEDED BY 109b for SKILLS; STILL READ by Player_Attributes.CalcAttributeRankUncapped, which only runs when attribute_overcap_allow is on - off by default and by design, so this is dormant rather than live. DO NOT DELETE THE CONFIG ROW.) Flat XP cost of a rank beyond the dat table top. It existed only because the client packet caps ExperienceSpent at a uint: the trained table's own final step is 306,860,483 while only 91,147,799 of headroom remained above it, so the honest next step did not FIT and anchoring to it yielded zero extra ranks in a live test. 1,000,000 was reverse-engineered to make ~91 ranks fit, at the price of a ~300x COST COLLAPSE at the table top - the grind got two orders of magnitude easier exactly where it should have got harder. 109 removed the uint ceiling, so the curve now continues the table's own final step at the table's own ratio, derived from the dat with nothing to tune. Kept only so an existing config row does not read as a missing dial")),
                ("skill_overcap_growth", new Property<double>(1.0, "(Shadowgain 005 - SUPERSEDED BY 109b for SKILLS; STILL READ by Player_Attributes.CalcAttributeRankUncapped behind the disabled attribute_overcap_allow flag. DO NOT DELETE THE CONFIG ROW.) Cost escalation per rank past the table top. Derived from the dat instead: the geometric mean of the table's own last 20 steps (trained 1.078750, specialized ~1.0866), so progression past the table is the SAME curve as the table rather than a separately tuned one, and there is no seam for a dial to get wrong. Kept only so an existing config row does not read as a missing dial")),
                ("salvage_gain_multiplier", new Property<double>(1.0, "(Shadowgain 103) Rate multiplier on the Salvaging XP awarded per item salvaged. The difficulty itself is now the item's workmanship x its material modifier (the same table tinkering uses), which ranges 10 to 250 - replacing the old workmanship x salvage_gain_per_workmanship, which capped at 80 and therefore stalled: skill is uncapped, so once it passed 80 the difficulty/Base ratio fell forever and the award shrank while XP-per-rank exploded. Raise this to speed Salvaging up without touching the shape")),
                ("armor_tinker_gain_from_salvage", new Property<double>(0.5, "(Shadowgain 103) Fraction of the salvage award paid to ARMOR TINKERING when the salvaged material belongs to it. Salvaging is the intended levelling path for the tinkering skills - the act of tinkering awards only a bonus on success, and grinding crafting recipes to level them destroys items on failure. Four separate knobs because the four skills draw on four different material streams and real drop frequency, not material count, decides their rates")),
                ("weapon_tinker_gain_from_salvage", new Property<double>(0.5, "(Shadowgain 103) Fraction of the salvage award paid to WEAPON TINKERING when the salvaged material belongs to it. See armor_tinker_gain_from_salvage")),
                ("item_tinker_gain_from_salvage", new Property<double>(0.5, "(Shadowgain 103) Fraction of the salvage award paid to ITEM TINKERING when the salvaged material belongs to it. See armor_tinker_gain_from_salvage")),
                ("magic_item_tinker_gain_from_salvage", new Property<double>(3.3, "(Shadowgain 103) Fraction of the salvage award paid to MAGIC ITEM TINKERING when the salvaged material belongs to it. See armor_tinker_gain_from_salvage. DEFAULTS HIGHER THAN ITS THREE SIBLINGS ON PURPOSE: measured 2026-08-12, Magic Item materials are the scarcest stream by a wide margin - 41 stacks held server-wide against 182/121/103 for Item/Weapon/Armor, and spread across 15 material types rather than concentrated, so no single type accumulates into a bag worth salvaging. 3.3 is the other three's average volume divided by Magic Item's. Consumption does not explain the gap: it is the least-used tinkering skill on the server, so its materials should be piling up, not thinning out. This is the per-skill correction the four-knob design exists for")),
                ("tinker_gain_on_success", new Property<double>(1.0, "(Shadowgain 103) Rate multiplier on the skill XP awarded when a tinker SUCCEEDS, against the real computed difficulty rather than the recipe's stored 0 - which is why tinkering never awarded XP at all. Failures pay nothing, deliberately: a failed tink destroys the salvage, and paying for that would make failing a strategy. 1.0 uses the raw difficulty, which looks generous at the top end and is not - a 10th tink on a work-10 item reads 1134 but is worth about half a percent of a rank at the skill required to attempt it. Roughly 20 successful mid-tier tinks per rank: a reward, never a path")),
                ("quest_attribute_rank_fraction", new Property<double>(0.25, "(Shadowgain 092) Fraction of ONE attribute rank granted per quest turn-in, measured at rank 0. Each of the six attributes is computed independently against its own current rank, so this is the size of the step for a brand-new attribute and the ceiling the decay curve falls away from. TEST placeholder for observation, not a tuned balance value")),
                ("quest_attribute_rank_decay", new Property<double>(2.0, "(Shadowgain 092) Decay exponent on the quest attribute grant: fraction = quest_attribute_rank_fraction x (1 - rank/attributeMaxRanks) ^ this. Higher values fall off faster as an attribute approaches its cap. This is 092's self-correcting property made explicit - a low attribute gains more rank per turn-in than a high one, which lands on Quickness, the attribute measured trailing on every character. 0 disables the decay entirely (flat grant at every rank)")),
                ("quest_attribute_tier_factor", new Property<double>(1.0, "(Shadowgain 092) How much the quest-tier multiplier grows across the seven payout bands, when quest_attribute_tier_scaling_enabled is on. The multiplier runs from 1.0 at the smallest band to 1 + this at the largest, so 1.0 means a 100M+ quest grants twice the step of a sub-1k one. Ignored entirely while tier scaling is off")),
                ("quest_attribute_max_ranks", new Property<double>(1.0, "(Shadowgain 092) HARD ceiling on the attribute ranks one quest turn-in may grant, per attribute. Applied AFTER the tier multiplier and ALWAYS enforced - a nonsensical value falls back to 1.0 rather than disabling the clamp. This is the single thing preventing a large quest from undoing the fix; addendum 3 marks it non-optional and non-bypassable. At the default of 1.0 a windfall is impossible even completely untuned, which is what makes the feature safe to ship and watch")),
                ("craft_quest_rank_fraction", new Property<double>(2.0, "(Shadowgain 174) Fraction of ONE skill rank granted per crafting turn-in, measured at rank 0. Evaluated against the skill's own current rank, so this is the step for a dead skill and the ceiling the decay curve falls away from. Set against the loop cadence: a task needs a crafted item carried to a specific NPC, and the lockout is per-task, so the real limiter is items and travel rather than this number. Raise it if the crafts still feel abandoned; the blast radius is every skill in the craft set at once")),
                ("craft_quest_percent_base", new Property<double>(0.10, "(Shadowgain 206b) The percent an emote-type-50 trophy must carry to be worth ONE full craft_quest rank grant. The Siraluun claw line runs 10%/20%/30% (Kithless/Untamed/Badlands) and retail meant those as a ladder; without this the rank grant ignores the percent entirely and all three pay the same, because the grant is computed from the crafter's RANK rather than the task. At 0.10 the 10% trophy pays the standard grant and the 20%/30% pay 2x/3x it, still clamped by craft_quest_max_ranks. RAISE to make the whole percent line worth less, LOWER to make it worth more. Does not touch the five FLAT trophies (type 28)")),
                ("craft_quest_rank_decay", new Property<double>(2.0, "(Shadowgain 174) Decay exponent on the craft grant: fraction = craft_quest_rank_fraction x (1 - rank/tableMaxRank) ^ this. Higher falls off faster as the skill approaches the table top at 226. This is what makes the path self-correcting - a rank-0 Cooking skill climbs fast while a rank-120 tinkering skill barely moves, without either needing its own dial. 0 disables the decay entirely, granting the same step at every rank")),
                ("craft_quest_tier_factor", new Property<double>(1.0, "(Shadowgain 174) How much the task-tier multiplier grows across the three bands, when craft_quest_tier_scaling_enabled is on. Runs from 1.0 at the smallest band to 1 + this at the largest, so 1.0 means a 100,000 task grants twice the step of a 5,000 one. Ignored entirely while tier scaling is off")),
                ("craft_quest_max_ranks", new Property<double>(3.0, "(Shadowgain 174) HARD ceiling on the skill ranks one crafting turn-in may grant. Applied AFTER the tier multiplier and ALWAYS enforced - a nonsensical value falls back to 1.0 rather than disabling the clamp. This is a SAFETY CAP against a mistyped tier factor, not a limiter: it starts at 3.0 precisely so that a multi-rank early grant lands and so a reward carrying a nearly-complete rank over the boundary is not blocked. Chris: 'rank 150 is 10 xp from level, the reward would take them to 152; don't block this and only allow 151'")),
                ("lockpick_rank_fraction", new Property<double>(0.25, "(Shadowgain 176) Fraction of ONE Lockpick rank granted by a successful pick of a reference-difficulty lock at rank 0. Scaled down by the decay curve as the skill rises and by the lock's own difficulty, so an ordinary door at 50 pays a tenth of what a 500 lock does. This is the pacing knob: at 0.25 the modelled cost of rank 0 to 200 falls from 884,783 picks to about 11,000")),
                ("lockpick_rank_decay", new Property<double>(2.0, "(Shadowgain 176) Decay exponent on the Lockpick rank grant: fraction = lockpick_rank_fraction x (1 - rank/226) ^ this x difficultyScale. Higher falls off faster toward the table top. 0 disables the decay, granting the same fraction at every rank")),
                ("lockpick_rank_max", new Property<double>(1.0, "(Shadowgain 176) HARD ceiling on the Lockpick ranks a single successful pick may grant. Applied after the difficulty scaling and ALWAYS enforced - a nonsensical value falls back to 1.0 rather than disabling the clamp. Unlike the crafting equivalent this starts at 1.0 rather than 3.0, because a pick is a far cheaper and more repeatable action than a 20-hour quest turn-in")),
                ("lockpick_gain_multiplier", new Property<double>(8.0, "(Shadowgain 175) Multiplier on Lockpick usage gain only, in the same shape as war_void_gain_multiplier. Exists because Lockpick is the one skill whose difficulty input is capped by AUTHORED DATA rather than by the content the player chooses: a lock's difficulty is its ResistLockpick, and measured on LIVE 22,220 of 23,408 pickable placements (95%) sit at difficulty 50 while the hardest lock in the game is 500. Since the award is difficulty x clamp(difficulty/Base), a ceiling on difficulty is a ceiling on the award - it peaks near 1,000 xp and then SHRINKS as Base grows past 250 and the ratio falls off the cap, making Lockpick the only skill whose gain gets worse as the player gets better. This lifts the reachable part of the curve; it cannot close the gap alone, which needs harder lock content or a rank-denominated grant")),
                ("spec_gain_multiplier", new Property<double>(1.25, "(Shadowgain 005) Usage-gain multiplier for SPECIALIZED skills. Uncapping removes Specialized's old advantage of a higher rank ceiling, so it grows faster per use instead. Must stay above 1.0 or Trained and Specialized collapse into the same progression. 1.25 is a starting point, not a tuned balance target")),
                ("attribute_overcap_multiplier", new Property<double>(0.05, "(Shadowgain 005) Gain multiplier applied to attribute XP earned PAST the table cap, only when attribute_overcap_allow is on. Deliberately brutal - overcapped attributes should crawl")),
                ("burden_strength_divisor", new Property<double>(50.0, "(Shadowgain 009) Divides raw overburden units before they are used as difficulty. Burden runs in the thousands while every other difficulty in the system is a skill value in the tens (melee ~72, movement 30). Without this the scales are ~30x apart and one tick can move Strength ten ranks. 50 brings a typical 1000-3000 overburden into the 20-60 range, matching combat")),
                ("coordination_spell_factor", new Property<double>(0.25, "(Shadowgain 011) Fraction of a full award given to Coordination when a spell PROJECTILE hits - aiming a bolt trains coordination as firing a bow does. Closes the last stranded-attribute hole: a pure caster otherwise had no path to Coordination at all. Separate from attribute_gain_overlap_factor on purpose, because magic difficulty already runs roughly half melee's and sharing one factor would compound that. 0 disables")),
                ("endurance_damage_multiplier", new Property<double>(0.35, "(Shadowgain 018) Weight applied to Endurance gain from TAKING damage - the dominant Endurance path, and the one 010 left without a dial. Measured on a live character: Endurance earned 84,391 xp across 898 awards against Strength's 13,419 across 78. Per-award size is fair (both use a skill-scale difficulty); the FREQUENCY is not - Strength fires only on a hit you LAND and a low-skill character misses ~60% of swings, while this fires on every hit you TAKE, from every monster hitting you at once. 0.35 keeps Endurance the fastest-growing attribute, which is intended for Health and Stamina, without it lapping the field. Note endurance_exertion_multiplier is NOT an alternative lever: exertion supplies about 0.3% of Endurance xp")),
                ("endurance_exertion_multiplier", new Property<double>(2.0, "(Shadowgain 010) Converts stamina spent per ~5s tick into an Endurance difficulty. Deliberately modest - a few points of stamina per tick against an Endurance base of 100 yields single-digit awards, so exertion is a steady backstop rather than a fast track. Raise if evasive builds still lag")),
                ("leadership_gain_xp_divisor", new Property<double>(100.0, "(Shadowgain 007) Divides XP earned while fellowed with your own vassals to produce a Leadership difficulty, then multiplied by how many vassals are present. XP runs in the thousands while other difficulties are skill values in the tens, hence the divide. Raised 10 -> 100 in 109: these two passives scale with the whole allegiance's earnings rather than with any difficulty, so they saturated while combat skills crawled - Loyalty pinned at the uint ceiling on 43 characters five days into the server, Leadership at 60% of it, everything else under 1B")),
                ("cross_lane_share_scale", new Property<double>(0.0, "(Shadowgain 159) How much of a fellowship share or allegiance pass-up crosses BETWEEN the two progression lanes, 0.0-1.0. Applies only when the earner and the receiver are on different lanes; same-lane sharing is untouched. 0 means the lanes do not feed each other at all, which is the intent - Chris: 'we want to stop this fast lane hard lane spillage into each others lanes'. It exists as a dial so the rule can be softened without a code change, but is not expected to move. WHY THIS WAS NEEDED: even-share does not divide XP, it scales it and gives EVERY member the whole amount, so three fellows at 0.6 put 1.8x into the group - and the level-range rule that would bound that is switched off above fellowship_even_share_level (50), exactly where the level-275 honour-roll reward lives. Pass-up is the larger leak at 25-90% of a vassal's earnings, and costs nothing to stop because that XP is minted rather than deducted")),
                ("loyalty_gain_xp_divisor", new Property<double>(100.0, "(Shadowgain 007) Divides XP passed up to your patron to produce a Loyalty difficulty. Same scale reason, and raised 10 -> 100 in 109 for the same reason as leadership_gain_xp_divisor - Chris: 'these are really useless skills... let's slow these down so they aren't the first skills to read 999999'")),
                ("loyalty_tenure_bonus_cap", new Property<double>(2.0, "(Shadowgain 007) Maximum tenure multiplier on Loyalty gain, reached after loyalty_tenure_bonus_per_day compounds long enough. Caps the reward for simply staying sworn")),
                ("summoning_gain_xp_divisor", new Property<double>(10.0, "(Shadowgain 007) Divides a combat pet's share of a kill's XP to produce a Summoning difficulty. Same scale reason as the loyalty/leadership divisors - kill XP runs in the thousands, other difficulties are skill values in the tens. THE dial for Summoning pace: lower is faster. Untuned - the concrete test is how many kills Summoning 50 -> 220 takes, since 220 is the next usable essence tier")),
                ("summoning_gain_summon_multiplier", new Property<double>(1.0, "(Shadowgain 007) Multiplier on Summoning gain from successfully activating a pet device, whose skill requirement is the difficulty. The minor path - devices carry only a few charges, so this alone cannot level the skill; summoning_gain_xp_divisor governs the real pace")),
                ("loyalty_tenure_bonus_per_day", new Property<double>(0.02, "(Shadowgain 007) Loyalty gain bonus per day sworn to your CURRENT patron, from AllegianceSwearTimestamp - which resets on re-swearing, so allegiance-hopping forfeits it. 0.02 reaches the cap in about 50 days. UNTUNED: calibrating this needs far more play than can be generated solo")),
                ("movement_gain_max_distance", new Property<double>(300.0, "(Shadowgain 008) Distance above which a movement tick is treated as a teleport/recall rather than travel: the anchor resets and nothing is awarded, so portalling around cannot be used as a movement grind")),
                ("movement_gain_min_displacement", new Property<double>(40.0, "(Shadowgain 008/009) Minimum NET displacement from where the last movement award fired before another can fire. This is the anti-AFK rule: standing still covers no distance, and running in a tight circle returns you to roughly the same place, so neither pays. Measured against the last AWARD position, not the last heartbeat")),
                ("skill_gain_difficulty_bound", new Property<double>(3.0, "(Shadowgain 119) Upper bound on the DIFFICULTY ITSELF, as a multiple of the skill's Base, applied before the award is calculated. The anti-farm fix for the hole Apex reported in #chat: skill_gain_difficulty_cap bounds the RATIO, but difficulty is ALSO a free multiplier out front, so the award grew linearly with target difficulty without limit - 'if someone with 10 attack skill hit something with 500 defense, it's like 100k xp is given per hit', which reproduces exactly (500 x 2.0 ratio x 100 fast lane = 100,000). Bounding difficulty against the actor's own Base makes the ceiling scale with the ACTOR rather than with whatever they can find to hit, so appropriately-hard targets still pay full and the unnamed high-defence mob is closed sight unseen. MEASURED, not guessed, from 216,629 skill awards over 24h on LIVE 2026-08-13: every target-derived skill topped out below 2.6 (MeleeDefense 2.04, TwoHandedCombat 2.28, ArcaneLore 2.52), so 3.0 clips nothing legitimate ever observed - and clears ArcaneLore's 2.52 deliberately so it does not quietly undo 114. Since the ratio caps at 2.0, any value >= 2 leaves normal fights untouched. Set 0 to disable. Does NOT apply to Loyalty, Leadership or pet-kill Summoning, whose difficulty is an XP magnitude on an unrelated scale")),
                ("skill_gain_difficulty_cap", new Property<double>(2.0, "(Shadowgain) Upper clamp on the difficulty-relative modifier (targetDifficulty / currentSkill). Caps how much a very hard target can multiply a single award. Raise to reward fighting above your weight; lower to flatten. NOTE 119: this was never the broken part - do NOT lower it to fix farming. It is global, so lowering it slows every legitimate fight; the unbounded difficulty in FRONT of it was the bug, and skill_gain_difficulty_bound is the knob for that")),
                ("skill_gain_difficulty_floor", new Property<double>(0.05, "(Shadowgain) Lower clamp on the difficulty-relative modifier. This is the anti-farm knob that replaced the old 15-minute timer: a trivial target still pays this fraction, so grinding chickens never stops working outright but becomes negligible once strong. Set higher to be more forgiving")),
                ("summoning_attribute_weight", new Property<double>(1.0, "(Shadowgain 172) Weight of the attribute award Summoning pays, through the dat's own formula - Endurance primary, Self secondary. Summoning trained its SKILL from both its paths and awarded no attribute at all, the same gap the defence skills had: the attribute hook lived only on the attack path. Chris asked for it directly - 'Could we use the summoning skill to increase end'. FULL WEIGHT, unlike defense_quickness_weight, and the difference is frequency: evades run 154,437 per 9h and needed damping, Summoning runs 3,567 per 7h across 6 characters - 40x rarer - so it is simply wired the way every other attribute-awarding skill already is. Measured at +38% Endurance server-wide. Its difficulty is CLAMPED hard by attribute_gain_difficulty_bound: the pet path deliberately skips the bound for the SKILL because a kill-XP share is not a skill value, but the attribute path bounds it at 3x Endurance Base, which turns Adramelech's average 9,895 into 570. That clamp is what stops the unit mismatch becoming a runaway. 0 disables")),
                ("dualwield_specialty_attribute_weight", new Property<double>(0.30, "(Shadowgain 187b) Scale on the DualWield specialty attribute award. A DELIBERATE BUFF, not a restoration - the earlier CALIBRATED claim was measured on the wrong population and is corrected here. The arithmetic holds: with off-hand share f a RESTORING weight is 0.75*f. f was taken from a TEST session with repeat attacks deliberately on (0.407, giving 0.30). Real players measured on LIVE 2026-08-21 over 548k debug lines are nowhere near that: Apex 1 off-hand swing in 820, Royel 1 in 1237, Memento Mori 37 in 635, Vauxwell 813 in 5356, aggregate f=0.106 - so restoring would be about 0.079 and this is roughly 4x it. KEPT AT 0.30 ON PURPOSE: because the off-hand rarely swings (see #3), most players had essentially zero Coordination-primary income before, which IS the complaint Apex reported, and dualwield_offhand_credits_weapon_skill barely helped him since there were no off-hand swings to redirect. This dial is what actually fixes it, and it removes the cadence dependence. Lower only with intent - it is a visible nerf to players who already have it. 0 disables the award while leaving the enable dial on")),
                ("skill_xp_extra_strike_factor", new Property<double>(1.0, "(Shadowgain 195) Fraction of a full skill/attribute award paid by each ADDITIONAL genuine strike beyond the first - a two-hander's 2nd swing, a triple-strike weapon's 2nd and 3rd. The FIRST strike on the primary target always pays in full and is not affected. 0.0 means only the first strike pays, which is exactly the per-attack behaviour 193 shipped; 1.0 restores stock ACE, where every strike paid in full. Together with skill_xp_cleave_factor this REPLACES the binary skill_xp_once_per_attack dial, which had no middle setting - so if the measured ~4.1x two-handed slowdown lands too hard on LIVE the only remedy was a full revert to the cleave runaway 189 measured. Under unified progression these factors move LEVEL pace for multi-hit weapons, by design. DEFAULT RAISED FROM 0.0 TO 1.0 after Chris played both on TEST - Chris: 'I think we can leave it here, still gives 2H meaning, I'm afraid it's going to get left behind if we ship it off'. At 0.0 a two-hander pays one award for two real strikes, which is weapon-neutral but reads as the style being penalised for how it works; at 1.0 it earns its genuine double-attack while cleave still pays nothing. The compiled default is 1.0 rather than a deploy-time dial setting so the FALLBACK is the intended behaviour if the config row is ever lost. Live dial")),
                ("skill_xp_cleave_factor", new Property<double>(0.0, "(Shadowgain 195) Fraction of a full skill/attribute award paid by each CLEAVE target. Kept separate from skill_xp_extra_strike_factor on purpose: an extra strike is a fair second attack on the target you chose, whereas cleave scales with how many creatures happen to be standing in front of you - which is what made it elastic and why 189 measured two-handers at 2.84-3.57 awards per attack against a one-hander's exact 1.00, rising with pack density. 0.0 means cleave pays no skill XP (damage is unaffected either way); 1.0 restores stock ACE. Set this BELOW extra_strike_factor to keep the double-attack while killing the pack-density runaway. Live dial. SUPERSEDED while weapon_xp_damage_mode is on - under damage mode every hit pays its damage share, cleave included, and per-kill XP is bounded by target HP so the pack-density runaway cannot return")),
                ("weapon_xp_kill_norm", new Property<double>(5.0, "(Shadowgain 219) Scale on the damage-share XP factor while weapon_xp_damage_mode is on: a hit pays (damage / target max health) x this, so delivering a full solo kill sums to this many full awards however many swings or casts it took. THE net-neutrality dial: aggregate pace = (this / attacks-per-kill) x today's per-attack pace, so set it to attacks-per-kill x the wanted uplift u - 218's model says u = 1.46 keeps total server progression flat while funding the Summoning taper. 5.0 is a placeholder pending the TEST calibration of attacks-per-kill; calibrate before LIVE. Per-kill XP is bounded by the target's HP, so gear and buffs speed kills rather than inflate XP per kill")),
                ("weapon_xp_crit_bonus", new Property<double>(0.0, "(Shadowgain 219) Extra multiplier on the damage-share factor for a CRITICAL hit: factor x (1 + this). A crit already pays roughly double through its own damage under damage mode; this adds emphasis on top of that, per hit, melee and spell projectiles alike. Ships at 0 on purpose - crit emphasis becomes a dial turn instead of a rebuild if Chris wants it")),
                ("summoning_taper_halflife", new Property<double>(20.0, "(Shadowgain 219) Ranks per halving of the pet-path Summoning SKILL award past summoning_taper_knee_rank: f(R) = 2^-(max(0, R - knee) / this). Smaller = steeper top end. With knee 220: rank 240 pays 50%, rank 260 pays 25%. Applies to the SKILL award only - the Endurance attribute award (172) is deliberately untapered, being already clamped hard by attribute_gain_difficulty_bound and never the runaway. 0 disables the taper entirely")),
                ("unified_progression_scale", new Property<double>(1.0, "(Shadowgain 193) Scale on the use-XP that feeds character level. 1.0 means one point of skill/attribute XP is one point toward level, which is the model as specified: reaching 275 requires the same 191,226,310,247 the character-XP table has always required. Exists because 192 projected ~2,400-2,800 hours to 275 at measured rates and that estimate carries real uncertainty in both directions - the measured skill rates come from characters whose skills sit well below what they would hold at that level under this model, which biases the estimate slow. Tune here rather than by touching the award formulas, so skill gain itself stays comparable to LIVE")),
                ("defense_quickness_weight", new Property<double>(0.10, "(Shadowgain 171) Weight of the attribute award a successful EVADE pays, through the dat's own formula for the defence skill. Melee Defence and Missile Defence are Quickness-PRIMARY with Coordination secondary, and awarded NO attribute at all before this - the attribute hook lived only on the attack path, so defending trained no attribute however much you did it. That is most of why Quickness was the outlier: 124 ranks against 172-185 for every other attribute. The weight scales BOTH halves, so Quickness takes this value and Coordination takes the 0.25 overlap OF it. At 0.10 that measures as Quickness +39% and Coordination +10%. DELIBERATELY BELOW full parity: evades are the highest-frequency event in the game - 154,437 melee evades per 9h against Strength's 78,637 attack awards - so 1.0 would roughly double Quickness on its own and double Coordination with it. Chris: 'I'm really looking for a steady path not explosive growth'. Raise from evidence; that direction is a buff and lowering it later would not be. 0 disables")),
                ("health_rank_proportion", new Property<double>(1.3, "(Shadowgain 171) Multiplier on how many HEALTH ranks a character gets per Endurance rank. Health ranks are held proportional to Endurance ranks - `endurance x 196/280`, so 0.70 - and 1.0 here would leave that untouched. SHIPPED AT 1.3 (Chris, 2026-08-19: 'I think the 1.3 number might be enough'), modelled on the live population: Adramelech 281 -> 316 health, Black Breath 262 -> 308, against a theoretical max of ~341. It exists because Endurance cannot be raised fast enough to matter: the 013 stretch spreads a 190-entry dat table over 280 ranks, so the server leader sits at 230 ranks having earned 8.8% of the XP the ceiling costs, and the remaining 50 ranks cost 3.67 BILLION - ten times everything he has earned to date. At observed rates that is 5,859 hours for him and 30,051 for Apex, so no multiplier on the gain rate can reach it; doubling endurance_damage_multiplier halved a number still measured in years. Chris: 'end can't be a gate keeper to higher tier content. We need this to reach near max so players even have enough health'. This gives health at the Endurance players can actually reach instead. Capped at the vital rank ceiling, and SyncVital only ever raises ranks - so lowering this dial does not strip health already granted. Health only: Stamina and Mana are untouched")),
                ("magic_defense_gain_on_failure", new Property<double>(0.10, "(Shadowgain 168) Fraction of a normal award paid when a player FAILS to resist a spell, instead of nothing at all. A defence that only trains when it already works is a death spiral, and the curve is brutal: measured on LIVE, Magic Defense 50 resists 0.5% of spells from a 224-skill caster while 250 resists 68.6% - a 130x swing in gain rate across the range, so the players who most need the skill earn it slowest. Pays for the ROLL rather than the RESULT: you exercised the skill and lost. SELF-TARGETING, which is why a flat fraction is enough - working back from observed resist rates over 9 hours, 0.10 gives the worst-off player measured (Dread, MagDef 136, resisting 6.6%) about 2.4x and the best (Apex, 241, resisting 62%) about 1.06x. It raises the floor without moving the ceiling, which is the point: retail balance at the top is untouched. Difficulty-scaled and floor-clamped like any other award, so standing in a trivial caster's spells pays almost nothing, and the PvP gate applies unchanged. 0 disables")),
                ("missile_defense_gain_on_failure", new Property<double>(0.10, "(Shadowgain 168) Same, paid when an arrow LANDS on you. The rarest of the three defences by a distance - 1,000 awards against Melee Defense's 154,437 over the same 9-hour window - for the reason Chris named: players avoid missile-heavy and caster-heavy content because it is riskier, so the defence that would make it survivable is the one that never grows. 0 disables")),
                ("melee_defense_gain_on_failure", new Property<double>(0.0, "(Shadowgain 168) Same, paid when a melee attack LANDS on you. SHIPPED AT 0 DELIBERATELY - Chris: 'I'm pretty happy with melee d'. Melee Defense already takes 154,437 awards to Magic Defense's 4,037, because melee mobs swing constantly and melee content is what players choose; paying it on hits taken as well would inflate the one defence that is not struggling, and would spiral exactly the retail balance this is meant to protect. The dial exists so the three defences are symmetrical and so the idea can be TRIED, not because it should be on")),
                ("war_void_gain_multiplier", new Property<double>(1.5, "(Shadowgain 148) Extra multiplier on WAR and VOID MAGIC skill gain only - the two offensive schools. Chris, who started as a mage and switched to two-handed: 'the grind was real for mages ... the archetype gets punished'. Measured on LIVE 2026-08-15 from characters doing both in the same sessions: TwoHandedCombat pays 6,148 xp per award at difficulty 422, VoidMagic 3,765 at 224 (61%), WarMagic 3,084 at 237 (50%). Magic difficulty is the target's MAGIC DEFENCE, which on the content players actually fight runs ~0.56x its physical defence, and the award goes as difficulty squared. Deliberately NOT skill_gain_magic_multiplier, which is blanket: that would also lift Mana Conversion (79M xp per 6h, the largest single source on the server) and Creature Enchantment (31M), neither of which is behind. Applies to the SKILL award only - the attribute award runs its own chain, and Focus is already the leading attribute, so boosting it here would undo 147. 1.5 closes most of the gap against mid-tier melee without overshooting two-handed; raise or lower it from evidence")),
                ("skill_gain_magic_multiplier", new Property<double>(1.0, "(Shadowgain) Extra multiplier applied on top of skill_gain_multiplier for magic skills (the spell schools, Mana Conversion, Magic Defense). CORRECTED 2026-08-06 against the full ace_world creature table (5,573 creatures): the caster deficit is an EARLY-GAME effect, not a global one. 84% of starter-tier creatures (melee defence under 25) have no authored Magic Defense at all, which is where the original ~72-physical-vs-~12-magic reading came from - that measurement was real but taken on low-tier content and wrongly generalised. From melee defence 25 upward, magic defence tracks melee within about +/-20% (ratio 1.1x at mid tiers, 0.8x at the top). So raising this to 'help casters' overshoots everywhere except the first few levels. Left at 1.0")),
                ("progression_speed_hard", new Property<double>(9.0, "(Shadowgain 021) Speed of the DEFAULT (hard) progression lane. Multiplies skill gain, attribute gain and kill XP together, in proportion - level grants no power in Shadowgain (verified: every read of Level is content-gating, death cost, vitae or housing), so scaling XP alone would produce a high-level character with beginner skills. Modelled on the real tables: time to level 275 scales LINEARLY with this, and final skill/attribute values are IDENTICAL at every setting - only the calendar changes. 1.0 = 17.8 years at 20h/week; 9.0 = ~2 years, the agreed hard-lane target. THIS is the dial to nudge when real players reach the deep end")),
                ("progression_speed_fast", new Property<double>(100.0, "(Shadowgain 021) Speed of the opt-in FAST lane, chosen with /masochist off. 100.0 = ~2 months to level 275 at 20h/week. Taking this lane even once permanently forfeits the name mark (progression_marker_prefix) and honour-roll eligibility, and returning to the hard lane restores neither. The anti-farm curve survives any multiplier because it is a RATIO - trivial content still pays its small fraction of appropriate content, so faster gain moves you through content faster rather than making you overpowered for it")),
                ("skill_gain_multiplier", new Property<double>(1.0, "(Shadowgain) Global multiplier on ALL usage-based skill gain. This is the primary grind-rate dial: 0.5 = half speed, 2.0 = double. Deliberately left at 1.0 - the experiment ships the mechanism, the operator tunes the pace")),
                ("fellowship_gain_max_bonus", new Property<double>(0.10, "(Shadowgain 204) The ANCHOR for the fellowship skill-gain buff: the bonus a player earns with a FULL fellowship (9 members, so 8 real co-located fellows). The curve is balanced top-down from here, so this is the only number that needs an opinion - 0.10 means a full group earns +10% on their OWN skill and attribute awards. Under 199 the unified award drives character level, so this raises LEVEL pace by the same percentage, not just skill pace. Live")),
                ("fellowship_gain_decay", new Property<double>(0.6, "(Shadowgain 204) Concavity of the fellowship buff: each additional fellow adds this fraction of what the previous one added. bonus(n) = max_bonus * (1 - decay^n) / (1 - decay^8). At 0.6 a DUO already earns 4.07% - 41% of the full-group value - and the curve saturates around n=5, so stacking bodies past that buys almost nothing. LOWER = the first partner is worth more and it flattens sooner; HIGHER = the value is spread more evenly across group size. Values <=0 or >=1 fall back to a straight line. Live")),
                ("spellcast_max_angle", new Property<double>(20.0, "for advanced player spell casting, the maximum angle to target release a spell projectile. retail seemed to default to value of around 20, although some players seem to prefer a higher 45 degree angle")),
                ("trophy_drop_rate", new Property<double>(1.0, "Modifier for trophies dropped on creature death")),
                ("craft_material_drop_rate", new Property<double>(1.0, "(Shadowgain 207) Drop-rate multiplier for the RAW MATERIALS behind the crafting turn-in quests ONLY - the Siraluun claws and Gromnie teeth, which sit at a flat 5% from a single mob each. Deliberately separate from trophy_drop_rate, which is GLOBAL: measured 2026-08-23, that one touches 11,346 drop rows across 1,622 items and 2,832 creatures, so using it to help crafting would 6x every rare, key and quest item in the game (125 items currently under 1% among them). This one is scoped to an allowlist of 19 wcids derived from the collector Give emotes -> recipes -> recipe targets. Chris: this was supposed to be an enjoyable side activity, not another hard path full of thorns - 6.0 takes 5% to 30%, about 4 materials per half hour at ~30 kills/hour. The set maths is handled by CreateListSetModifier, which rebalances the paired no-drop entry and clamps at 100%. SAFE TO RAISE: 207 measured crafting at ~1/8 of the SLOWEST combat xp pace even at an implausible 20 turn-ins/hour, so this cannot disturb the level economy")),
                ("item_xp_from_skill_use", new Property<double>(1.0, "(Shadowgain 208) Fraction of a unified skill/attribute award that ALSO feeds equipped levelling gear - Aetheria, cloaks, rare weapons and armours. Reconnects a feed that 194 silently cut: GrantXP only grants item xp for XpType.Kill or Quest, and kill xp now returns at the top of EarnXP, so items were left with quests as their only source and 15 of the 40 levelling items on the shard sat at zero. This is an ADDITIONAL pool - it is not deducted from the player, and quest xp still feeds items through the original path, so the answer to Vauxwell's question is BOTH rather than either. 1.0 gives items a full copy of what you earn, which is the closest analogue to the dead kill-xp feed. At 1.0 a cloak needs ~64h of Black Breath's measured pace for item level 1 (1B xp), ~7h at Adramelech's. 0 disables")),
                ("unlocker_window", new Property<double>(10.0, "The number of seconds a player unlocking a chest has exclusive access to first opening the chest.")),
                ("scint_boost_major_pct", new Property<double>(0.10, "(Shadowgain 233) Gain boost per Scintillating Gem for the first scint_boost_major_count turn-ins, as a fraction: 0.10 = +10%. Ten of them double a character's skill, attribute and kill-luminance gain.")),
                ("scint_boost_tail_pct", new Property<double>(0.01, "(Shadowgain 233) Gain boost per Scintillating Gem AFTER the first scint_boost_major_count, as a fraction: 0.01 = +1% each, unlimited. Chris, 2026-12-01: farming gems happens in areas that pay poorly, so the trade-off limits runaway, and stipend Sparkling Gems are the slow route.")),
                ("vendor_unique_rot_time", new Property<double>(300, "the number of seconds before unique items sold to vendors disappear")),
                ("vitae_penalty", new Property<double>(0.05, "the amount of vitae penalty a player gets per death")),
                ("vitae_penalty_max", new Property<double>(0.40, "the maximum vitae penalty a player can have")),
                ("void_pvp_modifier", new Property<double>(0.5, "Scales the amount of damage players take from Void Magic. Defaults to 0.5, as per retail. For earlier content where DRR isn't as readily available, this can be adjusted for balance.")),
                ("xp_modifier", new Property<double>(1.0, "scales the amount of xp received by players"))
                );

        public static readonly ReadOnlyDictionary<string, Property<string>> DefaultStringProperties =
            DictOf(
                ("progression_marker_prefix", new Property<string>("† ", "(Shadowgain 023) The name prefix worn by characters that have never taken the fast progression lane. Default is a dagger plus a space. Configurable because whether it renders depends on a 1999 client font that cannot be checked from the server side - only from in front of the game. If it shows as a box, set it to '[*] ' (bracket-star-space), which is pure ASCII and guaranteed. WIRE-SAFE VALUES ONLY: names are encoded CP1252 by WriteString16L and the length prefix counts CHARACTERS, so any character that is not single-byte in CP1252 would desync the packet. The dagger is 0x86 there and is safe; a Unicode star cannot encode at all. The trailing space is intentional - it separates the sigil from the name")),
                ("area_award_multipliers", new Property<string>("egg_orchard=1.3:002B,0064,00C8;dark_design=1.4:002D;colosseum=1.2:00AF,02E2,02E3;frozen_valley=1.5:76E8,76E9,76EA,77E7,77E8,77E9,77EA,78E7,78E8,78E9,78EA,79E9,7AE8;graveyard=1.75:452E,462E,472C,482C,482D,482E;neftet=2.0:8763,8764,8765,8766,8864,8865,8866,8964,8965,8966,8A63;toutou=2.0:F559,F55B,F65A,F65B,F65C,F65D,F759,F75A,F75B,F75C,F75D,F75E,F75F,F85B,F85C,F85D,F85E,F95C,F95D,F95E;viridian_rise=2.5:B34A,B448,B449,B44A,B44B,B548,B549,B54A,B54B,B54C,B648,B649,B64A,B64B,B64C,B749,B74A,B74B;dark_isle=1.5:C1E9-CAF7;vissidal=1.2:C4DB-D8E5", "(Shadowgain 233) The hunting ladder, read only while area_award_enabled is on. Format name=mult:lb,lb;name=mult:XXYY-XXYY (4-hex landblocks, ranges are rectangles, first match wins, unlisted = 1.0). Matron Hive and Creepy Canyons deliberately absent (Chris: they already work). Landblocks from the world data: the tier-8 spawn areas of each region (CLI, 2026-12-01). Multipliers are the CLI's first pass, set before kill-rate measurement: tune from data.")),
                ("discord_invite_url", new Property<string>("discord.gg/BmFZs6N97J", "(Shadowgain 037) The Discord invite shown by the in-game @discord command and the login greeting. A DIAL rather than a literal because Discord invites can be revoked or expire, and a dead link in a login greeting is worse than no link - this way it is fixed with one command instead of a rebuild and restart. Keep it CP1252-safe: it is sent as chat text to a 1999 client")),
                ("multibox_ip_overrides", new Property<string>("", "(Shadowgain 044) Per-IP concurrent session limits, as ip=N pairs separated by semicolons, e.g. '73.1.2.3=-1;24.4.5.6=2'. -1 means unlimited for that IP; a positive N means exactly N. This is the per-IP NUMBER that ACE has no native equivalent for - its AllowUnlimitedSessionsFromIPAddresses is all-or-nothing, so a household that should get 2 could only be given unlimited. Edited with the Admin-only /sg-multibox command, which resolves a CHARACTER NAME to an IP so nobody has to type or even know one. NOT settable from /sg-dial, which is Advocate - self-exemption would defeat the cap")),
                ("discord_inbound_prefix", new Property<string>("[Discord] ", "(Shadowgain 033) Marker prepended to the speaker name on Discord -> game lines, so an inbound message can never be mistaken for a player standing next to you. WIRE-SAFE VALUES ONLY, same rule as progression_marker_prefix: names are encoded CP1252 by WriteString16L and the length prefix counts CHARACTERS, so a non-CP1252 glyph would desync the packet rather than just render wrong. The default is pure ASCII and always safe")),
                ("content_folder", new Property<string>("Content", "for content creators to live edit weenies. defaults to Content folder found in same directory as ACE.Server.dll")),
                ("dat_older_warning_msg", new Property<string>("Your DAT files are incomplete.\nThis server does not support dynamic DAT updating at this time.\nPlease visit https://emulator.ac/how-to-play to download the complete DAT files.", "Warning message displayed (if show_dat_warning is true) to player if client attempts DAT download from server")),
                ("dat_newer_warning_msg", new Property<string>("Your DAT files are newer than expected.\nPlease visit https://emulator.ac/how-to-play to download the correct DAT files.", "Warning message displayed (if show_dat_warning is true) to player if client connects to this server")),
                ("popup_header", new Property<string>("Welcome to Asheron's Call!", "Welcome message displayed when you log in")),
                ("popup_welcome", new Property<string>("To begin your training, speak to the Society Greeter. Walk up to the Society Greeter using the 'W' key, then double-click on her to initiate a conversation.", "Welcome message popup in training halls")),
                ("popup_welcome_olthoi", new Property<string>("Welcome to the Olthoi hive! Be sure to talk to the Olthoi Queen to receive the Olthoi protections granted by the energies of the hive.", "Welcome message displayed on the first login for an Olthoi Player")),
                ("popup_motd", new Property<string>("", "Popup message of the day")),
                ("server_motd", new Property<string>("", "Server message of the day"))
                );
    }
}
