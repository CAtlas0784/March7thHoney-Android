# Our Wondrous Journey (ChallengeHoriz)

English | [简体中文](challenge-horiz.zh-CN.md)

## Where to play

Open **Interastral Peace Guide → Treasures Lightward → Our Wondrous Journey** and select the current theme. Complete Trial of Equilibrium Part Three (`4020103`). The normal guide also requires story mission `1054804`. Before reaching that point, eligible accounts of level 21 or above can use Finality's Vision through package `150138` if the trial has been completed.

Follow guide mission `8050100` to the marked location on floor `20581001`. Investigate the broken die and finish both dialogues. Interact with the entrance to choose a difficulty, create a squad and select the opening blessing. Pick a node, deploy a team, then attack the monster in the node's scene. After the battle, choose a blessing when offered and return to the map. Finish the run to save the score before claiming regular and color rewards.

| Entry | Client data |
| --- | --- |
| Guide | `GuideChallengeTab` 1006 and `GuideChallengeData` 40001 |
| Destination | `GotoConfig` 6425 → entrance 2058103, map marker 2119, package 150138 |
| Group activation | Client groups 253 and 254 carry guide steps 805010001 and 805010002. The last talk sets `FSV_ChallengeHorizEntry` to 1. |
| Permanent entrance | Server group 235, prop 300001 and NPC 400001 on floor 20581001. Module 5016402 controls the guide. |
| Node scene | Entrance 3015001, floor 30150001, group 14, monster 200001. Leave returns through entrance 2058103. |

The supplied 4.8.51 hot activity tables advertise the challenge overview and the resident module. They contain no standalone panel 50168. The guide and map are the usable routes.

## Rules and saved state

`Config/Custom/ChallengeHoriz.json` supplies group 4001, the maps, node challenges, targets and blessings that the binary cache omits. The server uses the latest configured group. A client update needs matching stage, monster and reward data.

| Map | Squad size | Layout | Maximum stars per track |
| --- | --- | --- | --- |
| 101 | 8–12 | 1001 | 4 |
| 102 | 12–16 | 2001 | 6 |
| 103 | 16–20 | 3001 | 8 |
| 104 | 24–32 | 4001 | 12 |

- The squad may contain an offered trial or one friend's published support. An avatar's base ID counts once across paths, trial and support versions. The owner gets a seasonal loan record. Repeat use of the same helper by the same borrower costs no extra loan. Borrowing checks and updates share the same lock.
- Each character can take part in two distinct nodes. Each additional four squad members above the minimum grants another opening blessing. Complete a non-final node to earn another blessing. The client offers three candidates and up to three refreshes in the current configuration.
- Preflight and entry check the same prerequisites, roster, appearance quota and saved equipment conflicts. The client leaves the team out of both requests when it equals the one saved for the node, and the server then uses the saved team. A completed node can be replayed with another team directly; its earlier result is cleared once the new team has entered. A rollback removes the selected nodes and descendants, their appearances and earned blessings. An invalid request leaves the route intact.
- Finishing a run sends the new history and the end of the run before the reply. The client closes the map on that notify and opens the final settlement on the reply; the opposite order closes the map while the settlement window loads and freezes the client.
- A replay can be compared with the saved score. Keeping the new score preserves the node's original blessing. Branch alternatives on map 104 share one star slot. The three final trials each have their own slot.
- Round and rage ceilings require victory. Wave and score thresholds can remain achieved after a loss. The server uses the dedicated battle counters and the challenge target list. Omitting a rage target grants no rage star.

## Rewards and quest links

The two reward lines are 2000 for regular stars and 2100 for color stars. A claim pays all eligible unpaid rows on the requested line. Each response preserves the item breakdown by threshold. Claims, balances and stacks commit in one transaction. Invalid or missing rows leave the whole request unpaid. The final color row `102424` has no item contents in this release. Its receipt still counts because the permanent badge is awarded on settlement.

The current theme awards badge `230800` at twelve regular stars and `230801` at twelve color stars. The limited badge is available only while group 4001 and module `5016401` are active, with expiry taken from that module. Open-ended schedules are capped below the client's permanent timestamp. The permanent badge remains in the shared [challenge badge snapshot](challenge-chief.md).

The saved regular count can satisfy pass quest `2000501` at eight stars and the Arbitration prerequisite `2200510` at nine. Quest `3000142` for Lynx accepts two Journey stars or the recorded second Pure Fiction floor. A later login or mission check can recover these backtrackable conditions. Claiming the quest reward remains a separate operation.

## Verification and rollback

Run [LoginSceneRegression](../testing/login-scene-regression.md) with the matching cache. `ChallengeHorizRegression.cs` exercises the story entrance, map snapshots, squad and support checks, the blessing queue, scene attacks, replay decisions, rollback, both reward tracks, badges and SQLite persistence. The full paths use the smallest and largest maps. Combat statistics are supplied to the real server handlers. Actual client UI timing, navigation, AI, combat balance and animation still need a client session.

The existing `PlayerChallengeHoriz` save format is unchanged. Stop the server and back up the executable, configuration and database together before deployment. To roll back, stop the server and restore that set. The database restore also rolls back later claims and inventory changes.
