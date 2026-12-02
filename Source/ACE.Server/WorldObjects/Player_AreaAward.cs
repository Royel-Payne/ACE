using System;
using System.Collections.Generic;
using System.Globalization;

using ACE.Server.Managers;

namespace ACE.Server.WorldObjects
{
    partial class Player
    {
        private static string areaAwardCacheKey;
        private static Dictionary<ushort, double> areaAwardCache = new Dictionary<ushort, double>();
        private static readonly object areaAwardLock = new object();

        /// <summary>
        /// Shadowgain 233: the end-game hunting ladder, as a per-area multiplier on skill, attribute and kill-luminance
        /// gain, by the landblock the player stands in.
        ///
        /// WHY BY AREA, NOT BY MONSTER. Matron Hive and Egg Orchard spawn the SAME Olthoi weenies (31007/31008), so
        /// nothing on the monster can tell them apart, and Chris wants the Hive (and Creepy Canyons) left exactly as
        /// they are while Egg Orchard pays more. Measured 2026-12-01: 94% of all epic/legendary drops in 11 days came
        /// from the Hive's level-185 Olthoi, characters at 220+ included, and the tier-8 areas above it were empty.
        /// The ladder (Chris's order): Frozen Valley, Graveyard, Neftet = Tou-Tou, Viridian Rise, each paying more
        /// than the rung below; Dark Isle and Vissidal placed; colosseums below a real hunting area of their level.
        ///
        /// FORMAT (area_award_multipliers): `name=mult:lb,lb,lb;name=mult:XXYY-XXYY;...`. Landblocks are 4 hex digits
        /// (X then Y), a range is the rectangle of landblocks between two corners. Names are labels only. The first
        /// area listing a landblock wins. Anything unlisted, or the whole thing with area_award_enabled off, is 1.0.
        /// Parsed once per distinct string and cached; a malformed entry is skipped, never fatal.
        /// </summary>
        public double GetAreaAwardMultiplier()
        {
            if (!PropertyManager.GetBool("area_award_enabled").Item)
                return 1.0;

            var location = Location;
            if (location == null)
                return 1.0;

            var map = AreaAwardMap(PropertyManager.GetString("area_award_multipliers").Item);
            return map.TryGetValue((ushort)(location.Landblock), out var mult) && mult > 0 ? mult : 1.0;
        }

        private static Dictionary<ushort, double> AreaAwardMap(string spec)
        {
            spec ??= "";
            lock (areaAwardLock)
            {
                if (spec == areaAwardCacheKey)
                    return areaAwardCache;

                var map = new Dictionary<ushort, double>();
                foreach (var area in spec.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    var eq = area.IndexOf('=');
                    var colon = area.IndexOf(':');
                    if (eq < 0 || colon < eq)
                        continue;
                    if (!double.TryParse(area.Substring(eq + 1, colon - eq - 1), NumberStyles.Float, CultureInfo.InvariantCulture, out var mult))
                        continue;

                    foreach (var item in area.Substring(colon + 1).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                    {
                        var dash = item.IndexOf('-');
                        if (dash < 0)
                        {
                            if (ushort.TryParse(item, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var lb))
                                map.TryAdd(lb, mult);
                            continue;
                        }
                        if (!ushort.TryParse(item.Substring(0, dash), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var a)
                            || !ushort.TryParse(item.Substring(dash + 1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var b))
                            continue;
                        int x0 = Math.Min(a >> 8, b >> 8), x1 = Math.Max(a >> 8, b >> 8);
                        int y0 = Math.Min(a & 0xFF, b & 0xFF), y1 = Math.Max(a & 0xFF, b & 0xFF);
                        for (var x = x0; x <= x1; x++)
                            for (var y = y0; y <= y1; y++)
                                map.TryAdd((ushort)((x << 8) | y), mult);
                    }
                }

                areaAwardCacheKey = spec;
                areaAwardCache = map;
                return map;
            }
        }
    }
}
