# 任务奖励回归测试

[English](reward-regression.md) | 简体中文

`scripts/RewardRegression` 是无需游戏资源的任务奖励发放回归测试，同时验证保证奖励持久化的保护机制。它通过生产路径 `GameData` 注入合成任务与奖励，使用真实的 `MissionManager` 与 `InventoryManager` 连接临时 SQLite 数据库，并通过独立连接读回数据行；不使用资源缓存、网络或客户端。

在仓库根目录运行：

```sh
dotnet run --project scripts/RewardRegression/RewardRegression.csproj -c Release
```

预期输出为 `Reward regression checks: 53, failures: 0`。该测试已加入 `scripts/verify-security.py`。

## 被测行为

正常完成任务时，子任务的 `SubRewardID` 物品过去会被发放两次：一次在子任务结束时，另一次在主任务遍历 `SubRewardList` 时。`MissionData.PaidSubRewardIds` 现在记录本轮中已发放物品的子任务。先到达该条目的一方发放并记录，另一方只在通知中列出物品。`Finish` 状态不能证明已发放（`unlockall`、强制关闭主任务和登录规范化都会在不发放的情况下写入该状态），因此不会据此回填记录。

`DatabaseHelper.HoldFlush(uid)` 包住“发放物品”和“写入记录”两步。UID 被保护期间，周期性刷盘会跳过它（并在一秒内重试），`SaveUidData` 与 `UpdateInstancesAtomically` 在所有锁之外等待释放，`SaveDatabaseType` 跳过背包与任务数据行。`SaveUidData` 现在与周期性刷盘一样，用一个事务写入该 UID 的全部数据行。若奖励中的装备或遗器不能全部放入背包，则整条奖励都不发放也不记录，避免之后重复发放部分奖励。

## 覆盖范围

- T1-T12：正常、直接、混合与从未接受的完成方式；孤立条目；`CloseSatisfiedMainMission`；星琼；重放教程；`MissionRewardScNotify` 与 `SubMissionRewardScNotify` 的物品列表（与修复前一致）；`GetItem` 计数；`unlockall`。
- 主任务重复完成、重接受与移除（记录按轮次清除）。
- 背包已满与部分发放。
- 一次发放进行到一半时启动另一次发放。
- 发放途中强制刷盘，永远不会持久化“有物品无记录”或“有记录无物品”的状态。
- 发放途中启动的 `SaveUidData`（登出、重置、GM 命令）与 `UpdateInstancesAtomically` 会等待发放结束，再一并写入，且不会死锁。
- 事务之前、事务之中（写入失败时两行一并回滚，周期刷盘与 `SaveUidData` 均验证）与事务之后的崩溃，并在每种情况后重新加载。
- 持续刷盘期间发放 40 轮奖励。
- 记录出现之前的旧存档：补回列、空记录视为空，升级时已在进行的任务可能对旧版本已发放的子任务多发一次（不会丢失）。

## 未覆盖

- 客户端对通知的显示；官方 `MissionRewardScNotify` 的内容尚未确认。
- 官方游戏是否真的发放 `SubRewardList` 条目。
- `CustomValueReward` 备选奖励（独立问题）。
- 同一账号的两条真实连接。
- 主任务在奖励发放前已被较早的刷盘标记为 `Finish`：该状态一直是先于发放写入的。
- MySQL（本测试使用 SQLite）。
