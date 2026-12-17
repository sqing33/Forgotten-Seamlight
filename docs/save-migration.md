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
| `progress.json` | 用户数据目录 | 外层信封 `storageVersion`；内层业务 `schema`（旧档为顶层 `version`） | 外层 `storageVersion=2`；业务 `schema=1`；旧业务形态 `version=1`（无信封） | 读为 `Incompatible`，只提示兼容限制，不改写、不归档、不建空档 |
| `settings.json` | 用户数据目录 | 顶层 `version` | `1`；缺版本或缺失项按默认值读取 | 读为 `UnsupportedVersion`（只读保留原件，本次改动不写盘） |
| `reading.json` | 用户数据目录 | 顶层 `version` | `1` | 与设置同一套 `SettingsStore` 版本保护 |
| 备份与归档 | 与 `progress.json` 同目录 | 文件名标记 `.bak`、`.v1.`、`.damaged.`、`.incompatible.` | 内容寻址保留，不自动清理 | 未知版本只归档为不可恢复原件 |

### 1.1 进度存储信封（storageVersion 2）

`ProgressFormat.Encode` 生成单行 JSON 信封：

```json
{"storageVersion":2,"sha256":"<Base64(SHA256(UTF8(payload)))>","payload":"<原始业务JSON字符串>"}
```

- `payload` 是字符串而不是对象：原样保留日期、浮点数、大种子和中文，不让 JSON 反序列化重写载荷。
- `sha256` 对 `payload` 的 UTF-8 字节计算；解码时先校验长度/哈希再交给业务校验器。
- 文件可带 BOM；解码时剥离。JSON 解析使用 `DateParseHandling.None`，重复属性名和尾随内容都判损坏。
- 外层 `storageVersion` 必须是整数 `2`；缺失时按旧档处理（要求顶层整数 `version=1`）；其他整数或类型不匹配读为 `Incompatible`。

### 1.2 业务载荷（schema 1）

当前业务形状：

```json
{
  "schema": 1,
  "profile": {
    "settledRuns": ["cx-..."],
    "lastOutcome": "Victory",
    "storyState": "{\"version\":1,...}"
  },
  "checkpoint": null
}
```

- `profile`：唯一结算去重记录（`settledRuns`）、上次结果与跨局叙事状态。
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

- 设置与阅读偏好各自带 `version:1`，共用 `SettingsStore` 的“先写 `.tmp` 再 `File.Replace`”写入方式。
- 缺失或类型不对的设置项按默认值读取，其余项照常生效；内存范围由 `GameSettings.Apply` 收束，不因个别坏项丢弃整份设置。
- 损坏（非 JSON、非对象）时恢复默认设置并按既有设计 D20 用默认设置覆盖坏文件（仅重置设置，不触碰进度文件）。
- 未来版本（如 `version:99`）或读不到原件时进入只读状态：界面明确警告，任何修改都不写盘，原件保留。
- 进度文件读写不触碰 `settings.json`/`reading.json`；旧设置与旧进度可以共存迁移。

## 3. 异常与迁移矩阵（逐例）

| 场景 | 输入/触发 | 行为 | 原件 | 恢复/结果 |
|---|---|---|---|---|
| 模拟写入中断 | 留下半截或完整的 `progress.json.tmp`，主档/备份是上一完整状态 | 读取忽略 `.tmp`；`Load` 返回已提交状态 | 主档与备份字节不变 | 只得到上一个完整节点；下一次成功 `Save` 覆盖 `.tmp` |
| 磁盘不可写 | 主档只读、`.tmp` 或 `.lock` 被占用、目录不可写 | `Save`/`Restore` 返回 `Unavailable`（被锁路径有时为 `Blocked`）；保存退出界面显示失败与重试，保留本局可重试或取消 | 主档与备份字节不变 | 恢复权限/释放占用后重试成功；过门写入失败时继续进房但磁盘仍是上一成功节点 |
| 主档坏 | 主档 JSON 破损、哈希不符或业务校验失败，`.bak` 有效 | `Load` 返回 `Backup` 只读查看；`Save` 被 `Blocked`；界面显示“发现可用备份”，显式确认后才 `Restore` | 损坏主档原样另存 `.damaged.<hash>`；`.bak` 保持不变 | 恢复为最近好备份；备份不被轮换覆盖；恢复后可正常保存 |
| 主备均坏 | 主档与 `.bak` 都损坏/无效 | `Load` 返回 `Damaged`；不自动建空档、不自动恢复；有通过校验的旧档归档时显式选择后 `RestoreArchive`，没有可恢复旧档时只显示说明，不打开空对话框 | 主档与损坏备份都保留并转存 `.damaged.<hash>` | 可从明确选择的旧档恢复；否则保持原件并明确提示 |
| 旧设置 | `settings.json` 只有部分项/旧版本号，或仅有设置而无进度 | 按缺失项默认读取并保留已读项；进度为 `Missing` 时正常建新档，不覆盖设置文件 | 首次读取不改写旧设置 | 设置继续生效；进度可正常新建/迁移 |
| 旧进度 | 裸 `version:1` 进度（可带大种子、中文装备等） | 自动升级为 `storageVersion=2` 信封并保留载荷逐字一致；旧档直写被拒 | 原始字节归档 `progress.json.v1.<hash>` | 迁移后可继续，金额/装备/种子不变 |
| 未来版本 | `storageVersion` 不是 2（如 99）、业务 `schema>1`、旧形态 `version>1`，或只未来备份 | 读为 `Incompatible`；不写盘、不归档、不建空档，主菜单只提示兼容限制并隐藏继续/开局入口 | 主档/备份/未来版本原件保留 | 明确拒写，等待更新版本读取 |
| 错误配置（断点内容当前配置不可用） | 断点引用缺失模组/武器/房间内容，或样局内容配置损坏导致样局未开放 | 启动读取/业务校验判损坏或不兼容，或恢复前 `CanResumeCheckpoint` 解析布局失败；留在主菜单显示说明，不进入空房间、不弹空恢复框 | 进度与既有备份字节不变 | 保留原进度明确拒载；配置修复或更新版本后可恢复 |

## 4. 迁移样本

### 4.1 旧进度（裸 version=1）

```json
{"version":1,"profile":{"settledRuns":["cx-old"],"lastOutcome":"Victory"},"checkpoint":null}
```

预期：启动后主档变为 `storageVersion=2` 信封，`payload` 内仍是同一条 schema/旧形状数据（`settledRuns` 含 `cx-old`），同目录新增 `progress.json.v1.<hash>` 保存原始字节；设置文件不被改写。

### 4.2 当前信封（storageVersion=2，schema=1）

```json
{"storageVersion":2,"sha256":"<Base64(SHA256(UTF8(payload)))>","payload":"{\"schema\":1,\"profile\":{\"settledRuns\":[\"cx-old\"],\"lastOutcome\":\"Victory\",\"storyState\":null},\"checkpoint\":null}"}
```

预期：`Load` 返回 `Ready`；读到的业务载荷与写入时逐字一致。

### 4.3 旧设置（缺字段）

```json
{ "version": 1, "masterVolume": 0.25, "musicVolume": 0.5 }
```

预期：`masterVolume=0.25`、`musicVolume=0.5` 生效，其余设置按默认值；首次读取不改写该文件。

### 4.4 未来版本进度

```json
{"storageVersion":99,"sha256":"future","payload":"{}"}
```

或未来业务版本：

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

所有用例都在隔离的临时用户目录运行，不接触真实用户数据。命令：

```powershell
pwsh tools/unity.ps1 editmode -Assembly Shards.Editor.Tests -TestFilter ProgressStoreTests
pwsh tools/unity.ps1 playmode -TestFilter SaveRecoveryTests
pwsh tools/unity.ps1 playmode -TestFilter JourneyCrossingTests
pwsh tools/unity.ps1 playmode -TestFilter SettingsTests
```

实测结果（2026-12-17，工作树 `feat/auto-20261217-459516d7`）：

- EditMode `ProgressStoreTests`：23/23 通过。
- PlayMode `SaveRecoveryTests`：8/8 通过。
- PlayMode `JourneyCrossingTests`：8/8 通过。
- PlayMode `SettingsTests`：25/25 通过。
- PlayMode `Journey` 相关用例：50/50 通过。

### 5.1 独立包异常启动样本

在本工作树构建 Win64 包（`pwsh tools/unity.ps1 build`，不触碰主目录产物），用 `-shardsUserDataDir` 与 `-logFile` 逐例启动到主菜单后核对文件哈希：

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

## 6. 边界与未覆盖项

- 当前只有两层样局的业务 `schema=1`；三至五层与完整版内容属于后续变更，未来 `schema` 会按本规则拒绝读取并保留原件，不在此文档内臆造迁移。
- 未来版本没有自动降级/转换器；只能等新版本读取，本版本明确拒写。
- 损坏设置会按既有设计 D20 用默认值覆盖该设置文件（仅重置设置）；进度文件的损坏原件则始终归档保留。
- 本文档的 `2.7` 过门中断与错误配置场景由控制器级 PlayMode 实测覆盖；3.7 另有独立包异常启动样本。3.6 的独立包实跑（战斗/复活后/重掷/替换/购买/领奖/过层处重启）不在本次范围，未重新执行。
