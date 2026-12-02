# worlddb-staging

World-DB files under test on sg-test only. `deploy.sh` syncs `shadowgain/worlddb/` to LIVE wholesale and ACE
applies every `*.sql` under Content on startup, so a file still being tuned must NOT sit in `worlddb/`.

To test: `scp` the file into sg-test's `~/shadowgain/Content/shadowgain/` and restart `sg-server`.
To ship: set the final knobs, `git mv` it into `worlddb/`, and deploy per DEPLOY.md.

Empty: 010 (Egg Orchard tiers) and 011 (Matron Hive East retail layout) shipped with Task 234.
