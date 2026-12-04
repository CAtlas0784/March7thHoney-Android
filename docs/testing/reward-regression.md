# Mission reward regression

English | [简体中文](reward-regression.zh-CN.md)

`scripts/RewardRegression` is a resource-free regression for mission reward payouts and for the persistence guard that keeps them durable. It seeds synthetic missions and rewards through the production `GameData` path, runs the real `MissionManager` and `InventoryManager` against a temporary SQLite database, and reads the rows back through a separate connection. No resource cache, network or client is used.

Run it from the repository root:

```sh
dotnet run --project scripts/RewardRegression/RewardRegression.csproj -c Release
```

Expect `Reward regression checks: 53, failures: 0`. The suite is part of `scripts/verify-security.py`.

## The behaviour under test

A normal completion used to credit a sub-mission's `SubRewardID` items twice: when the sub ended, and again when its main iterated `SubRewardList`. `MissionData.PaidSubRewardIds` now records each sub whose items were credited in the current run. Whoever reaches an entry first pays it and records it; the other only lists the items in its notify. `Finish` is not evidence of a payout (`unlockall`, a forced main close and the login normalisation all write it without paying), so the record is never backfilled from it.

`DatabaseHelper.HoldFlush(uid)` brackets the credit and the record. While a UID is held, the periodic flush defers it (and retries within a second), `SaveUidData` and `UpdateInstancesAtomically` wait for the release outside every lock, and `SaveDatabaseType` skips the inventory and mission rows. `SaveUidData` now writes all of a UID's rows in one transaction, as the periodic flush already did. A reward whose equipment or relics do not all fit in the inventory is not credited at all and is not recorded, so a later payout cannot pay a partial grant twice.

## Covered behaviour

- T1-T12: normal, direct, mixed and never-accepted completions; orphan entries; `CloseSatisfiedMainMission`; Jade; replayed tutorials; the item lists of `MissionRewardScNotify` and `SubMissionRewardScNotify` (equal to the unfixed code's); `GetItem` counting; `unlockall`.
- A repeated main completion, re-accept and removal (the record is cleared per run).
- Full inventory and partial grants.
- A payout started while another is half done.
- A flush forced in the middle of a payout never persists the items without the record, or the record without the items.
- `SaveUidData` (logout, reset, GM commands) and `UpdateInstancesAtomically` started in the middle of a payout wait for it and then write both together, with no deadlock.
- A crash before the transaction, during it (a failing write rolls back both rows, for the periodic flush and for `SaveUidData`) and after it, each followed by a reload.
- Continuous flushing while 40 runs are paid.
- Saves written before the record existed: the column is added back, a null record counts as empty, and a mission in flight at the upgrade may be paid one extra time for a sub the old build had already paid (never a loss).

## Not covered

- Client rendering of the notifies; the official content of `MissionRewardScNotify` is unconfirmed.
- Whether the official game pays `SubRewardList` entries at all.
- `CustomValueReward` alternatives (a separate issue).
- Two real connections of the same account.
- A payout whose main was already marked `Finish` by an earlier flush before its rewards were credited: the status is written before the payout, as it always was.
- MySQL (the suite runs on SQLite).
