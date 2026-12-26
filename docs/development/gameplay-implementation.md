# Gameplay Development Progress Tree

English | [简体中文](gameplay-implementation.zh-CN.md)

[Multilingual Name Mapping](gameplay-name-map.md)

Legend:
- [x] Implemented (core flow works)
- [ ] Not completed / not fully wired

- [x] Login & Session
  - [x] Account login
  - [x] Key exchange and session bootstrap
  - [x] Auto-register (when enabled)

- [x] Player Core
  - [x] Base profile sync
  - [x] Level/EXP/stamina baseline logic

- [x] Inventory & Items
  - [x] Add/remove/use item
  - [x] Relic / Light Cone inventory operations
  - [x] Sync pipeline (with ongoing edge-case fixes)

- [x] Character System
  - [x] Character obtain / level / promotion
  - [x] Skill tree unlock/upgrade
  - [x] Multi-path processing

- [x] Team Setup
  - [x] Switch lineup
  - [x] Deploy/undeploy avatars

- [x] Combat Core
  - [x] Enter battle
  - [x] Settle and result sync

- [x] World Scene
  - [x] Scene switch/reload
  - [x] Basic entity/prop interaction

- [x] Social Core
  - [x] Mail
  - [x] Friend
  - [x] Chat/Message
  - [x] Player board / phone basics

- [x] Warp/Gacha
  - [x] Warp request/result
  - [x] Basic pool/data support

- [ ] Missions & Quests
  - [ ] Mission full edge coverage
  - [ ] Quest special conditions
  - [ ] StoryLine branch completeness

- [x] Challenge Modes
  - [x] Challenge (FH/PF/AS family)
  - [x] Anomaly Arbitration
  - [ ] Combat Tutorial full feature coverage

- [ ] Simulated Universe Family
  - [ ] Base 
  - [ ] Divergent Universe 
  - [ ] Unknowable Domain 

- [ ] Currency War
  - [x] Core match flow
  - [x] Shop buy/refresh/sell baseline
  - [x] Orb use baseline
  - [ ] Full parity for all edge rules

- [ ] Event Modules
  - [ ] Activity umbrella full coverage
  - [ ] Aetherium Wars
  - [ ] Embers Collection
  - [ ] Permanent Chronicle
  - [ ] Fate
  - [x] [Critter Pick](space-zoo.md) breeding, investigations, photography and research rewards
  - [x] [Clockie: Dreamjoy Memoir](clock-park.md) scripts, branching endings and filming challenges
  - [x] [Starlit Homecoming](player-return.md) login bonuses, trials, bonus drops and reward choices
  - [x] [Planar Ornament Extraction](planar-ornaments.md) saved builds, boss fights and quick extraction
  - [x] [Saga of Primaveral Blade](sword-training.md) training, exams, restore and route settlement
  - [x] Cosmos in a Box, Track Photo, Morning Starlight, Music Rhythm and Limao News. See [Activity entrances and prerequisites](activity-access.md)
  - [ ] Party Car
  - [ ] Cat Cake Catch
  - [ ] RollShop
  - [ ] MapRotation
  - [ ] Clockie Trick
  - [ ] TreasureDungeon / Raid complete flow

- [x] Project-specific Extensions
  - [x] Muip API (`/muip/*`)
  - [x] Freesr sync API (`/sr-tools`, `/sr-tools-export`)
  - [x] Extended admin commands (`/json`, `/grid`, `/calyx`, `/spawn`, etc.)
    - [x] `/spawn`: runtime monsters/props near a player, with an optional custom battle (`s`/`lv`/`hp`, MonsterConfig waves split by `/`, `|` or `\`); ordinary world and story scenes only, never saved, never advances missions

## Gameplay commands and data

These commands use the server's existing target selection and permissions. An administrator can append `@UID` to select an online player.

| Command | Permission | Effect |
| --- | --- | --- |
| `/activity [name]` | Public | List entry routes and prerequisites for this account. Does not move the player, accept tasks or consume items. |
| `/energy plus`, `/energy pro`, `/energy max` | `command.give` | Start the next endgame challenge at 60%, 75% or 100% energy. Failed entry leaves the request pending. A three-stage challenge keeps the selected ratio across stages. Logging out clears an unused request. |
| `/re hdhy`, `/re mrhy`, `/re xgxs`, `/re yxzc [period]`, `/re all` | `command.clear` | Clear records for Memory of Chaos, Apocalyptic Shadow, Pure Fiction, Anomaly Arbitration or all four. Leave combat and challenges first. Claimed rewards stay claimed. |
| `/grid dl <level>` | `command.grid` | Set the starting enemy difficulty of the next run to 70–200. All chapters need that level in their tables. The override becomes part of the run snapshot after a successful start. |
| `/set <avatarID|all> plus [on|off]` | `command.avatar` | Toggle ExRank on owned paths without consuming materials. The default is on. The batch guard covers `all`. |
| `/clear <itemID>` | `command.clear` | Clear the selected stack or removable currency. Characters, light cones, relics and progression counters are excluded. |
| `/build <avatarID>`, `/build team`, `/build all` | `command.relic` | Equip the relics of `Config/Custom/RelicBuild.json` on one owned avatar path, the current lineup or every owned path: the first recommended sets and main stats at the maximum level, with nine substat rolls of the highest quality. Relics worn before stay in the inventory. Identical relics are reused. |
| `/relic … -max` | `command.relic` | Give each substat its highest roll quality while keeping its roll count. |
| `/avatar del <avatarID> --dry-run` | `command.avatar` and `command.remove` | Preview the same removal as `/remove avatar`. Replace `--dry-run` with `confirm` to delete the character, release equipment and repair lineups. The Trailblazer and the last playable character are protected. |

### Settings and version compatibility

- The shared auto-lock switch for high-rarity light cones and relics defaults to on in old saves. Only newly acquired items are affected. `Config/Custom/AvatarEnergy.json` supplies maximum SP for ordinary avatars. Saves use a ratio from 0 to 10,000. Special energy bars, unknown avatars and GridFight keep that scale in packets.
- `Config/Custom/GridFightRuntime.json` accepts `BossStarsByChapter`, three star counts from 1 to 4. The shipped values are 2, 3 and 3. A missing setting or unavailable HP group falls back to two stars. For verified 4.7.55 resources only, `Path.ResourceVersion` set to `4.7.55` applies the 200/260 Phainon kindling row for three-star four-cost roles. The server protocol version stays unchanged.
- Nameless Honor reads the optional `BattlePassConfig.json`, `BattlePassLevel.json` and `BattlePassWeekConfig.json` from the configured raw Excel directories on either startup path. Use the matching reward and item tables. The highest config ID selects the period. Missing tables disable the pass. Item 52 grants EXP. Free and entitled first-tier fixed payouts support stackable materials, ordinary consumables and the three basic currencies. Unsupported rewards fail the whole request. Direct level purchases, optional rewards and the second premium track are unavailable. The verified notification mask covers levels 1–64. The database records claims above 64 too.
- Before deploying, stop the server and back up the database, configuration and previous executable together. Startup creates the `BattlePass` table. The settings and run snapshots append optional fields. To roll back, stop the server and restore the matching backup, including the database. Older programs may reject the extended save blobs. No resource cache replacement is required.
