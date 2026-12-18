# 《遗忘：隙光》存档版本说明与迁移样本（C06 / 3.7）

本文说明用户数据目录里的进度、设置与阅读偏好文件如何带版本、如何升级和恢复，以及在异常路径上如何保证**可恢复或明确拒写，不覆盖原件**。实现位于：

- 进度存储封装：`game/Assets/Shards/Game/Progress/ProgressFormat.cs`、`ProgressStore.cs`
- 进度业务形状与恢复：`game/Assets/Shards/Game/Save/CrossingProgress.cs`
- 局内断点：`game/Packages/com.shards.core/Runtime/Run/CrossingCheckpoint.cs`
- 控制器接线：`game/Assets/Shards/Game/Flow/JourneyController.cs`
- 设置与阅读偏好：`game/Assets/Shards/Game/Settings/SettingsStore.cs`、`ReadingPreferences.cs`

## 1. 文件与版本层级

| 文件 | 位置 | 版本字段 | 当前支持 | 更高版本的处理 |
|---|---|---|---|---|
| `progress.json` | 用户数据目录 | 外层信封 `storageVersion`；内层业务 `schema`（旧档为顶层 `version`） | 外层 `storageVersion=2`；业务 `schema=2`（WP-03 局外资产）；旧业务形态 `version=1`（无信封）与 `schema=1`（旧信封）均可读并迁移 | 读为 `Incompatible`，只提示兼容限制，不改写、不归档、不建空档 |
| `settings.json` | 用户数据目录 | 顶层 `version` | `2`（WP-21 起加色觉/闪烁/后处理/按住切换四项；`1` 旧档可读并迁移）；缺版本或缺失项按默认值读取 | 读为 `UnsupportedVersion`（只读保留原件，本次改动不写盘） |
| `reading.json` | 用户数据目录 | 顶层 `version` | `1` | 与设置同一套 `SettingsStore` 版本保护 |
| 备份与归档 | 与主文件同目录 | 进度：`.bak`、`.v1.`、`.damaged.`、`.incompatible.`；设置/阅读偏好/键位：`.legacy.`、`.damaged.` | 内容寻址保留，不自动清理 | 未知版本只归档为不可恢复原件（设置未来版本不归档） |

### 1.1 进度存储信封（storageVersion 2）

`ProgressFormat.Encode` 生成单行 JSON 信封：

```json
{"storageVersion":2,"sha256":"<Base64(SHA256(UTF8(payload)))>","payload":"<原始业务JSON字符串>"}
```

- `payload` 是字符串而不是对象：原样保留日期、浮点数、大种子和中文，不让 JSON 反序列化重写载荷。
- `sha256` 对 `payload` 的 UTF-8 字节计算；解码时先校验长度/哈希再交给业务校验器。
- 文件可带 BOM；解码时剥离。JSON 解析使用 `DateParseHandling.None`，重复属性名和尾随内容都判损坏。
- 外层 `storageVersion` 必须是整数 `2`；缺失时按旧档处理（要求顶层整数 `version=1`）；其他整数或类型不匹配读为 `Incompatible`。

### 1.2 业务载荷（schema 2，WP-03 起）

当前业务形状：

```json
{
  "schema": 2,
  "profile": {
    "settledRuns": ["cx-..."],
    "lastOutcome": "Victory",
    "storyState": "{\"version\":1,...}",
    "growthCoins": 34,
    "unlocks": ["unlock.world.ukiyo"],
    "milestones": ["reach.layer2"],
    "talents": { "talent.edge": 1 },
    "codexSeen": ["enemy.fluff"],
    "codexDiscovered": ["world.pastoral", "combo.frostfire"],
    "codexCombinations": ["combo.frostfire"],
    "history": [ { "runId": "fj-...", "outcome": "Death", "character": "knight", "seed": 123, "version": "1.0.0", "build": {} } ],
    "pendingSettlement": null
  },
  "checkpoint": null
}
```

- `profile` 原有字段：唯一结算去重记录（`settledRuns`）、上次结果与跨局叙事状态。
- WP-03 新增字段全部可选：`growthCoins`（局外成长币余额）、`unlocks`（已购/已领取解锁键）、`milestones`（`reach.layer2` 等里程碑）、`talents`（永久天赋等级）、`codexSeen`/`codexDiscovered`/`codexCombinations`（图鉴与指定组合登记）、`history`（最近 20 局摘要，超限移出最早）、`pendingSettlement`（两阶段结算的待处理记录）。
- **旧档迁移**：业务 `schema=1` 的旧信封与裸 `version=1` 旧档都能直接读取，缺的新字段按空值/0 处理；读取阶段不改写原件，下一次正常保存（过门、结算、解锁等）时才以 `schema=2` 写出并保留全部旧字段。合并说明见 §6。
- **未来版本**：业务 `schema>2`（例如 3）或外层 `storageVersion!=2` 读为 `Incompatible`，原件、备份与归档都不动，界面提示兼容限制。
- **两阶段结算**：局终先原子写入 `pendingSettlement`（同时清空 `checkpoint`，已结束局不可继续战斗），再原子入账余额/历史/图鉴/里程碑并清空 `pendingSettlement`；任一步中断重启后，`Open` 会自动幂等完成同一笔待处理结算，同一 `runId` 绝不重复入账。
- `checkpoint`：两层样局断点 `CrossingCheckpoint`，含 `RunId`、`Seed`、`RoomIndex`、`IsCrossing`、`Phase`、`Outcome`、`History`、`Doors`、`DoorHistory`、`Reward`、`Build`、`RoomsCleared`、`ElapsedSeconds`、`Kills`、`EliteDoorOffered`、`RestPointUsed`、`CombatRandom`，以及可选扩展 `StoryState`、`Trade`。旧断点缺少可选字段时按默认读取。
- 业务校验除形状外，还会用一次性内存构筑在内容数据上实际重放断点（`CrossingCheckpoint.Restore`）；校验只读，不入账、不发奖、不改场景。业务校验返回 `Invalid` 判损坏，返回 `Incompatible` 判版本/配置不兼容。

### 1.3 旧业务形态（无信封 version=1）

旧版进度是直接写入的裸契约（无 `storageVersion`/`sha256`/`payload`），顶层带 `version:1`，形状与当前 `profile`/`checkpoint` 兼容。读取时：

1. `ProgressStore.Load` 返回 `Ready` 且 `IsLegacy=true`；`Save` 会被 `Blocked`，禁止直接覆盖。
2. `CrossingProgress.Open` 检测到旧档后自动调用一次 `Restore`：先按内容哈希把原始字节归档为 `progress.json.v1.<hash>`，再把同一份载荷包成 `storageVersion=2` 信封。载荷逐字保留，不重写金额、装备、种子或叙事字符串。
3. 升级写盘失败（目录只读、文件被锁等）时保留旧档原样，控制器显示“存储暂时不可用”并允许重试；不会丢弃旧档。

## 2. 写入协议与不覆盖原件规则

`ProgressStore.Commit`（`Save`/`Restore`）与 `RestoreArchive` 的提交点只有同目录的原子移动/替换：

1. 先取同目录独占锁 `progress.json.lock`（`FileShare.None`），再重新读取当前磁盘状态与读凭据指纹；发现别的写入者已改动时返回 `Changed`，不覆盖。
2. 需要轮换旧主档时先按 `.bak` 当前状态处理：旧版备份转存 `.v1.<hash>`、损坏备份转存 `.damaged.<hash>`、未知版本备份转存 `.incompatible.<hash>`；有效备份才允许随新主档换代。
3. 新内容先写完整到 `progress.json.tmp`（`FileMode.Create` + `Flush(true)`），再在同目录 `File.Move`（空槽）或 `File.Replace(staged, main, previous)`（已有主档，`previous` 为 `.bak` 或损坏副本）。
4. 绝不先删旧档，也绝不提升上次中断留下的 `.tmp`。读取只认 `progress.json` 与 `.bak`；`.tmp` 只有下一次成功提交时才会被覆盖重写。
5. 归档文件名由内容哈希寻址，同一份原件重试会复用同一归档；已有归档字节不符时抛错，不覆盖成另一种内容。

存储结果枚举与含义：

| 结果/状态 | 含义 | 是否改盘 |
|---|---|---|
| `ProgressWrite.Saved` | 已原子提交新状态 | 是（仅提交点） |
| `Blocked` | 当前读凭据不允许此操作（旧档直写、有效档保存、备份未确认、未知版本等） | 否 |
| `Changed` | 磁盘已被并发写入者更新，需要重新读取 | 否 |
| `Invalid` | 载荷未通过编码/业务校验，或归档标识不可恢复 | 否 |
| `Unavailable` | 目录/文件不可写、被占用等 IO 失败 | 否（保持已提交文件） |
| `ProgressStatus.Backup` | 主档坏或暂时读不了，但备份有效；只读查看，必须显式 `Restore` 才取代主档 | 否 |
| `ProgressStatus.Damaged` | 主备均不可用/损坏；不猜测进度，只能显式选择可恢复旧档（若有） | 否 |
| `ProgressStatus.Incompatible` | 未来存储版本或业务版本/配置不兼容 | 否，原件与备份都不动 |
| `ProgressStatus.Unavailable` | 当前无法读取 | 否 |

### 2.1 设置文件

- 设置带 `version:2`（WP-21 起；旧 `version:1` 可读并迁移），阅读偏好仍带 `version:1`，共用 `SettingsStore` 的“先写 `.tmp` 再 `File.Replace`”写入方式。WP-21 新增四项：`colorVision`（off/protanopia/deuteranopia/tritanopia）、`flashStrength`、`postProcessStrength`、`holdToToggle`；旧设置缺这四项时按默认值（off／1／1／false）读取。
- 缺失或类型不对的设置项按默认值读取，其余项照常生效；内存范围由 `GameSettings.Apply` 收束，不因个别坏项丢弃整份设置。
- 损坏（非 JSON、非对象）时恢复默认设置并按既有设计 D20 用默认设置重置坏文件（仅重置设置，不触碰进度文件）；重置前先按内容哈希把损坏原件归档为 `<文件名>.damaged.<hash>`，原件字节不会直接丢失。
- 旧版本设置（缺失 `version` 或 `version` 小于当前支持版本）照常读取已知项、缺项用默认值；首次读取不改写文件。保存升级到当前 `version` 前，先把旧版原始字节归档为 `<文件名>.legacy.<hash>`，再以当前版本写出完整字段。该规则对 `settings.json`、`reading.json` 与键位文件共用，均在 `SettingsStore` 内完成。
- 未来版本（如 `version:99`、非整数版本）或读不到原件时进入只读状态：界面明确警告，任何修改都不写盘，原件保留，也不产生归档。
- 进度文件读写不触碰 `settings.json`/`reading.json`；旧设置与旧进度可以共存迁移。

## 3. 异常与迁移矩阵（逐例）

| 场景 | 输入/触发 | 行为 | 原件 | 恢复/结果 |
|---|---|---|---|---|
| 模拟写入中断 | 留下半截或完整的 `progress.json.tmp`，主档/备份是上一完整状态 | 读取忽略 `.tmp`；`Load` 返回已提交状态 | 主档与备份字节不变 | 只得到上一个完整节点；下一次成功 `Save` 覆盖 `.tmp` |
| 磁盘不可写 | 主档只读、`.tmp` 或 `.lock` 被占用、目录不可写 | `Save`/`Restore` 返回 `Unavailable`（被锁路径有时为 `Blocked`）；保存退出界面显示失败与重试，保留本局可重试或取消 | 主档与备份字节不变 | 恢复权限/释放占用后重试成功；过门写入失败时继续进房但磁盘仍是上一成功节点 |
| 主档坏 | 主档 JSON 破损、哈希不符或业务校验失败，`.bak` 有效 | `Load` 返回 `Backup` 只读查看；`Save` 被 `Blocked`；界面显示“发现可用备份”，显式确认后才 `Restore` | 损坏主档原样另存 `.damaged.<hash>`；`.bak` 保持不变 | 恢复为最近好备份；备份不被轮换覆盖；恢复后可正常保存 |
| 主备均坏 | 主档与 `.bak` 都损坏/无效 | `Load` 返回 `Damaged`；不自动建空档、不自动恢复；有通过校验的旧档归档时显式选择后 `RestoreArchive`，没有可恢复旧档时只显示说明，不打开空对话框 | 主档与损坏备份都保留并转存 `.damaged.<hash>` | 可从明确选择的旧档恢复；否则保持原件并明确提示 |
| 旧设置 | `settings.json` 只有部分项/旧版本号（缺 `version` 或 `version:0`），或仅有设置而无进度 | 按缺失项默认读取并保留已读项；保存迁移到当前 `version` 前先归档原件；进度为 `Missing` 时正常建新档，不覆盖设置文件 | 首次读取不改写；保存升级时原始字节归档 `<文件名>.legacy.<hash>` | 设置继续生效并可迁移为完整当前版本 |
| 旧进度 | 裸 `version:1` 进度（可带大种子、中文装备与局内断点） | 自动升级为 `storageVersion=2` 信封并保留载荷逐字一致；旧档直写被拒；带断点样本迁移后可直接续玩 | 原始字节归档 `progress.json.v1.<hash>` | 迁移后可继续，进度/金额/装备/种子不变 |
| 未来版本 | `storageVersion` 不是 2（如 99）、业务 `schema>2`（如 3，含信封版本相同、哈希有效的封装样本）、旧形态 `version>1`，或只未来备份 | 读为 `Incompatible`；不写盘、不归档、不建空档，主菜单只提示兼容限制并隐藏继续/开局入口 | 主档/备份/未来版本原件保留 | 明确拒写，等待更新版本读取 |
| 错误配置（断点内容当前配置不可用） | 断点引用缺失模组/武器/房间内容，或样局内容配置损坏导致样局未开放 | 启动读取/业务校验判损坏或不兼容，或恢复前 `CanResumeCheckpoint` 解析布局失败；留在主菜单显示说明，不进入空房间、不弹空恢复框 | 进度与既有备份字节不变 | 保留原进度明确拒载；配置修复或更新版本后可恢复 |

## 4. 迁移样本

### 4.1 旧进度（裸 version=1）

```json
{"version":1,"profile":{"settledRuns":["cx-old"],"lastOutcome":"Victory"},"checkpoint":null}
```

预期：启动后主档变为 `storageVersion=2` 信封，`payload` 内仍是同一条 schema/旧形状数据（`settledRuns` 含 `cx-old`），同目录新增 `progress.json.v1.<hash>` 保存原始字节；设置文件不被改写。

### 4.2 当前信封（storageVersion=2，schema=2）

```json
{"storageVersion":2,"sha256":"<Base64(SHA256(UTF8(payload)))>","payload":"{\"schema\":1,\"profile\":{\"settledRuns\":[\"cx-old\"],\"lastOutcome\":\"Victory\",\"storyState\":null},\"checkpoint\":null}"}
```

预期：`Load` 返回 `Ready`；读到的业务载荷与写入时逐字一致。

### 4.3 旧设置（缺字段）

```json
{ "version": 1, "masterVolume": 0.25, "musicVolume": 0.5 }
```

预期：`masterVolume=0.25`、`musicVolume=0.5` 生效，其余设置按默认值；首次读取不改写该文件。缺 `version` 或 `version:0` 的旧版本设置在保存迁移前会把原始字节归档为 `settings.json.legacy.<hash>`，随后写出完整的 `version:2` 设置（WP-21 前的 `version:1` 设置同样升级到 `version:2` 并保留原有九项的值）。

### 4.4 未来版本进度

```json
{"storageVersion":99,"sha256":"future","payload":"{}"}
```

或未来业务版本：

```json
{"schema":3,"profile":{"settledRuns":["cx-future"],"lastOutcome":"Victory","storyState":null},"checkpoint":null}
```

或旧版 `version:2`（无信封）

```json
{"version":2,"profile":{"settledRuns":["cx-future"],"lastOutcome":"Victory"},"checkpoint":null}
```

预期：读为 `Incompatible`，主菜单提示“该进度来自更新版本，当前版本无法读取，也不会覆盖它。”；主档字节不变，不生成任何归档或新档。

### 4.5 损坏主档 + 有效备份

- `progress.json`：`{ broken`（或载荷被篡改导致 sha256/业务校验失败）
- `progress.json.bak`：有效旧信封

预期：只读查看备份，确认后恢复；损坏主档转存 `progress.json.damaged.<hash>`，`.bak` 字节保持不变。

### 4.6 配置错误断点

在有效信封的 `checkpoint.Build.ModReserve` 中加入当前内容表不存在的模组（如 `mod.missing_from_config`），或让 `Data/crossing/worlds.json` 无法解析：

预期：不进入房间且不搭建空场景，主菜单显示说明，进度与既有备份的字节/文件集合都不变；没有可恢复旧档时不打开空恢复对话框。

## 5. 验证证据与测试映射

所有用例都在隔离的临时用户目录运行，不接触真实用户数据。命令（EditMode 组合过滤同时包含 `ProgressStoreTests` 与 `SettingsMigrationTests`，当前产出 39 项；本轮结果见 §5.2）：

```powershell
pwsh tools/unity.ps1 editmode -Assembly Shards.Editor.Tests -TestFilter "ProgressStoreTests|SettingsMigrationTests"
pwsh tools/unity.ps1 playmode -TestFilter SaveRecoveryTests
pwsh tools/unity.ps1 playmode -TestFilter JourneyCrossingTests
pwsh tools/unity.ps1 playmode -TestFilter SettingsTests
```

实测结果（2026-12-17，工作树 `feat/auto-20261217-459516d7`；当时 EditMode 仅单跑 `ProgressStoreTests`）：

- EditMode `ProgressStoreTests`：23/23 通过。
- PlayMode `SaveRecoveryTests`：8/8 通过。
- PlayMode `JourneyCrossingTests`：8/8 通过。
- PlayMode `SettingsTests`：25/25 通过。
- PlayMode `Journey` 相关用例：50/50 通过。

### 5.1 独立包异常启动样本（2026-12-17，工作树 `feat/auto-20261217-459516d7` 的历史证据；本轮 2026-12-18 未重跑）

> 说明：以下 7 个样本是 2026-12-17 在旧工作树 `feat/auto-20261217-459516d7` 的独立包实跑记录，不是 2026-12-18 本轮 `feat/save-recovery-20261218` 的结果。本轮只跑 Editor/PlayMode 定向用例，未构建独立包，也未重跑这些样本。

当时在 `feat/auto-20261217-459516d7` 工作树构建 Win64 包（`pwsh tools/unity.ps1 build`，不触碰主目录产物），用 `-shardsUserDataDir` 与 `-logFile` 逐例启动到主菜单后核对文件哈希：

| 样本 | 结果 |
|---|---|
| 未来版本 `storageVersion=99` | 到达主菜单；`progress.json` 字节与文件集合不变 |
| 主备均坏 | 到达主菜单；主档与 `.bak` 字节与文件集合不变，无新增归档 |
| 旧进度 + 旧设置 | 到达主菜单；主档升级为 `storageVersion=2` 并生成 `.v1.<hash>` 归档；`settings.json` 字节不变 |
| 主档坏 + 有效备份 | 到达主菜单；只读查看，主档与 `.bak` 字节不变（等待显式确认才恢复） |
| 完整 `progress.json.tmp` + 有效主档 | 到达主菜单；主档不变，`.tmp` 未被提升 |
| 只读的旧进度文件 | 到达主菜单；主档字节不变，升级失败被拒写 |
| 样局内容损坏（`Data/crossing/worlds.json` 无法解析） | 到达主菜单；日志记录“样局未开放，仍可游玩单层”，无异常崩溃，进度按旧档迁移一次 |

用例映射：

| 验收条目 | 测试用例 |
|---|---|
| 模拟写入中断 | `ProgressStoreTests.InterruptedWriteLeavesOnlyMainAcceptedEvenIfTempIsComplete`；`SaveRecoveryTests.InterruptedWrite_CompleteTempIsNotPromotedOnRestart`；`SaveRecoveryTests.DoorWriteInterrupted_RestartRestoresLastSuccessfulRoomBeforeDoor` |
| 磁盘不可写 | `ProgressStoreTests.UnwritableStageOrBusyWriterKeepsLastCommitAndCanRetry`；`ReadOnlyPrimaryRejectsReplacementAndRetriesAfterPermissionRestored`；`UnreadableBackupBlocksRotationAndLeavesBothFilesIntact`；`JourneyCrossingTests.SaveExitFailure_Unavailable_ShowsRetryAndKeepsRun_RetrySucceeds` |
| 主档坏 | `ProgressStoreTests.CorruptPrimaryRestoresBackupOnlyAfterConfirmationAndArchivesDamage`；`UnreadablePrimaryExposesBackupOnlyAsReadAndBlocksRestoreUntilRetry`；`MissingMainRestoresSoleBackupAndFailurePreservesIt`；`JourneyCrossingTests.Backup_RequiresConfirm_RestoresOnceAndKeepsOriginals` |
| 主备均坏 | `ProgressStoreTests.BothDamagedPreserveOriginalsAndOnlyExplicitLegacyArchiveRestores`；`SaveRecoveryTests.BothDamagedWithoutArchive_ShowsNoticeKeepsOriginalsAndNoEmptyDialog`；`JourneyCrossingTests.DamagedWithLegacyArchive_RestoresSelectedArchive` |
| 旧设置 | `ProgressStoreTests.SettingsOnlyAreNeitherProgressNorOverwritten`；`SettingsTests.SettingsFileWithMissingOrInvalidEntries_UsesDefaultsForThoseEntriesOnly`；`SaveRecoveryTests.LegacyProgressWithOldSettings_UpgradesProgressAndKeepsSettings` |
| 旧进度 | `ProgressStoreTests.LegacyUpgradePreservesRawOriginalFieldsAndAllowsContinue`；`LegacyMainUpgradesEvenIfBackupIsUnknownWithoutLosingEither`；`JourneyCrossingTests.Unavailable_RetryReopensUpgradesLegacyOnce`；`SaveRecoveryTests.LegacyProgressWithOldSettings_UpgradesProgressAndKeepsSettings` |
| 未来版本 | `ProgressStoreTests.UnknownVersionsNeverBecomeNewSlotsAndAreNeverOverwritten`；`KnownMainPreservesFutureBackupBeforeRotatingIt`；`JourneyCrossingTests.Incompatible_LeavesFutureFileUntouchedAndHidesContinue`；`SaveRecoveryTests.FutureStorageVersion_LeavesEnvelopeUntouchedAndHidesContinue`；`SettingsTests.FutureVersionSettingsFile_ShowsReadOnlyWarning_AndPreservesTheOriginalFile` |
| 2.7 过门前后中断 | `SaveRecoveryTests.DoorWriteInterrupted_RestartRestoresLastSuccessfulRoomBeforeDoor`（过门提交写入失败→重启恢复房间 0 清房节点）；`SaveRecoveryTests.DoorCommitted_RestartRestoresNewRoomAfterDoor`（过门成功→重启恢复房间 1 房初节点） |
| 2.7 错误配置不给空场 | `SaveRecoveryTests.MisconfiguredCheckpointContent_KeepsProgressAndDoesNotOpenEmptyRecovery`；`SaveRecoveryTests.MisconfiguredCrossingContent_WithSavedCheckpoint_KeepsProgressAndShowsNotice` |

### 5.2 2026-12-18 存档迁移与异常恢复补测（`feat/save-recovery-20261218`）

本次只在独立工作树做存档/设置存储定向验证，不跑全量测试；结果文件晚于最后一次源码改动：

- EditMode 定向 39/39 通过：`ProgressStoreTests` 30 项 + `SettingsMigrationTests` 9 项；结果 `C:\Codes\roguelike-game\.worktrees\feat-auto-20261218-eb40c60b\artifacts\unity\editmode-results.xml`。
- PlayMode 定向 36/36 通过：`SaveRecoveryTests` 13 项、`JourneyCrossingTests` 存档分支 6 项、`SettingsTests` 设置持久化/损坏/未来版本 7 项、`ReadingPreferencesTests` 10 项；结果 `C:\Codes\roguelike-game\.worktrees\feat-auto-20261218-eb40c60b\artifacts\unity\playmode-results.xml`。

本次补齐的逐例证据：

| 场景 | 新增或补充用例 | 结论 |
|---|---|---|
| 写入中断 | `ProgressStoreTests.FirstWriteInterrupted_DoesNotCreateProgressOrPromoteTemp`、`SaveRecoveryTests.FirstWriteInterrupted_PartialTempIgnoredThenFirstSaveCreatesProgress` | 首次保存中断只留下 `.tmp`，重启读到缺档（不提升半截为进度），原件/中断现场不被改写；随后首次保存成功才生成完整主档 |
| 磁盘不可写 | `ProgressStoreTests.ReadOnlyDirectoryRejectsWritesAndRecoversAfterPermissionRestored`、`ReadOnlyDirectoryRejectsFirstWriteWithoutLeavingProgressFiles`、`SaveRecoveryTests.ReadOnlyDirectory_LegacyUpgradeRejectedWithNoticeAndRetryAfterRestore` | 真实目录 ACL 拒绝写时返回 `Unavailable`，不改主备、不留半成品；控制器显示 `journey.save.unavailable` 与重试，恢复权限后重试升级成功并保留旧档归档 |
| 主档坏（校验失败） | `ProgressStoreTests.BusinessValidationFailedPrimary_ExposesBackupAndRestoresAfterConfirm`、`SaveRecoveryTests.BusinessValidationFailedPrimary_RequiresConfirmAndArchivesDamage` | 合法信封但业务校验失败的载荷判损坏；只读暴露备份，确认前不改损坏主档/备份，确认后从 `.bak` 恢复，损坏主档归档 `.damaged.`，`.bak` 字节不变 |
| 主备都坏 | `ProgressStoreTests.BothDamagedWithoutArchive_RejectsAllWritesAndKeepsOriginals`、`SaveRecoveryTests.BothDamagedWithoutArchive_ShowsNoticeKeepsOriginalsAndNoEmptyDialog` | 无归档时 `Save`/`Restore`/`RestoreArchive` 全拒、无新增或改名文件；主菜单只显示 `journey.save.damaged`，不开放新局或空恢复框 |
| 旧版本设置/进度 | `SettingsMigrationTests.LegacySettings_AreMigratedAndOriginalBytesArchived`、`ArchiveWriteFailure_RejectsMigrationAndKeepsOriginalSettings`、`CorruptSettings_ResetDefaultsAndKeepDamagedOriginal`、`LegacyReadingPreferences_MigrateWithArchive`、`SaveRecoveryTests.LegacyProgressWithCheckpoint_MigratesAndContinuesSameRun` | 旧设置缺 `version`/`version:0` 读取生效，保存升级前归档 `.legacy.`；归档路径不可写时拒绝替换、原设置字节不变且解除阻塞后可重试；损坏设置按 D20 重置前归档 `.damaged.`；带局内断点的裸 `version:1` 进度升级为信封、载荷逐字一致并归档 `.v1.`，重启后可续玩到同一房间/种子/构筑 |
| 未来版本 | `ProgressStoreTests.FutureBusinessSchemaEnvelope_IsIncompatibleAndNeverOverwritten`、`SaveRecoveryTests.FutureBusinessSchemaEnvelope_ShowsFutureNoticeAndIsNeverOverwritten`、`SettingsMigrationTests.FutureSettings_StayReadOnlyAndAreNeverOverwrittenOrArchived` | 信封版本相同但业务 `schema>1` 判 `Incompatible`；`Save`/`Restore`/`RestoreArchive` 全拒，主菜单显示 `journey.save.future` 且无入口，原件字节与文件集合不变；未来版本设置只读且不归档 |

## 6. 边界与未覆盖项

- WP-03 起业务 `schema=2`：新增局外资产字段均可选，`schema=1` 旧信封与裸 `version=1` 旧档可读并在下次保存时迁移；未来 `schema>2` 按本规则拒绝读取并保留原件，详见 §6。
- 未来版本没有自动降级/转换器；只能等新版本读取，本版本明确拒写。
- 损坏设置会按既有设计 D20 用默认值重置该设置文件（仅重置设置），重置前损坏原件归档为 `<文件名>.damaged.<hash>`；旧版本设置升级前归档 `.legacy.`；进度文件的损坏原件始终归档保留，未来版本永不归档或覆盖。
- 本次 2026-12-18 补测只运行存档/设置存储相关定向用例，不包含全量测试、独立包实跑或真人试玩。
- 本文档的 `2.7` 过门中断与错误配置场景由控制器级 PlayMode 实测覆盖；3.7 另有独立包异常启动样本（2026-12-17 旧工作树，本轮未重跑）。3.6 的独立包实跑（战斗/复活后/重掷/替换/购买/领奖/过层处重启）不在本次范围，未重新执行。


## 6. WP-03 局外进度 schema 2 迁移与样本

- 当前进度业务 `schema=2`（外层仍为 `storageVersion=2`），`CrossingProgress.BusinessSchema=2`。
- 旧档覆盖：
  1. **v1 裸档**（`{"version":1,"profile":{...},"checkpoint":null}`）：打开时先由 `ProgressStore` 归档原始字节为 `progress.json.v1.<hash>` 并包成 `storageVersion=2` 信封；业务上由 `TryParse` 接受旧形状，下一次保存写出 `schema=2`。
  2. **v2 信封**（`storageVersion=2` + `schema=1`）：可直接读取，新增字段默认空；读取不改写，下一次保存迁移为 `schema=2`，旧 `settledRuns`/断点/金额/种子逐字保留。
  3. **未来版本**（`schema=3` 或 `storageVersion=99`）：`Incompatible`，不写盘、不归档、不建空档。
- 写入中断：
  - 普通断点/解锁/天赋写入仍是单次原子替换（`.lock` → `.tmp` → `File.Replace`），只得到完整旧状态或完整新状态。
  - 结算为先写 `pendingSettlement`（同时清 `checkpoint`）再入账；两步各自原子，打开时自动完成待处理结算，`settledRuns` 同局号去重。
- 样本与测试：`Shards.Editor.Tests.MetaProgressTests` 覆盖 v1/v2 迁移、未来 schema 拒读、待处理结算恢复与幂等；`Shards.Tests.SaveRecoveryTests` 13 项覆盖六类存档异常（其中未来业务 schema 样本由 2 更新为 3，因为 schema 2 现为当前版本）。


## 7. WP-05 复活次数可选字段

- `CrossingCheckpoint` 自 WP-05 起带可选 `RevivesLeft` / `RevivesUsed`（两个 int，可缺省）。
- 旧断点缺这两个字段按 0 读，不拒载；读取不改写原档，下一次保存写回当前值。
- 负数视为无效断点：`CrossingCheckpoint.ValidateEnvelope` 抛 `InvalidOperationException`，`CrossingProgress.StructurallyValid` 判 `Invalid`。
- 业务 `schema` 仍为 2、外层 `storageVersion` 仍为 2，不新增迁移分支；未改 `ProgressStore` 存储层。
- 覆盖：`Shards.Core.Tests.Run.RunReviveTests`（旧断点 0 读、负值拒读、已扣次数恢复）；`Shards.Tests.SaveRecoveryTests` 13/13、`ProgressStoreTests` 30/30 保持通过。
