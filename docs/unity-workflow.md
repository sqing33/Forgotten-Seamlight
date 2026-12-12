# Unity 工程与批处理用法

本文说明 `game/` 下的 Unity 工程是怎么搭起来的、怎么用命令行编译、测试、构建和截图。
规则核心(`Shards.Core`)的 `dotnet test` 用法见 `docs/dev-setup.md`。

## 前提

| 项目 | 要求 |
|---|---|
| Unity 编辑器 | **6000.7.0f1**(Unity 6.7 LTS),含 Windows 构建支持。版本固定在 `game/ProjectSettings/ProjectVersion.txt`,不要用别的版本打开工程 |
| 安装位置 | 默认 `C:\Program Files\Unity\Hub\Editor\6000.7.0f1\Editor\Unity.exe`;装在别处时把环境变量 `SHARDS_UNITY_EDITOR` 设为 `Unity.exe` 的完整路径 |
| 许可证 | **Unity Hub 保持运行并已登录**。批处理模式的许可证检查是连到 Hub 的许可证服务完成的 |
| 终端 | PowerShell 7(`pwsh`) |

全新克隆后不需要任何手工步骤:第一次运行下面任意一条命令时,Unity 会自己解析依赖包并重建 `game/Library/`(实测不到一分钟,之后每次启动约十秒)。

```powershell
pwsh tools/unity.ps1 compile     # 编译检查
pwsh tools/unity.ps1 editmode    # EditMode 测试
```

## 一个入口:tools/unity.ps1

所有批处理操作都走这个脚本,不要直接敲 `Unity.exe` 的命令行。

| 子命令 | 作用 | 产出 |
|---|---|---|
| `compile` | 以批处理模式打开工程并退出,检查导入与脚本编译 | `artifacts/unity/compile.log` |
| `editmode` | 运行 EditMode 测试(工程基线检查,以及规则核心包里的测试) | `artifacts/unity/editmode.log`、`editmode-results.xml` |
| `playmode` | 运行 PlayMode 测试(`game/Assets/Shards/Tests/`) | `artifacts/unity/playmode.log`、`playmode-results.xml` |
| `generate` | 运行资产生成脚本,重建 `game/Assets/Generated/` 并应用工程设置 | `artifacts/unity/generate.log` |
| `build` | 构建 64 位 Windows 独立版本 | `game/Build/Win64/Shards.exe`、`artifacts/unity/build.log` |
| `smoke` | 启动上一步的构建产物,确认它到达主菜单状态且日志无异常,然后关掉它 | `artifacts/unity/smoke.log` |
| `screenshot` | 在固定种子下对一个场景点截图 | `artifacts/screenshots/<场景点>-seed<种子>.png`、`artifacts/unity/screenshot.log` |

常用参数:

```powershell
pwsh tools/unity.ps1 editmode -Assembly Shards.Editor.Tests   # 只跑某个测试程序集(分号分隔多个)
pwsh tools/unity.ps1 playmode -TestFilter TimeController      # 只跑名称匹配的测试
pwsh tools/unity.ps1 playmode -Graphics                       # 带图形设备跑(默认 -nographics)
pwsh tools/unity.ps1 build -Development                       # 开发构建
pwsh tools/unity.ps1 screenshot -Shot calibration -Seed 7     # 指定场景点与种子
pwsh tools/unity.ps1 compile -TimeoutSeconds 3600             # 覆盖默认超时
```

测试子命令会打印总数和每个测试程序集各自的数量,例如:

```
[unity.ps1] EditMode 测试:共 11,通过 11,失败 0,跳过 0(结果 …\artifacts\unity\editmode-results.xml)
    Shards.Editor.Tests.dll:共 11,通过 11,失败 0
```

核对"Unity 里跑的规则核心测试数量与 `dotnet test` 一致"时,看规则核心测试程序集那一行。
一个测试都没跑到会被当作失败(过滤条件写错或程序集没编进来时不会悄悄通过)。

退出码:

| 退出码 | 含义 | 处理 |
|---|---|---|
| 0 | 成功 | |
| 1 | 操作失败:编译错误、测试失败、构建失败、截图未产出 | 看脚本打印的"日志中的相关行",完整日志在 `artifacts/unity/` |
| 2 | 用法错误 | |
| 3 | 找不到固定版本的编辑器 | 用 Hub 安装该版本,或设置 `SHARDS_UNITY_EDITOR` |
| 4 | 工程被另一个 Unity 实例占用 | 关掉打开着这个工程的编辑器,或等另一个批处理任务结束 |
| 5 | 许可证问题 | 打开 Unity Hub,确认已登录、许可证已激活,保持 Hub 运行后重试 |
| 6 | 超时(脚本已终止 Unity) | 看日志停在哪里;必要时加 `-TimeoutSeconds` |

同一时间只能有一个 Unity 进程打开这个工程:编辑器开着的时候批处理命令会以退出码 4 拒绝启动;批处理命令之间也要一条跑完再跑下一条。
脚本在超时或被中断(Ctrl+C)时会结束它启动的 Unity 或游戏进程。

`artifacts/`、`game/Library/`、`game/Build/` 等都不入库。

## 工程是怎么建出来的

- 用编辑器自带的 URP 模板实例化,没有手写任何设置资产:

  ```
  Unity.exe -batchmode -nographics -quit -createProject game ^
      -cloneFromTemplate "<编辑器>\Data\Resources\PackageManager\ProjectTemplates\com.unity.template.urp-blank-17.3.2.tgz"
  ```

- 删掉了模板的示例内容:`Assets/Scenes/SampleScene.unity`、`Assets/TutorialInfo/`、`Assets/Readme.asset`、`Assets/InputSystem_Actions.inputactions`、`Assets/Settings/SampleSceneProfile.asset`。输入动作资产由任务 6.1 另建。
- `Assets/Settings/` 下的 URP 管线资产与渲染器资产是模板带来的,由 Unity 写出和升级。模板按**画质档位**指定管线资产(`PC` 档用 `PC_RPAsset`),`GraphicsSettings` 里的默认管线是空的,所以代码里判断当前管线要用 `GraphicsSettings.currentRenderPipeline`。
- `Packages/manifest.json` 在模板基础上加入 Cinemachine、AI Navigation、Newtonsoft.Json、Test Framework(Input System 与 URP 模板自带),移除了 Unity Version Control(`com.unity.collab-proxy`)。

## 目录与程序集

| 位置 | 程序集 | 内容 |
|---|---|---|
| `game/Assets/Shards/Game/` | `Shards.Game` | 运行时代码。引用 `Shards.Core`、Input System、Cinemachine、AI Navigation、URP |
| `game/Assets/Shards/Editor/` | `Shards.Editor` | 资产生成、构建、截图的编辑器脚本(只在编辑器里编译) |
| `game/Assets/Shards/Editor/Tests/` | `Shards.Editor.Tests` | EditMode 测试:工程基线检查 |
| `game/Assets/Shards/Tests/` | `Shards.Tests` | PlayMode 测试 |
| `game/Assets/Shards/Game/TestFixtures/` | `Shards.Game` | 测试夹具:几何体搭的测试场地、测试用可交互物、视角档位的截图场景点。不是游戏内容 |
| `game/Assets/Generated/` | — | 生成脚本产出的资产,**不手改** |
| `game/Assets/Settings/` | — | URP 模板带来的管线与渲染器资产 |
| `game/Assets/Authored/` | — | 第三方素材原件(模型、贴图、许可原文)。导入设置由代码给出,不在编辑器里手工改;来源与许可见 `docs/third-party.md` |

## 资产即代码

场景、预制体、材质、设置资产都不用文本编辑器改(design.md D2)。它们要么在运行时由代码创建,要么由 `Shards.Editor` 下的生成脚本产出:

- `Shards.Editor.Generation.GenerateAll.Run` 是总入口(`tools/unity.ps1 generate`)。新增的生成脚本都挂到这里。
- `MainSceneGenerator` 生成唯一的场景 `Assets/Generated/Scenes/Main.unity`,里面只有一个挂着 `GameBootstrap` 的启动对象。主镜头、时间控制器、流程状态机都由启动对象在运行时用代码创建。
- `ProjectSetup` 用代码落实工程设置:产品名与公司名(`Shards`)、构建场景列表(只有 `Main.unity`)。
- 第三方素材的导入设置由 `Shards.Editor.Characters.CharacterAssetPostprocessor` 给出(缩放、骨架、剪辑切分、循环标记、抹平位移);`CharacterRigGenerator` 生成角色绑定数据 `Assets/Generated/Resources/Characters/PlayerRig.asset`。改了动作表之后把 `CharacterAssetPostprocessor.Version` 加一让 Unity 重新导入,再运行 `generate`。

生成结果要入库。改了生成脚本之后运行 `generate` 并把 `Assets/Generated/` 的变化一起提交;没改生成脚本就不用重跑(场景每次重新生成,对象的 fileID 会变,平白制造 diff)。
EditMode 测试 `ProjectBaselineTests` 会检查:编辑器版本、URP、依赖包、构建场景列表、`Assets/` 下只有这一个场景、场景里只有启动对象。

## 构建

```powershell
pwsh tools/unity.ps1 build
pwsh tools/unity.ps1 smoke
```

`build` 调用 `Shards.Editor.Build.BuildScript.BuildWindows64`,产物在 `game/Build/Win64/`(整个目录可以复制到别处独立运行,约 100 MB)。每次构建前会清空这个目录。
`smoke` 以 1280×720 窗口启动 `Shards.exe`(屏幕上会出现几秒钟的游戏窗口),等日志里出现 `[Shards] Flow: None -> MainMenu`,再空转 5 秒确认无异常,然后关闭进程。

## 截图工具

```powershell
pwsh tools/unity.ps1 screenshot -Shot calibration -Seed 7
```

- 输出固定为 `artifacts/screenshots/<场景点>-seed<种子>.png`,1920×1080。同一场景点、同一种子两次运行的图片逐字节相同。
- 工作方式:批处理模式(带图形设备)打开 `Main.unity` 并进入播放;启动对象看到命令行里的 `-shardsScreenshot <场景点>` 后挂上 `ScreenshotRunner`,由它摆好场景点、渲染、写文件,然后带退出码结束编辑器。
- 整张图只有一种颜色(黑屏、空画面)会被当作失败;确实要纯色图时加 `-AllowBlank`。
- 现有的场景点:

  | 场景点 | 画面 |
  |---|---|
  | `calibration` | 标定场景:地面、方向光、一圈由种子决定的彩色几何体,用来确认截图链路是通的 |
  | `view-ots` | 越肩第三人称:测试场地里的占位角色,镜头在右肩后方 |
  | `view-ots-wall` | 越肩第三人称:角色背靠南墙,镜头避让墙体后的画面(任务 7.2) |
  | `view-first-person` | 第一人称:身体不渲染,手持武器挂在视图锚点上(任务 7.3) |
  | `view-topdown-2d` | 2D 俯视:正上方的正交镜头 |
  | `character-stand` | 带动画的角色站立,配 1.7 米标尺和指向 +Z 的地面箭头(任务 6.7) |
  | `character-swing` | 带动画的角色挥砍中(连击第一段,生效窗口中间) |
  | `character-gun` | 带动画的角色持枪开火(举枪到位的一刻) |
  | `character-sheet` | 一个动作的 8 格分镜;种子填 `CharacterMotion` 的数值(如 30 = 第一段挥砍),用来核对「出手」标记 |
  | `ui-theme` | 界面主题校验:中文正文(20 与 18 像素)、稀有度色、警示色与己方色、说明里的数值与关键词、几个控件、一个跟随世界坐标的标签(任务 12.1) |
  | `ui-settings` | 设置界面:三项音量、镜头震动强度、伤害数字、鼠标灵敏度、Y 轴反转、显示模式、垂直同步(任务 12.10) |

  `view-*` 由 `Shards.Game.TestFixtures.ViewModeScreenshotPoint` 登记,用的是测试场地夹具(`TestArena`),不是游戏房间。
  `character-*` 由 `Shards.Game.TestFixtures.CharacterScreenshotPoint` 登记,同样用 `TestArena`。
- 房间模板的场景点:每个模板一个,id 是 `room-<模板 id>`(例如 `room-pastoral.ots.combat.orchard`),由启动对象在读完模板之后登记。画面是从南侧上方俯瞰的整个房间,带出生点、出现点、门位、道具位置的标记;标记的含义见 `docs/room-layout-format.md`。
- 新增场景点:在 `Shards.Game` 里实现 `IScreenshotPoint`(`Id`、`Description`、`Setup` 协程),并在某个 `[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]` 方法里调用 `ScreenshotPoints.Register(...)`。`Setup` 拿到种子和主镜头,负责把画面摆成要验收的样子。登记要用 `BeforeSceneLoad`:截图流程在启动对象的 `Awake` 里就去查场景点,默认的 `AfterSceneLoad` 来不及。
- 截图运行期间输入停在界面模式(战斗动作表没有启用),画面不受开发机上真实键鼠的影响;要等画面稳定时按游戏时间等,不要按帧数等(批处理模式的帧率不固定)。
- 界面也在截图里:截图期间 `UiRoot.BeginCapture` 把 UI Toolkit 面板的目标纹理指到同一张离屏纹理并关掉清屏,镜头先画、面板随后叠在上面。场景点的 `Setup` 里照常用 `context.Bootstrap.Ui` 打开界面即可。

## 界面(UI Toolkit)

界面用 UI Toolkit(design.md D17):结构是 UXML,样式是 USS,都是文本。代码在 `game/Assets/Shards/Game/UI/`。

- **界面服务** `GameBootstrap.Ui`(`UiRoot`)持有唯一的面板,分四个图层,从下到上:世界(跟随世界物体的元素)、HUD、模态、覆盖。
- **写一个界面**:UXML 放在 `Game/UI/Resources/UI/` 下,写一个继承 `UiScreen` 的类(`TreePath` 是 Resources 路径,`OnCreate` 里用 `Require<T>(名字)` 找元素、挂事件),然后 `Ui.Show(screen, UiLayer.Hud)` 或 `Ui.PushModal(screen)`;收起用 `screen.Close()`。
- **模态界面是一个栈**:只有栈顶可见、可操作;栈非空时输入切到界面动作表,清空后恢复打开之前的模式;`UiScreen.PausesGame` 为真的界面在栈里期间持有一个暂停请求。要切换流程状态的界面先收起自己再切。
- **文字一律来自文本表**:UXML 里带文字的属性(`text`、`label` 等)只能留空或写成 `loc:键名`,载入时自动换成 `zh-Hans.json` 里的文字;带参数或运行时才知道键的文字用 `Ui.Text.Set(元素, 键, 参数)`,只换参数用 `Ui.Text.SetArgs`。文本表里的 `<num>`、`<kw>` 标记按主题的数值色与关键词色显示。EditMode 测试 `UiFoundationScanTests` 扫描全部 UXML,出现字面文本就失败,用到的键不存在也失败。
- **主题** `Game/UI/Theme/ShardsTheme.uss`:颜色(稀有度色、警示色、己方色、数值色、关键词色)与字号都是 `:root` 上的变量,界面只用变量和 `shards-` 开头的类(常量在 `UiTheme`)。字号以 1920×1080 为基准,面板按屏幕高度缩放;最小字号 18 像素,测试会检查全部 USS 和 UXML 内联样式。
- **跟随世界物体的元素**:`Ui.CreateWorldAnchor()` 得到一个世界图层里的锚点,把内容加为它的子元素,每帧 `Ui.PlaceAtWorld(锚点, 世界坐标)`;点在镜头后面时自动隐藏。换算按视口比例做,不依赖屏幕像素尺寸。
- **面板设置** `Assets/Generated/Resources/Shards/UiPanelSettings.asset` 由 `UiAssetsGenerator` 生成。它不能在运行时凭空创建:资产里序列化着 UI Toolkit 自己的着色器引用,独立构建靠它们把着色器带进包里。
- **字体** Noto Sans SC(OFL,见 `docs/third-party.md`),在主题里用 `-unity-font-definition: url(...)` 直接引用字体文件,运行时动态生成字形图集,不需要字体资产。

## 设置

设置是一个 JSON 文件 `settings.json`,放在用户数据目录里(design.md D20)。代码在 `game/Assets/Shards/Game/Settings/`。

- **用户数据目录**:依次取命令行 `-shardsUserDataDir <目录>`、环境变量 `SHARDS_USER_DATA_DIR`,都没有时用系统给这个程序的用户数据目录。测试用环境变量把它指到临时目录,不碰开发机上的设置。
- **读写**:`SettingsStore` 负责文件。读取时文件不存在或无法解析就用默认值启动,坏文件随即被默认设置覆盖;写入时先写临时文件再替换,目录里不会留下半截文件。
- **运行时对象**:`GameSettings`(启动对象上的 `bootstrap.Settings`)持有九项设置,任何一项改变都立刻触发 `Changed`,并把值收进范围。
- **服务**:`SettingsService`(启动对象上的 `bootstrap.SettingsService`)启动时读文件;之后改动稍作延迟自动存盘(按真实时间,暂停时也一样),退出或销毁时把没写盘的改动写完。显示模式与垂直同步经 `IDisplayDriver` 立即落到窗口上:编辑器里用不改窗口的实现,独立构建里用真正的实现。
- **设置界面**:`SettingsScreen`,从主菜单和暂停菜单都用 `ui.PushModal(new SettingsScreen(bootstrap.Settings, bootstrap.SettingsService))` 打开。文字全部来自文本表,点"返回"或按 Esc 收起,收起时立刻存盘。

## 音频

音频服务 `GameBootstrap.Audio`(`game/Assets/Shards/Game/Audio/AudioService.cs`,design.md D20):按类别把音量乘到音源上,不使用 AudioMixer 资产。

- **音量**:音乐 = 音乐音量 × 总音量;音效与预警音效 = 音效音量 × 总音量。音量读自 `bootstrap.Settings`,设置一改,正在播的声音立刻跟着变。
- **音源**:音乐一个专用音源;音效用对象池里的 16 个音源,池子满了顶掉最早开始的;预警音效只用预留的 2 个音源,不会被其他音效挤掉,也不会占用音效的音源。
- **播放请求**:`PlayMusic(clip)`、`PlaySfx(clip, 音量, 音高, 是否循环)`、`PlayWarning(...)`,后两个返回占用的音源,可以查询是否还在播或中途停掉;`StopMusic()`、`StopAllSfx()`。
- 预警音效要用专门的音色,那是素材的事(任务 13.2)。

## PlayMode 测试里的模拟输入

需要按键和鼠标的测试继承 `Shards.Tests.SimulatedInputTestBase`(只要输入)或 `GameplayTestBase`(再加测试场地和占位角色)。

- 底座内嵌 Input System 的 `InputTestFixture`:先把输入系统换成隔离状态并加上虚拟键盘、鼠标,**再**加载 `Main.unity`,这样启动对象建立的输入动作绑定到的是虚拟设备。测试结束时先销毁场景里的物体再还原输入系统。
- `[UnityTest]` 里输入事件只入队,下一帧的输入更新才生效:`Press(...)` / `Set(...)` 之后要 `yield return null` 再断言。鼠标位移(`Mouse.delta`)只在生效的那一帧有值。
- 键盘用底座的 `Press` / `Release`,不要直接用夹具的:夹具发的是增量状态事件,会把同一个字节里其他键当时的状态一起带上,同一帧里"松 W、按 S"会把 W 又按回去。底座自己记着按下的键,每次发整份键盘状态。
- 测试期间 `Time.captureDeltaTime` 固定为 1/60 秒:游戏时间按帧数前进,测距离和时长的断言与机器快慢无关。等待用 `WaitGameSeconds` / `WaitFrames`。
- 批处理模式没有游戏窗口,镜头的宽高比不确定。`GameplayTestBase` 把主镜头固定成 16:9;与画面范围有关的断言用视口坐标或 `WorldToScreenPoint` 换算,不要假设屏幕像素尺寸。
- 协程在 `Update` 之后、`LateUpdate` 之前恢复:测试里读到的镜头位置是上一帧摆的,角色位置是这一帧的。
- **UI Toolkit 面板收不到输入**:批处理模式没有窗口,程序没有焦点,面板的事件系统按"没有焦点就忽略输入"处理,虚拟鼠标的点击进了事件系统的队列却没人处理。输入更新之后调用一次 `UiInputPump.Pump()`,再断言。走的是和有窗口时相同的输入路径(虚拟设备 → 输入系统 → 事件系统 → 面板 → 控件);输入动作表的按键(例如 Esc)不经过它。

## 启动参数

编辑器批处理模式与独立构建共用(`Shards.Game.Boot.LaunchOptions`):

| 参数 | 含义 |
|---|---|
| `-shardsSeed <整数>` | 随机种子 |
| `-shardsScreenshot <场景点>` | 截图运行:截完即退出 |
| `-shardsScreenshotDir <目录>` | 截图输出目录 |
| `-shardsUserDataDir <目录>` | 用户数据目录(设置文件所在的位置) |

构建脚本另有 `-shardsBuildOutput <exe 路径>` 与 `-shardsDevelopmentBuild`。

## Unity 6.7 批处理模式的实测记录(2026-12-12,6000.7.0f1)

- **耗时**:从模板新建工程约 40 秒;`Library` 已建好时 `compile` / `editmode` / `playmode` / `screenshot` 各约 10 秒;构建约 45 秒;全新克隆后第一次 `compile`(重建 `Library`)约 40–50 秒。
- **工程锁**:编辑器(含批处理)打开工程期间独占 `game/Temp/UnityLockfile`,正常退出后文件被删除。脚本同时检查这个文件和命令行里带本工程路径的 `Unity.exe` 进程。
- **`-runTests` 不能和 `-quit` 一起用**(文档明示):测试跑完编辑器自己退出;测试失败时退出码是 2。
- **编译错误**:批处理模式下直接以退出码 1 结束,日志里有 `error CS…` 和 `Scripts have compiler errors`。
- **许可证**:日志开头会连接 Hub 的许可证服务(`LicenseClient-<用户名>` 通道)。**正常运行的日志里也有** `LicensingClient has failed validation; ignoring` 和 `Error: Access token is unavailable; failed to update` 这两行,它们不是失败。脚本识别的失败句子取自编辑器二进制(如 `No valid Unity Editor license found`、`Unable to connect to the Unity Licensing Client`)。Hub 关闭时的实际表现尚未实测(不便关掉所有者正在用的 Hub),遇到退出码 5 时按提示打开 Hub 即可。
- **`-nographics`**:编译、测试、资产生成、构建都可以不初始化图形设备;截图必须带图形设备。
- **批处理模式没有 Game 视图**:进入播放后帧循环照常运行,但没有任何东西在逐帧渲染,`WaitForEndOfFrame` 与截屏类接口不可靠。截图工具因此显式提交渲染请求(`RenderPipeline.SubmitRenderRequest` + `StandardRequest`)。
- **材质创建后的第一次渲染不可信**:只渲染一次时,所有物体会被画成同一个材质的颜色(SRP Batcher 的逐材质数据晚一次渲染才更新)。截图工具在稳定帧里每帧渲染一次,读回最后一帧。正常游戏里每帧都在渲染,不受影响。
- **着色器异步编译**:编辑器默认异步编译着色器变体,没编完的物体先用占位着色器画。截图运行期间用 `ShaderUtil.allowAsyncCompilation = false` 关掉。
- **进入播放不重载域**:模板默认开启 Enter Play Mode Options(日志里是 `Entering Playmode with Reload Domain disabled`)。静态字段在编辑器里跨多次播放保留,所以运行时代码不要把可变状态放在静态字段里;全局服务都挂在启动对象上。
- **Input System 与 Cinemachine 的版本号**:6.7 起它们是随编辑器分发的核心包,版本号跟着编辑器走(都是 `6.7.0`),内容分别接着 Input System 1.20 和 Cinemachine 3.1,接口没有变;源码在 `game/Library/PackageCache/` 下,拿不准接口时去那里看。Input System 的测试夹具在程序集 `Unity.InputSystem.TestFramework` 里,测试程序集直接引用即可,不用在 `manifest.json` 里登记 `testables`。
- **输入动作资产**:`Assets/Shards/Game/Input/Resources/ShardsInput.inputactions` 是手写的 JSON(design.md D2 允许的唯一例外),运行时用 `Resources.Load` 读出后复制一份再用。动作和绑定的 `id` 必须是 GUID。
- **Cinemachine 只在越肩档位工作**:主镜头上的 `CinemachineBrain` 由越肩的镜头装置启用、离开时停用;第一人称和 2D 俯视直接摆镜头。`CinemachineBrain` 没有声明执行顺序(默认 0),`ViewModeController` 排在它前面(-200),保证先摆好跟随支点再让 Cinemachine 算镜头。
- **刚创建的碰撞体要同步后才能查询**:`Physics.autoSyncTransforms` 默认关闭,创建并摆好几何体后要调用 `Physics.SyncTransforms()`,同一帧里的射线检测和角色控制器才看得到它们(`TestArena.Build` 末尾有这一步)。
- **已废弃的接口**:`Object.FindFirstObjectByType` 在 6.7 已标记废弃,用 `FindAnyObjectByType`;`Object.GetInstanceID` 也已标记废弃,用 `GetEntityId`。
- **包签名**:6.7 新建的工程默认使用 `TrustedOnly` 的包安全策略(`ProjectSettings/PackageManager.policy`),只接受有签名的注册表与压缩包形式的包;本工程用到的 Unity 官方包都满足。放在 `game/Packages/` 下的嵌入式包不受这条策略限制(用一个未签名的嵌入式包实测通过)。
- **嵌入式包的测试**:嵌入式包里的测试程序集不用在 `manifest.json` 里登记 `testables`,`editmode` 会直接发现并运行它们。Unity 第一次导入嵌入式包时会为其中每个文件和文件夹生成 `.meta`,并在 `packages-lock.json` 里加一条 `"source": "embedded"` 的记录,这些都要入库。
- **编辑器会改写设置资产**:第一次用 URP 17.7 打开、第一次构建之后,`Assets/Settings/` 与 `ProjectSettings/` 下的若干资产被 Unity 升级了序列化内容,这类变化已经入库。例外是 URP 的全局设置资产:构建期间它会带着 `m_RuntimeSettings` 清单写盘,构建之外这份清单是空的;`BuildScript` 在构建后重新保存它,所以构建不会在工作区留下改动。
- **运行时烘焙导航网格(AI Navigation 2.0.17)**:`RoomBuilder` 在房间的根物体上加一个 `NavMeshSurface`,`collectObjects = Children`、`useGeometry = PhysicsColliders`,同步调用 `BuildNavMesh()`。要点:
  - 只收集根物体下面的碰撞体,场景里别的东西(玩家、敌人、测试场地)不进这张网格;烘焙完当帧就能做 `NavMesh.SamplePosition` / `CalculatePath`。
  - 墙和掩体所在的父节点挂 `NavMeshModifier`(`overrideArea`,区域 1"不可行走"):它们照样把地面挖开,但顶面不会长出导航网格。
  - `NavMeshSurface` 被停用或销毁时只把数据从导航系统里摘掉(`RemoveData`),**不销毁 `NavMeshData` 对象本身**;`Room.Dispose` 另外销毁它,否则每换一个房间漏一份。
  - 烘焙参数取自代理类型(工程自带的 Humanoid,id 0:半径 0.5、高 2、台阶 0.75、坡度 45°),`NavMeshSurface` 上改不了半径和台阶高度。1 米高的平台不会被当成台阶连到地面,要靠坡道。
  - 耗时(开发机,编辑器批处理模式,PlayMode 测试 `RoomBuilderTests` 实测并写到 `artifacts/unity/room-build-times.txt`):样例模板 `pastoral.ots.combat.orchard`(36 × 28 米,23 个物体)搭建加烘焙约 3 毫秒,其中烘焙约 2 毫秒;换房间的时限是 3000 毫秒。九个模板逐个实测(`RoomTemplateCatalogTests`,写到 `artifacts/unity/room-build-times-all.txt`):最慢的是 Boss 场地 `pastoral.ots.boss.threshing-floor`(48 × 44 米),约 4 毫秒;其余在 1.5 到 3 毫秒之间。
- **UI Toolkit**(任务 12.1 实测):运行时中文与富文本(`<color>`、`<b>`)可用,不需要退回 uGUI。批处理模式(包括 `-nographics`)下面板照常解析样式和布局,`resolvedStyle`、`worldBound` 可以在测试里断言;设了目标纹理的面板在没有 Game 视图的批处理模式里也会每帧重画。`:root` 上定义的 USS 变量用 `customStyle` 只能在面板根元素(`panel.visualTree`)上读到,子元素上读不到。
- **UI Toolkit 的输入**(任务 12.10 实测):批处理模式下程序没有焦点,面板的事件系统按"没有焦点就忽略输入"更新,虚拟键鼠的指针事件进了事件系统的队列却不被处理(按键动作表里的键不受影响,那是游戏自己的动作)。测试里手动推一次事件系统的更新后,点击正常到达控件。
- **换行符**:Unity 写出的文本资产用 LF。`.gitattributes` 已为 `*.asset`、`*.unity`、`*.prefab`、`*.mat`、`*.meta`、`*.asmdef`、`*.inputactions` 指定 `eol=lf`,否则在 `core.autocrlf=true` 的机器上会出现只有换行符不同的改动。

## 全新克隆后的首次运行

第一次运行会重建 `game/Library/`(解析并导入依赖包、编译脚本、导入资产)。2026-12-12 在开发机上用全新克隆实测两次:

| 步骤 | 用时 | 结果 |
|---|---|---|
| 第一次 `pwsh tools/unity.ps1 compile`(重建 `Library`) | 39–51 秒 | 退出码 0 |
| 随后的 `pwsh tools/unity.ps1 editmode` | 7–8 秒 | 11 项全部通过,退出码 0 |

两条命令跑完后 `git status` 是干净的。
