# worlddb-staging

World-DB files under test on sg-test only. `deploy.sh` syncs `shadowgain/worlddb/` to LIVE wholesale and ACE
applies every `*.sql` under Content on startup, so a file still being tuned must NOT sit in `worlddb/`.

To test: `scp` the file into sg-test's `~/shadowgain/Content/shadowgain/` and restart `sg-server`.
To ship: set the final knobs, `git mv` it into `worlddb/`, and deploy per DEPLOY.md.

- `010-egg-orchard-density.sql` (Task 234): the three copies as level tiers - EO stock (159, 240 s, level 140), East +1/180 s/
  level 180 (own link generator 900235), West +3/120 s/level 200.
- `011-matron-hive-east-retail-layout.sql` (Task 234): Matron Hive East back to the normal layout from stock GDLE's spawn
  map (182 Slayers/Slashers on a 3-min linkable generator) instead of ACE-World's invasion-event generators (~414).
  Generated from GDLE JSON. West/North/South hives (lower tiers) untouched pending Chris.
