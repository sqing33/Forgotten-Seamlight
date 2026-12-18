using System;
using System.Collections.Generic;
using System.Linq;
using Shards.Core.Build;
using Shards.Core.Combat;
using Shards.Core.Data;
using Shards.Core.Localization;
using Shards.Core.Narrative;
using Shards.Core.Run;
using Shards.Core.Trading;
using Shards.Game.Audio;
using Shards.Game.Boot;
using Shards.Game.Camp;
using Shards.Game.Characters;
using Shards.Game.Combat;
using Shards.Game.Comic;
using Shards.Game.Input;
using Shards.Game.Player;
using Shards.Game.Progress;
using Shards.Game.Rendering.Style;
using Shards.Game.Rooms;
using Shards.Game.Save;
using Shards.Game.Settings;
using Shards.Game.Trading;
using Shards.Game.UI;
using Shards.Game.UI.Screens;
using Shards.Game.Views;
using Shards.Game.Weapons;
using UnityEngine;
using UnityEngine.UIElements;
using Function = Shards.Core.Difficulty.RoomFunction;
using Object = UnityEngine.Object;

namespace Shards.Game.Flow
{
    /// <summary>只执行 Core 交出的计划。局、房间和清场的生命周期互不替代。</summary>
    public sealed class JourneyController : IDisposable
    {
        readonly GameBootstrap _boot;
        readonly JourneyMenus _menus;
        readonly CrossingProgress _save;
        readonly StoryJournal _story;
        string _runId, _savedState, _shownCueId;
        CrossingCheckpoint _checkpoint;
        System.Collections.Generic.IReadOnlyCollection<string> _lockedWorlds;
        JourneyAudio _audio;
        IDisposable _menuAudio;
        FieldHud _hud;
        LootPanels _loot;
        RiftSites _sites;
        PastoralWind _wind;
        InkWorld _ink;
        PaperCutWorld _paperCut;
        PixelWorld _pixel;
        PixelScenery _pixelScenery;
        CyberpunkWorld _cyberpunk;
        UkiyoWave _ukiyo;
        ComicWorld _comic;
        ClayWorld _clay;
        DunhuangWorld _dunhuang;
        WoodcutWorld _woodcut;
        WatercolorWorld _watercolor;
        SketchWorld _sketch;
        ImpastoWorld _impasto;
        EmbroideryWorld _embroidery;
        ShadowPlayWorld _shadowplay;
        PorcelainWorld _porcelain;
        ChalkboardWorld _chalkboard;
        OrigamiWorld _origami;
        StainedGlassWorld _glass;
        BlueprintWorld _blueprint;
        RunMarket _market;
        TradeVisit _visit;
        TradePanel _trade;
        public int InkStacks => _ink?.Stacks ?? 0;
        bool _loading, _finished, _disposed, _started, _formalStarted, _pendingSettlement;
        CampText _campText;
        CampScreen _camp;
        CampScene _campScene;
        MetaScreen _metaPanel;
        MetaPanelKind _metaKind;
        object _metaTalentSource;
        SettlementBreakdown _lastSettlement;
        bool _metaSubscribed;
        CampLoadout _loadout;
        PracticeSession _practice;
        bool _inPractice, _campOpen, _practiceSeen;
        int _lastModalFrame = -1;
        double _doorTime;
        float _geometryCheck;
        readonly Collider[] _overlaps = new Collider[12];
        public RunState Run { get; private set; }

        /// <summary>正在进行的练习;不在练习时为空。</summary>
        public PracticeSession Practice => _practice;

        /// <summary>当前是否处在练习里(练习的局不写存档、不结算)。</summary>
        public bool InPractice => _inPractice;

        /// <summary>营地界面是否打开着。</summary>
        public bool IsCampOpen => _campOpen;

        /// <summary>营地专属场景;还没有打开过营地时为空。</summary>
        public CampScene CampScene => _campScene;

        public JourneyTiming Timing { get; private set; }
        public Room Room { get; private set; }
        public PlayerCharacter Player { get; private set; }
        public EncounterWaves Waves { get; private set; }
        public bool InControl => Live && !_loading && !_boot.Ui.IsModalOpen;
        bool Live => !_disposed && !_finished && Run != null && !Run.IsEnded;
        public event Action<RoomPlan> RuleShown;
        public event Action<RoomPlan> ControlGranted;
        public event Action<RunResult> ResultShown;

        public JourneyController(GameBootstrap boot)
        {
            _boot = boot;
            _menus = new JourneyMenus(boot);
            var dataDirectory = boot.DataDirectoryOverride ?? boot.Options.DataDirectory ?? GameContent.DefaultDataDirectory;
            StoryCatalog catalog = null;
            try
            {
                catalog = StoryCatalog.Load(new DirectoryContentSource(dataDirectory), "zh-Hans");
                _story = new StoryJournal(catalog);
            }
            catch (Exception error)
            {
                Debug.LogWarning($"[Shards] 叙事目录未加载: {error.Message}");
            }
            var userData = SettingsService.ResolveUserDataDirectory(boot.UserDataDirectoryOverride, boot.Options);
            _save = new CrossingProgress(System.IO.Path.Combine(userData, CrossingProgress.FileName),
                _boot.CrossingContent ?? _boot.Combat.Content, catalog);
            _menuAudio = JourneyAudio.BindMenus(boot);
            boot.Transitions.ControlHintRequested += OnHint;
            boot.Ui.ModalsChanged += OnModals;
            OpenProfile();
            // 整合前由启动参数直接进营地;整合后由主菜单与结算界面的入口按钮调用 EnterCamp。
            if (LaunchOptions.HasFlag(Environment.GetCommandLineArgs(), "-shardsCamp")) EnterCamp();
            else ShowMainMenu();
        }

        void OpenProfile()
        {
            try { _save.Open(); }
            catch (Exception error)
            {
                Debug.LogWarning($"[Shards] 读取进度失败: {error.Message}");
                return;
            }
            if (_story == null) return;
            var document = _save.Document;
            if (document?.Profile != null && !string.IsNullOrEmpty(document.Profile.StoryState))
            {
                try { _story.ImportState(document.Profile.StoryState); }
                catch (Exception error) { Debug.LogWarning($"[Shards] 叙事状态读取失败: {error.Message}"); }
            }
            if (_story.HasActiveRun && !_story.IsRunEnded && document?.Checkpoint == null && CanWrite())
            {
                try
                {
                    _story.Observe(AbandonedSnapshot());
                    _save.Save(null, _story.ExportState());
                }
                catch (Exception error) { Debug.LogWarning($"[Shards] 未收尾叙事收口失败: {error.Message}"); }
            }
        }

        bool CanWrite() => _save.Read != null && _save.Read.Status == ProgressStatus.Ready && !_save.LegacyUpgradeFailed;

        static StorySnapshot AbandonedSnapshot() =>
            new StorySnapshot(1, 0, StoryRoomKind.Start, "world.pastoral", StoryObservation.Abandoned);

        string T(string key) => _boot.Localizer.Get(key);

        void ShowMainMenu(string notice = null)
        {
            CloseCamp();
            var read = _save.Read;
            bool newRun = false;
            Action resume = null;
            string resumeKey = null;
            var status = read?.Status ?? ProgressStatus.Unavailable;
            var checkpoint = _save.Document?.Checkpoint;
            switch (status)
            {
                case ProgressStatus.Missing:
                    newRun = true;
                    break;
                case ProgressStatus.Ready:
                    if (_save.LegacyUpgradeFailed)
                    {
                        notice ??= T("journey.save.unavailable");
                        resume = RetryOpen;
                        resumeKey = "journey.save.retry";
                    }
                    else if (checkpoint != null)
                    {
                        if (CanResumeCheckpoint(checkpoint))
                        {
                            resume = Resume;
                        }
                        else
                        {
                            // 配置与断点不匹配时保留原进度，留在主菜单说明，不进入空房间。
                            notice ??= T("journey.save.unavailable");
                            resume = RetryOpen;
                            resumeKey = "journey.save.retry";
                        }
                    }
                    else newRun = true;
                    break;
                case ProgressStatus.Backup:
                    notice ??= T("journey.save.backup");
                    resume = ConfirmBackupRestore;
                    resumeKey = "journey.save.restore";
                    break;
                case ProgressStatus.Damaged:
                    if (HasRestorableArchive())
                    {
                        notice ??= T("journey.save.archive");
                        resume = ShowArchives;
                        resumeKey = "journey.save.restore";
                    }
                    else
                    {
                        // 没有可恢复旧档时不给空对话框；原件保留，只显示说明。
                        notice ??= T("journey.save.damaged");
                    }
                    break;
                case ProgressStatus.Incompatible:
                    notice ??= T("journey.save.future");
                    break;
                default:
                    notice ??= T("journey.save.unavailable");
                    resume = RetryOpen;
                    resumeKey = "journey.save.retry";
                    break;
            }
            _menus.ShowMain(() => Start(false), newRun && _boot.CrossingAvailable ? () => Start(true) : null,
                resume, notice, resumeKey, newRun, _story != null ? (Action)ShowStoryArchive : null,
                CanUseCamp() ? () => EnterCamp() : null,
                newRun ? (Action)(() => StartFullJourney(false, LockedWorlds())) : null);
            // 结局或营地迎接播放中退出后，新会话回到主菜单时从队列里继续未播完的段落。
            if (_story != null && _story.IsRunEnded) PresentStoryCues();
        }

        // ---- 营地:两局之间的入口、练习与出发 ----

        /// <summary>
        /// 营地入口(J01、C02)。只在两局之间可用;只读档案,不写存档。
        /// 整合前由启动参数 -shardsCamp、主菜单上的入口或测试调用进入,整合后由主菜单与结算界面的按钮调用。
        /// </summary>
        public void EnterCamp(string notice = null)
        {
            if (_disposed || Run != null || _inPractice || _boot.Flow.Current != FlowStateId.MainMenu) return;
            // 主菜单页在输入离开界面模式时自行收起;营地是它的替代页。
            _boot.Input.SetMode(InputMode.Gameplay);
            _boot.Input.SetMode(InputMode.Ui);
            _boot.Ui.CloseAllModals();
            _menus.HideStory();
            _campText ??= new CampText(_boot);
            _campScene ??= new CampScene(_boot);
            _campScene.Show();
            _camp ??= new CampScreen
            {
                Practice = CampPractice,
                Depart = CampDepart,
                Resume = CampResume,
                Settings = () => _boot.Ui.PushModal(new SettingsScreen(_boot.Settings, _boot.SettingsService)),
                Back = () =>
                {
                    CloseCamp();
                    ShowMainMenu();
                },
                Toggle = CampToggle,
                Character = CampCharacter,
                Claim = () => ClaimUkiyo(),
                OpenPanel = OpenMeta,
                Story = ShowStoryArchive,
            };
            // 营地出发走五层完整旅程,使用主内容库(不再依赖两层样局内容)。
            var content = _boot.Combat.Content;
            _loadout = CampLoadout.Create(content);
            _camp.SetCapacity(content.Build.Weapons.CarryLimit, content.Build.Mods.ReserveLimit,
                content.Build.Relics.CarryLimit, content.Build.Skills.Slots);
            _campOpen = true;
            _boot.Ui.PushModal(_camp);
            RefreshCamp(notice);
            Debug.Log($"[Shards] Camp open settled={_save.Document?.Profile?.SettledRuns?.Count ?? 0} " +
                $"checkpoint={_save.Document?.Checkpoint != null} depart={CanDepartFromCamp()}");
        }

        void CloseCamp()
        {
            _metaPanel?.Close();
            _campOpen = false;
            _camp?.Close();
            _campScene?.Hide();
        }

        /// <summary>存档可不可以读写:缺档(还没写过)与正常档案都可以,备份、损坏、未知版本和被占用时不行。</summary>
        bool SaveUsable() => _save.Read != null && !_save.LegacyUpgradeFailed
            && (_save.Read.Status == ProgressStatus.Ready || _save.Read.Status == ProgressStatus.Missing);

        /// <summary>当前能不能进营地:需要主内容库(五层完整旅程),以及一份可以读写的存档(或还没有存档)。</summary>
        bool CanUseCamp() => _boot.Combat?.Content?.Run != null && SaveUsable();

        /// <summary>当前不能出发的理由键;可以出发时为空。存在未完成局时允许另开(另开前需二次确认)。</summary>
        string DepartBlock()
        {
            if (_boot.Combat?.Content?.Run == null) return "camp.block.content";
            if (!SaveUsable()) return "camp.block.save";
            if (_loadout == null || !_loadout.IsComplete) return "camp.block.loadout";
            return null;
        }

        bool CanDepartFromCamp() => DepartBlock() == null;

        /// <summary>本局应锁定的世界集合:来自局外解锁状态(run.json worldEligibility.unlockKey)。</summary>
        public IReadOnlyList<string> LockedWorlds()
        {
            var content = _boot.Combat?.Content ?? _boot.ContentDatabase;
            return MetaRules.LockedWorlds(content, _save.Document?.Profile);
        }

        string CurrentVersion() => string.IsNullOrEmpty(Application.version) ? MetaRules.DefaultVersion : Application.version;

        void RefreshCamp(string notice = null, string feedbackKey = null)
        {
            if (_camp == null || !_campOpen) return;
            var checkpoint = _save.Document?.Checkpoint;
            var profile = _save.Document?.Profile;
            var block = DepartBlock();
            var characterContent = _boot.Combat?.Content ?? _boot.ContentDatabase;
            var characterDef = CharacterCatalog.Selected(characterContent);
            string startingSkillNameKey = null;
            if (characterDef != null && characterContent != null)
            {
                SkillDef skillDef;
                if (characterContent.Skills.TryGet(characterDef.StartingSkill, out skillDef)) startingSkillNameKey = skillDef.NameKey;
            }
            string message = feedbackKey != null ? _campText.Format(feedbackKey)
                : notice ?? (block != null ? _campText.Format(block) : null);
            var characters = new List<CampCharacterOption>();
            foreach (var character in PlayableCharacters.All)
            {
                characters.Add(new CampCharacterOption
                {
                    Id = character.Id, NameKey = character.NameKey,
                    Authorized = MetaRules.IsUnlocked(profile, MetaRules.UnlockIdForCharacter(character.Id)),
                    Selected = string.Equals(PlayableCharacters.Selected.Id, character.Id, StringComparison.Ordinal),
                });
            }
            _camp.Present(_campText, new CampView
            {
                Loadout = _loadout,
                Last = CampLastRun.From(profile, profile?.StoryState),
                Coins = profile?.GrowthCoins ?? 0,
                ClaimableUkiyo = !MetaRules.IsUnlocked(profile, MetaRules.UkiyoUnlockId)
                    && MetaRules.IsConditionMet(profile, MetaRules.UkiyoUnlockId),
                Characters = characters,
                StartingSkillNameKey = startingSkillNameKey,
                PassiveDescKey = characterDef != null ? characterDef.PassiveDescKey : null,
                CanDepart = block == null,
                CanResume = checkpoint != null && SaveUsable() && CanResumeCheckpoint(checkpoint),
                Notice = message,
                PracticeSeen = _practiceSeen,
            });
        }

        void CampToggle(string id)
        {
            if (!_campOpen || _loadout == null) return;
            var result = _loadout.Toggle(id);
            RefreshCamp(null, result == LoadoutToggle.Locked ? "camp.loadout.locked" : null);
        }

        void CampCharacter(string id)
        {
            if (!_campOpen || _loadout == null) return;
            var option = PlayableCharacters.Find(id);
            if (option == null) return;
            if (!MetaRules.IsUnlocked(_save.Document?.Profile, MetaRules.UnlockIdForCharacter(id)))
            {
                RefreshCamp(null, "camp.character.locked");
                return;
            }
            PlayableCharacters.Select(id);
            RefreshCamp();
        }

        void CampPractice()
        {
            if (!_campOpen || Run != null) return;
            CloseCamp();
            StartPractice();
        }

        void CampDepart()
        {
            if (!_campOpen || Run != null) return;
            if (!CanDepartFromCamp())
            {
                RefreshCamp();
                return;
            }

            if (_save.Document?.Checkpoint != null)
            {
                _menus.ConfirmNewRun(ConfirmNewRunDepart);
                return;
            }

            DepartFullJourney();
        }

        void ConfirmNewRunDepart()
        {
            if (!_campOpen || Run != null) return;
            var abandoned = _save.AbandonCheckpoint(PlayableCharacters.SelectedId, CurrentVersion(), _story?.ExportState());
            if (!abandoned.Completed)
            {
                RefreshCamp(null, "camp.meta.saveFailed");
                return;
            }
            DepartFullJourney();
        }

        void DepartFullJourney()
        {
            CloseCamp();
            StartFullJourney(false, LockedWorlds());
        }

        // ---- 局外解锁、永久天赋与图鉴/历史面板 ----

        /// <summary>购买或领取一项局外解锁;返回结果并刷新界面。</summary>
        public UnlockPurchase PurchaseUnlock(string unlockId)
        {
            var result = _save.TryUnlock(unlockId, out _);
            string notice = result == UnlockPurchase.Bought ? "meta.notice.unlockBought"
                : result == UnlockPurchase.AlreadyOwned ? "meta.notice.unlockOwned"
                : result == UnlockPurchase.Short ? "meta.notice.short"
                : result == UnlockPurchase.Locked ? "meta.notice.unlockLocked"
                : "meta.notice.saveFailed";
            LastMetaNotice = notice;
            if (_campOpen) RefreshCamp();
            if (_metaPanel != null && _metaPanel.IsOpen) RefreshMeta();
            return result;
        }

        /// <summary>领取浮世绘入门资格(首次抵达第 2 层后可免费领取一次,仅对新局生效)。</summary>
        public UnlockPurchase ClaimUkiyo() => PurchaseUnlock(MetaRules.UkiyoUnlockId);

        /// <summary>升级一项永久天赋(从新局生效;有未完成局时拒绝)。</summary>
        public TalentPurchase UpgradeTalent(string talentId)
        {
            var result = _save.TryUpgradeTalent(talentId, out _);
            LastMetaNotice = result == TalentPurchase.Bought ? "meta.notice.talentBought"
                : result == TalentPurchase.Maxed ? "meta.notice.talentMaxed"
                : result == TalentPurchase.Short ? "meta.notice.short"
                : result == TalentPurchase.Blocked ? "meta.notice.activeRun"
                : "meta.notice.saveFailed";
            if (_campOpen) RefreshCamp();
            if (_metaPanel != null && _metaPanel.IsOpen) RefreshMeta();
            return result;
        }

        /// <summary>最近一次局外操作的结果提示键(供界面/测试查看)。</summary>
        public string LastMetaNotice { get; private set; }

        void OpenMeta(MetaPanelKind kind)
        {
            if (!_campOpen) return;
            _metaKind = kind;
            _metaPanel ??= new MetaScreen();
            _boot.Ui.PushModal(_metaPanel);
            RefreshMeta();
        }

        void RefreshMeta()
        {
            if (_metaPanel == null || !_metaPanel.IsOpen) return;
            _metaPanel.Present(BuildMetaView(_metaKind), OnMetaPicked);
        }

        MetaView BuildMetaView(MetaPanelKind kind)
        {
            var profile = _save.Document?.Profile ?? new ProgressProfile();
            var content = _boot.Combat?.Content;
            var view = new MetaView
            {
                TitleKey = kind == MetaPanelKind.Unlocks ? "meta.title.unlocks"
                    : kind == MetaPanelKind.Talents ? "meta.title.talents"
                    : kind == MetaPanelKind.Codex ? "meta.title.codex" : "meta.title.history",
                Coins = profile.GrowthCoins,
                Notice = string.IsNullOrEmpty(LastMetaNotice) ? null : _boot.Localizer.Get(LastMetaNotice),
            };
            if (kind == MetaPanelKind.Unlocks)
            {
                foreach (var def in MetaRules.UnlockCatalog(content))
                {
                    bool owned = MetaRules.IsUnlocked(profile, def.Id);
                    bool condition = MetaRules.IsConditionMet(profile, def.Id);
                    string detail = owned ? _boot.Localizer.Get("meta.unlock.owned")
                        : !condition ? _boot.Localizer.Get("meta.unlock.condition.layer2")
                        : _boot.Localizer.Get(def.Cost > 0 ? "meta.unlock.cost" : "meta.unlock.free");
                    if (!owned && condition && def.Cost > 0 && profile.GrowthCoins < def.Cost)
                        detail += "\n" + _boot.Localizer.Get("meta.unlock.short");
                    view.Rows.Add(new MetaRow
                    {
                        Id = def.Id,
                        Title = _boot.Localizer.Get(def.NameKey),
                        Detail = detail,
                        ActionKind = "unlock",
                        ActionLabelKey = owned ? null : def.Cost == 0 ? "meta.action.claim" : "meta.action.buy",
                        Enabled = !owned && condition,
                    });
                }
            }
            else if (kind == MetaPanelKind.Talents)
            {
                foreach (var def in MetaRules.Talents)
                {
                    int level = MetaRules.TalentLevel(profile, def.Id);
                    int next = MetaRules.TalentNextCost(profile, def.Id);
                    string detail = _boot.Localizer.Get("meta.talent.level", new LocArgs { { "level", level }, { "max", def.MaxLevel } });
                    if (next >= 0)
                        detail += "\n" + _boot.Localizer.Get("meta.talent.next", new LocArgs { { "coins", next } });
                    view.Rows.Add(new MetaRow
                    {
                        Id = def.Id,
                        Title = _boot.Localizer.Get(def.NameKey) + " · " + _boot.Localizer.Get(def.DescKey),
                        Detail = detail,
                        ActionKind = "talent",
                        ActionLabelKey = next >= 0 ? "meta.action.upgrade" : null,
                        Enabled = next >= 0,
                    });
                }
                var effects = MetaRules.TalentEffectsFor(profile);
                view.Summary = _boot.Localizer.Get("meta.talent.summary", new LocArgs
                {
                    { "damage", effects.DirectDamagePercent }, { "health", effects.MaxHealthPercent },
                    { "total", effects.TotalDirectPercent }, { "cap", MetaRules.MaxDirectAmplificationPercent },
                });
            }
            else if (kind == MetaPanelKind.Codex)
            {
                var codex = MetaRules.BuildCodex(_boot.CrossingContent ?? content, profile);
                view.Summary = _boot.Localizer.Get("meta.codex.summary", new LocArgs
                {
                    { "discovered", codex.DiscoveredCount }, { "seen", codex.SeenCount }, { "total", codex.Total },
                });
                if (_save.Document?.Checkpoint != null) view.Notice = _boot.Localizer.Get("meta.notice.activeRun");
                foreach (var category in codex.Categories)
                {
                    view.Rows.Add(new MetaRow
                    {
                        Id = category.Key,
                        Title = _boot.Localizer.Get(category.TitleKey),
                        Detail = _boot.Localizer.Get("meta.codex.category", new LocArgs
                        {
                            { "discovered", category.DiscoveredCount }, { "seen", category.SeenCount }, { "total", category.Total },
                        }),
                    });
                    foreach (var entry in category.Entries)
                    {
                        string state = entry.State == CodexState.Discovered ? _boot.Localizer.Get("meta.codex.discovered")
                            : entry.State == CodexState.Seen ? _boot.Localizer.Get("meta.codex.seen") : _boot.Localizer.Get("meta.codex.unknown");
                        view.Rows.Add(new MetaRow
                        {
                            Id = entry.Id,
                            Title = entry.State == CodexState.Unknown ? _boot.Localizer.Get("meta.codex.unknownName") : _boot.Localizer.Get(entry.NameKey),
                            Detail = state,
                        });
                    }
                }
            }
            else
            {
                view.Summary = _boot.Localizer.Get("meta.history.summary", new LocArgs
                {
                    { "count", profile.History?.Count ?? 0 }, { "capacity", MetaRules.HistoryCapacity },
                });
                if (_save.Document?.Checkpoint != null) view.Notice = _boot.Localizer.Get("meta.notice.activeRun");
                var history = profile.History ?? new List<RunHistoryEntry>();
                for (int i = 0; i < history.Count; i++)
                {
                    var entry = history[i];
                    var characterDef = PlayableCharacters.Find(entry.CharacterId);
                    string character = characterDef != null ? _boot.Localizer.Get(characterDef.NameKey) : entry.CharacterId;
                    string title = _boot.Localizer.Get("meta.history.row", new LocArgs
                    {
                        { "outcome", _boot.Localizer.Get("camp.outcome." + entry.Outcome) }, { "character", character },
                        { "layer", entry.Layer }, { "rooms", entry.RoomsReached },
                    });
                    string detail = _boot.Localizer.Get("meta.history.detail", new LocArgs
                    {
                        { "time", entry.ElapsedSeconds.ToString("0") }, { "version", entry.Version },
                        { "difficulty", _boot.Localizer.Get(entry.FixedDifficulty ? "meta.history.fixed" : "meta.history.dynamic") },
                        { "kills", entry.Kills },
                    }) + "\n" + _boot.Localizer.Get("journey.results.seed", new LocArgs { { "seed", entry.SeedText } });
                    string buildText = HistoryBuildText(entry.Build);
                    if (!string.IsNullOrEmpty(buildText))
                        detail += "\n" + _boot.Localizer.Get("meta.history.build", new LocArgs { { "build", buildText } });
                    view.Rows.Add(new MetaRow
                    {
                        Id = i.ToString(System.Globalization.CultureInfo.InvariantCulture),
                        Title = title, Detail = detail,
                        ActionKind = "replay", ActionLabelKey = "meta.action.replay", Enabled = true,
                    });
                }
            }

            return view;
        }

        string HistoryBuildText(HistoryBuild build)
        {
            if (build == null) return string.Empty;
            var content = _boot.Combat?.Content;
            var names = new List<string>();
            if (build.Weapons != null)
                foreach (var weapon in build.Weapons)
                {
                    if (weapon == null || string.IsNullOrEmpty(weapon.Id)) continue;
                    names.Add(content != null && content.Weapons.TryGet(weapon.Id, out var def) ? _boot.Localizer.Get(def.NameKey) : weapon.Id);
                }
            if (build.Relics != null)
                foreach (var relic in build.Relics)
                {
                    if (string.IsNullOrEmpty(relic)) continue;
                    names.Add(content != null && content.Relics.TryGet(relic, out var def) ? _boot.Localizer.Get(def.NameKey) : relic);
                }
            if (build.Skills != null)
                foreach (var skill in build.Skills)
                {
                    if (string.IsNullOrEmpty(skill)) continue;
                    names.Add(content != null && content.Skills.TryGet(skill, out var def) ? _boot.Localizer.Get(def.NameKey) : skill);
                }
            return string.Join(" / ", names);
        }

        void OnMetaPicked(MetaRow row)
        {
            if (row == null) return;
            if (row.ActionKind == "unlock") PurchaseUnlock(row.Id);
            else if (row.ActionKind == "talent") UpgradeTalent(row.Id);
            else if (row.ActionKind == "replay")
            {
                var history = _save.Document?.Profile?.History;
                if (history == null || !int.TryParse(row.Id, out int index) || index < 0 || index >= history.Count) return;
                var entry = history[index];
                _metaPanel?.Close();
                CloseCamp();
                StartFullJourneyFromSeed(entry.Seed, entry.FixedDifficulty);
            }
        }

        void CampResume()
        {
            if (!_campOpen || Run != null) return;
            CloseCamp();
            Resume();
        }

        /// <summary>
        /// 进入练习(J01):无致死风险的田园房间,亲手完成各项操作。
        /// 练习用自己的临时局与构筑,不写断点、不结算、不记叙事;离开时全部丢弃。
        /// </summary>
        void StartPractice()
        {
            if (_disposed || Run != null || _inPractice || !_boot.Flow.CanTransition(FlowStateId.RunIntro)) return;
            _boot.Flow.TransitionTo(FlowStateId.RunIntro);
            _finished = false;
            try
            {
                _boot.Ui.CloseAllModals();
                _menus.HideStory();
                _boot.TimeControl.ResetRun();
                // 练习始终用单层内容:不碰样局内容,也不续任何断点。
                _boot.RenewCombat(false);
                _started = true;
                _boot.Transitions.BeginRun();
                _boot.Rendering.Style.ApplyEnvironment(_boot.MainCamera);
                Player = PlayerFactory.Create(new PlayerDependencies
                {
                    Config = _boot.Tuning.Player, Combat = _boot.Combat, Displacement = _boot.Displacement,
                    Input = _boot.Input, Interactions = _boot.Interactions, View = _boot.Views,
                }, Vector3.zero, 0f);
                Run = RunState.Start(_boot.Combat.Content, unchecked((ulong)(Guid.NewGuid().GetHashCode() & int.MaxValue)), Player.Build);
                _runId = "pc-" + Guid.NewGuid().ToString("N");
                _checkpoint = null;
                _savedState = null;
                _pendingSettlement = false;
                _inPractice = true;
                _practiceSeen = true;
                AttachRun(false);
                _practice = new PracticeSession(_boot, _campText ??= new CampText(_boot), Run, Player, LeavePractice);
                Enter(_boot.Layouts.Resolve(Run.CurrentRoom));
                Debug.Log($"[Shards] Practice start seed={Run.Seed} layout={Run.CurrentRoom.TemplateId}");
            }
            catch (Exception error) { Fail(error); }
        }

        /// <summary>离开练习:只回收场景,不做结算、不写存档,然后回营地。</summary>
        void LeavePractice()
        {
            if (!_inPractice) return;
            _inPractice = false;
            _practice?.Dispose();
            _practice = null;
            Retire();
            Run = null;
            _runId = null;
            _checkpoint = null;
            _savedState = null;
            if (_boot.Flow.CanTransition(FlowStateId.MainMenu))
            {
                _boot.Flow.TransitionTo(FlowStateId.MainMenu);
                EnterCamp();
            }
        }

        bool HasRestorableArchive()
        {
            foreach (var archive in _save.ListArchives())
                if (archive.CanRestore) return true;
            return false;
        }

        /// <summary>恢复前先核对样局内容与断点房间布局均可解析；缺配置时保留原进度，不进入空场景。</summary>
        bool CanResumeCheckpoint(CrossingCheckpoint checkpoint)
        {
            if (checkpoint == null) return false;
            if (!checkpoint.IsFullJourney && !_boot.CrossingAvailable) return false;
            if (checkpoint.History == null || checkpoint.History.Count == 0) return false;
            try
            {
                for (int i = 0; i < checkpoint.History.Count; i++) _boot.Layouts.Resolve(checkpoint.History[i]);
                if (checkpoint.Doors != null)
                    for (int i = 0; i < checkpoint.Doors.Count; i++) _boot.Layouts.Resolve(checkpoint.Doors[i]);
                if (checkpoint.DoorHistory != null)
                    for (int i = 0; i < checkpoint.DoorHistory.Count; i++)
                    {
                        var route = checkpoint.DoorHistory[i];
                        if (route == null) continue;
                        for (int j = 0; j < route.Count; j++) _boot.Layouts.Resolve(route[j]);
                    }
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        void RetryOpen()
        {
            OpenProfile();
            ShowMainMenu();
        }

        void ConfirmBackupRestore() =>
            _menus.RecoveryDialog("journey.save.backupTitle", "journey.save.backup", "journey.save.restore", () => HandleRestore(_save.Restore()));

        void ShowArchives() => _menus.ChooseArchive(_save.ListArchives(), id => HandleRestore(_save.RestoreArchive(id)));

        void HandleRestore(ProgressWrite write)
        {
            try { _save.Open(); }
            catch (Exception error) { Debug.LogWarning($"[Shards] 恢复后重新读取失败: {error.Message}"); }
            if (write == ProgressWrite.Saved)
            {
                if (_story != null && _save.Document?.Profile != null && !string.IsNullOrEmpty(_save.Document.Profile.StoryState))
                {
                    try { _story.ImportState(_save.Document.Profile.StoryState); }
                    catch (Exception error) { Debug.LogWarning($"[Shards] 恢复后叙事状态读取失败: {error.Message}"); }
                }
                ShowMainMenu(T("journey.save.restored"));
                return;
            }
            if (write == ProgressWrite.Changed)
            {
                ShowMainMenu(T("journey.save.conflict"));
                return;
            }
            ShowMainMenu(T(write == ProgressWrite.Invalid ? "journey.save.damaged" : "journey.save.unavailable"));
        }

        void ShowStoryArchive()
        {
            bool replay = _story != null && _story.HasEnding && _story.Pending.Count == 0;
            _menus.ShowArchive(_story?.Archive ?? Array.Empty<StoryArchiveEntry>(), null, replay ? (Action)ReplayEnding : null);
        }

        /// <summary>重看已见结局：只播放归档文本，不改故事状态，也不再次结算或发奖。</summary>
        void ReplayEnding()
        {
            if (_story == null || _disposed) return;
            var ending = _story.Ending;
            if (ending == null || ending.Count == 0) return;
            int index = 0;
            Action next = null;
            next = () =>
            {
                if (_disposed) return;
                if (index >= ending.Count)
                {
                    _menus.HideStory();
                    return;
                }
                var entry = ending[index++];
                float seconds = Mathf.Clamp(entry.Text.Length * 0.06f, 2.5f, 12f);
                _menus.ShowStory(entry.Text, seconds, next);
            };
            next();
        }

        void OnModals()
        {
            _lastModalFrame = Time.frameCount;
            if (Player && _boot.Ui.IsModalOpen) Player.Weapons.SetPrimaryHeld(false);
        }

        /// <summary>
        /// 进入五层完整旅程(数据驱动路线与五层断点)。营地/主菜单入口接线归后续整合。
        /// lockedWorlds 由 WP-03 的解冻快照传入;为空表示全部世界默认可用。
        /// </summary>
        public void StartFullJourney(bool fixedDifficulty = false, System.Collections.Generic.IReadOnlyCollection<string> lockedWorlds = null)
        {
            _menus.CloseMain();
            _lockedWorlds = lockedWorlds;
            StartRun(false, true, fixedDifficulty);
        }

        /// <summary>按历史记录里的种子重开一局五层旅程(J06):不覆盖原历史,重新分配局号与局内状态。</summary>
        public void StartFullJourneyFromSeed(ulong seed, bool fixedDifficulty = false, string characterId = null)
        {
            if (!string.IsNullOrEmpty(characterId) && PlayableCharacters.Find(characterId) != null
                && MetaRules.IsUnlocked(_save.Document?.Profile, MetaRules.UnlockIdForCharacter(characterId)))
                PlayableCharacters.Select(characterId);
            _menus.CloseMain();
            _lockedWorlds = LockedWorlds();
            StartRun(false, true, fixedDifficulty, seed);
        }

        /// <summary>保留 main 原有的单参私有开局入口签名(既有世界 PlayMode 用例经反射调用它)。</summary>
        void Start(bool crossing) => StartRun(crossing, false, false);

        void StartRun(bool crossing, bool fullJourney, bool fixedDifficulty, ulong? seedOverride = null)
        {
            if (_disposed || !_boot.Flow.CanTransition(FlowStateId.RunIntro)) return;
            _boot.Flow.TransitionTo(FlowStateId.RunIntro);
            _finished = false;
            try
            {
                _boot.Ui.CloseAllModals();
                _menus.HideStory();
                _boot.TimeControl.ResetRun();
                // 完整旅程使用主内容库(crossing=false);两层样局使用样局内容库。
                if (_started || crossing || fullJourney) _boot.RenewCombat(crossing);
                // 练习不占用启动种子:第一次正式局仍然用 -shardsSeed 指定的种子。
                var seed = seedOverride ?? (!_formalStarted && _boot.Options.Seed.HasValue ? unchecked((ulong)_boot.Options.Seed.Value)
                    : unchecked((ulong)(Guid.NewGuid().GetHashCode() & int.MaxValue)));
                _started = true;
                _formalStarted = true;
                _boot.Transitions.BeginRun();
                _boot.Rendering.Style.ApplyEnvironment(_boot.MainCamera);
                Player = PlayerFactory.Create(new PlayerDependencies
                {
                    Config = _boot.Tuning.Player, Combat = _boot.Combat, Displacement = _boot.Displacement,
                    Input = _boot.Input, Interactions = _boot.Interactions, View = _boot.Views,
                }, Vector3.zero, 0f);
                Run = fullJourney ? RunState.StartJourney(_boot.Combat.Content, seed, Player.Build, fixedDifficulty, _lockedWorlds)
                    : crossing ? RunState.StartCrossing(_boot.Combat.Content, seed, Player.Build)
                    : RunState.Start(_boot.Combat.Content, seed, Player.Build);
                _runId = (fullJourney ? "fj-" : crossing ? "cx-" : "pr-") + Guid.NewGuid().ToString("N");
                _checkpoint = null;
                _savedState = null;
                _pendingSettlement = false;
                if (_story != null)
                {
                    try
                    {
                        if (_story.HasActiveRun && !_story.IsRunEnded) _story.Observe(AbandonedSnapshot());
                        _story.BeginRun(fullJourney ? StoryRunMode.FullJourney
                            : crossing ? StoryRunMode.CrossingSample : StoryRunMode.Prototype, Run.Seed);
                    }
                    catch (Exception error) { Debug.LogWarning($"[Shards] 叙事开局失败: {error.Message}"); }
                }
                ApplyMetaToRun();
                // 永久天赋「回光」等来源授予的复活次数:每局新开时发一次,续玩按断点里的已扣次数恢复。
                var reviveCharges = MetaRules.TalentEffectsFor(_save.Document?.Profile).ReviveCharges;
                if (reviveCharges > 0) Run.GrantRevive(reviveCharges);
                AttachRun(crossing);
                if (Run.UsesCheckpoint) SaveCheckpoint();
                else PersistStory();
                ObserveStory();
                Enter(_boot.Layouts.Resolve(Run.CurrentRoom));
            }
            catch (Exception error) { Fail(error); }
        }

        void Resume()
        {
            if (_disposed) return;
            if (!_boot.Flow.CanTransition(FlowStateId.RunIntro)
                || (!_boot.CrossingAvailable && _save.Document?.Checkpoint?.IsFullJourney != true))
            {
                ShowMainMenu(T("journey.save.unavailable"));
                return;
            }
            var read = _save.Read;
            if (read == null || read.Status != ProgressStatus.Ready || _save.LegacyUpgradeFailed)
            {
                ShowMainMenu(T("journey.save.unavailable"));
                return;
            }
            var checkpoint = _save.Document?.Checkpoint;
            if (checkpoint == null)
            {
                ShowMainMenu();
                return;
            }
            if (!CanResumeCheckpoint(checkpoint))
            {
                ShowMainMenu(T("journey.save.unavailable"));
                return;
            }
            // WP-13:断点记着这一局用的角色;旧断点没有这个字段时按默认角色(骑士)继续。
            if (!string.IsNullOrEmpty(checkpoint.CharacterId) && PlayableCharacters.Find(checkpoint.CharacterId) != null)
                PlayableCharacters.Select(checkpoint.CharacterId);
            _boot.Flow.TransitionTo(FlowStateId.RunIntro);
            _finished = false;
            try
            {
                _boot.Ui.CloseAllModals();
                _menus.HideStory();
                _boot.TimeControl.ResetRun();
                _boot.RenewCombat(checkpoint.IsFullJourney ? false : true);
                _started = true;
                _formalStarted = true;
                _boot.Transitions.BeginRun();
                _boot.Rendering.Style.ApplyEnvironment(_boot.MainCamera);
                Player = PlayerFactory.Create(new PlayerDependencies
                {
                    Config = _boot.Tuning.Player, Combat = _boot.Combat, Displacement = _boot.Displacement,
                    Input = _boot.Input, Interactions = _boot.Interactions, View = _boot.Views,
                }, Vector3.zero, 0f);
                Run = checkpoint.Restore(_boot.Combat.Content, Player.Build);
                _runId = checkpoint.RunId;
                _checkpoint = checkpoint;
                _lockedWorlds = checkpoint.LockedWorlds;
                _savedState = null;
                _pendingSettlement = false;
                ApplyMetaToRun();
                if (_story != null && !_story.HasActiveRun && !string.IsNullOrEmpty(checkpoint.StoryState))
                {
                    try { _story.ImportState(checkpoint.StoryState); }
                    catch (Exception error) { Debug.LogWarning($"[Shards] 断点叙事状态读取失败: {error.Message}"); }
                }
                Debug.Log($"[Shards] Resume run={_runId} seed={Run.Seed} room={Run.CurrentRoom} phase={Run.Phase}");
                AttachRun(true, checkpoint.Trade);
                ObserveStory();
                Enter(_boot.Layouts.Resolve(Run.CurrentRoom));
            }
            catch (Exception error)
            {
                // 恢复失败时清掉半成品并回到主菜单，保留原进度，不留下空场景。
                Debug.LogWarning($"[Shards] 恢复断点失败，原进度保持不变: {error.Message}");
                Retire();
                Run = null;
                if (_boot.Flow.CanTransition(FlowStateId.MainMenu))
                {
                    _boot.Flow.TransitionTo(FlowStateId.MainMenu);
                    ShowMainMenu(T("journey.save.unavailable"));
                }
                else Fail(error);
            }
        }

        void AttachRun(bool crossing, TradeLedger restored = null)
        {
            Timing = new JourneyTiming(Run, _boot.GetComponent<JourneyPilot>());
            Debug.Log($"[Shards] Run seed={Run.Seed}");
            _menuAudio?.Dispose();
            _menuAudio = null;
            _audio = new JourneyAudio(_boot);
            _hud = new FieldHud(_boot);
            var profile = _save.Document?.Profile;
            Predicate<ContentDef> unlocked = Run.IsFullJourney ? (def => MetaRules.IsItemUnlocked(profile, def)) : (Predicate<ContentDef>)(_ => true);
            _market = new RunMarket(Run.Build, HasFutureModChoice, unlocked, restored);
            var effects = MetaRules.TalentEffectsFor(profile);
            if (effects.StartingCoins > 0) _market.Credit("meta.talent.purse", effects.StartingCoins);
            if (effects.StartingRerolls > 0) _market.CreditRerolls("meta.talent.reroll", effects.StartingRerolls);
            _loot = new LootPanels(_boot, Run, CanRedraw, TryRedraw, () => _market?.Rerolls ?? 0);
            _loot.RewardClosed += OnRewardClosed;
            Run.Build.Context.Bus.Subscribe<CombinationRegisteredEvent>(OnCombinationRegistered, this);
            Run.Build.Context.Bus.Subscribe<BuildChangedEvent>(OnBuildChanged, this);
            Run.Build.Context.Bus.Subscribe<UnitKilledEvent>(OnUnitKilled, this);
            Run.Revived -= OnRevived;
            Run.Revived += OnRevived;
            _metaSubscribed = true;
            _shownCueId = null;
            _doorTime = Time.realtimeSinceStartupAsDouble;
        }

        /// <summary>把局外解锁、永久天赋与图鉴里的组合登记应用到本局(新局/续玩都可调用;实践局不走这里)。</summary>
        void ApplyMetaToRun()
        {
            if (Run == null) return;
            var profile = _save.Document?.Profile;
            Run.Build.UnlockedFilter = Run.IsFullJourney ? new Func<ContentDef, bool>(def => MetaRules.IsItemUnlocked(profile, def)) : null;
            var effects = MetaRules.TalentEffectsFor(profile);
            _metaTalentSource ??= new object();
            if (Run.Build.Player != null && Run.Build.Player.Stats != null)
            {
                float healed = MetaRules.ApplyTalentModifiers(Run.Build.Player, effects, _metaTalentSource);
                if (healed > 0f) Run.Build.Player.Heal(healed);
            }
            if (Run.Build.Combinations != null && profile?.CodexCombinations != null)
                Run.Build.Combinations.RestoreRegistered(profile.CodexCombinations);
            // WP-13:角色数据表里的基础差异之外,把选中角色的起始主动技能与专属被动装到本局。
            var characterContent = _boot.Combat?.Content ?? _boot.ContentDatabase;
            var characterDef = CharacterCatalog.Selected(characterContent);
            if (characterDef != null) CharacterRunSetup.Apply(Run.Build, characterContent, characterDef);
        }

        bool HasFutureModChoice()
        {
            if (Run == null || Run.IsEnded || Run.CurrentRoom == null) return false;
            var offer = Run.Reward;
            if (offer != null && !offer.IsResolved && offer.Category == RewardCategory.Mod) return true;
            var room = Run.CurrentRoom;
            if (Run.IsCrossing) return room.Layer < 2 || (room.Layer == 2 && room.Step < 6);
            if (Run.IsFullJourney) return room.Function != Function.Boss || room.Layer < Run.TotalLayers;
            return room.Layer == 1 && room.Step < 6;
        }

        bool CanRedraw(RewardOffer offer)
        {
            if (Run == null || _market == null || offer == null) return false;
            if (offer != Run.Reward || offer.Category != RewardCategory.Mod) return false;
            if (offer.Bonus == HardRewardBonus.RarityUp || offer.IsResolved || offer.Pending != null) return false;
            if (offer.PicksTaken != 0 || offer.Candidates.Any(c => c.IsTaken)) return false;
            return _market.Rerolls > 0;
        }

        bool TryRedraw(RewardOffer offer)
        {
            if (Run == null || _market == null || offer != Run.Reward) return false;
            try
            {
                int seq = _market.Capture().Redraws.Count;
                string operationId = $"{_runId}:r{Run.CurrentRoom.RoomIndex}:redraw:{seq}";
                var stream = Run.Random.CreateStream("redraw", Run.CurrentRoom.RoomIndex, seq);
                if (!_market.TryRedrawMods(operationId, offer, stream, out var next)) return false;
                if (!Run.ReplaceReward(next)) throw new InvalidOperationException("新奖励未能安装。");
                if (Run.UsesCheckpoint) SaveCheckpoint();
                else PersistStory();
                Debug.Log($"[Shards] Redraw room={Run.CurrentRoom.RoomIndex} seq={seq} pool=" +
                    string.Join(",", next.Candidates.Select(c => c.Def.Id)));
                return true;
            }
            catch (Exception error)
            {
                Debug.LogWarning($"[Shards] 重掷失败: {error.Message}");
                return false;
            }
        }

        void ObserveStory()
        {
            // 练习与正式进度隔离:练习里的任何观察都不进叙事/图鉴记录。
            if (_inPractice) return;
            ObserveMeta();
            if (_story != null && Run != null)
            {
                try { _story.Observe(StorySnapshotMapper.FromRun(Run)); }
                catch (Exception error) { Debug.LogWarning($"[Shards] 叙事观察失败: {error.Message}"); }
            }
            PersistStory();
        }

        /// <summary>
        /// 记录本局的图鉴三态与里程碑(不立即写盘,随断点或结算一并持久化):
        /// 首次遇到的世界/敌人/奖励候选/商品记「初见」,实际选择或携带的角色/构筑、击杀的敌人与清空战斗房后的世界/敌人记「已发现」;
        /// 只有五层完整旅程抵达第 2 层才授予 reach.layer2。
        /// </summary>
        void ObserveMeta()
        {
            if (_inPractice || Run == null) return;
            if (_save.Document == null && !SaveUsable()) return;
            ProgressProfile profile = _save.EnsureProfile();
            MetaRules.RecordDiscovered(profile, "character." + PlayableCharacters.SelectedId);
            var room = Run.CurrentRoom;
            if (room != null)
            {
                bool clearedCombat = room.HasEnemies && Run.Phase == RunPhase.RoomCleared;
                if (!string.IsNullOrEmpty(room.WorldId))
                {
                    if (clearedCombat) MetaRules.RecordDiscovered(profile, room.WorldId);
                    else MetaRules.RecordSeen(profile, room.WorldId);
                }
                if (Run.IsFullJourney) MetaRules.RecordReachedLayer(profile, room.Layer);
                var encounter = room.Encounter;
                if (encounter?.Waves != null)
                {
                    for (int w = 0; w < encounter.Waves.Count; w++)
                    {
                        var enemies = encounter.Waves[w]?.Enemies;
                        if (enemies == null) continue;
                        for (int e = 0; e < enemies.Count; e++)
                        {
                            string enemyId = enemies[e]?.EnemyId;
                            if (string.IsNullOrEmpty(enemyId)) continue;
                            if (clearedCombat) MetaRules.RecordDiscovered(profile, enemyId);
                            else MetaRules.RecordSeen(profile, enemyId);
                        }
                    }
                }
            }
            if (Run.Reward?.Candidates != null)
                foreach (var candidate in Run.Reward.Candidates)
                    if (candidate?.Def != null) MetaRules.RecordSeen(profile, candidate.Def.Id);
            RecordBuildCodex(profile);
        }

        /// <summary>消耗一次复活后:显示提示并把已扣的复活次数随断点保存(不改变房初快照的其他部分)。</summary>
        void OnRevived(RunState run)
        {
            if (_inPractice || !ReferenceEquals(Run, run)) return;
            _menus.Banner(T("journey.revive.banner"), 3f);
            PersistStory();
        }

        /// <summary>实际击杀敌人记「已发现」(召唤物等不在房间编组里的敌人在此补齐)。</summary>
        void OnUnitKilled(UnitKilledEvent evt)
        {
            if (_inPractice || Run == null || evt?.Unit == null || evt.Unit.Faction != Faction.Enemy) return;
            if (_save.Document == null && !SaveUsable()) return;
            string id = evt.Unit.Id;
            int marker = string.IsNullOrEmpty(id) ? -1 : id.IndexOf('#');
            if (marker > 0) id = id.Substring(0, marker);
            if (!string.IsNullOrEmpty(id)) MetaRules.RecordDiscovered(_save.EnsureProfile(), id);
        }

        void RecordBuildCodex(ProgressProfile profile)
        {
            if (profile == null || Run == null) return;
            var build = Run.Build;
            if (build.Weapons != null)
                foreach (var weapon in build.Weapons.GetCarried())
                {
                    MetaRules.RecordDiscovered(profile, weapon.Def.Id);
                    for (int slot = 0; slot < weapon.ModSlotCount; slot++)
                    {
                        var mod = weapon.GetMod(slot);
                        if (mod != null) MetaRules.RecordDiscovered(profile, mod.Def.Id);
                    }
                }
            if (build.Mods != null)
                foreach (var mod in build.Mods.GetAll()) MetaRules.RecordDiscovered(profile, mod.Def.Id);
            if (build.Relics != null)
                foreach (var relic in build.Relics.Items) MetaRules.RecordDiscovered(profile, relic.Def.Id);
            if (build.Boons != null)
                foreach (var boon in build.Boons.Items) MetaRules.RecordDiscovered(profile, boon.Def.Id);
            if (build.Skills != null)
                foreach (var skill in build.Skills.GetEquipped()) MetaRules.RecordDiscovered(profile, skill.Def.Id);
        }

        void OnCombinationRegistered(CombinationRegisteredEvent evt)
        {
            if (_inPractice || Run == null || evt?.Status?.Def == null) return;
            if (_save.Document == null && !SaveUsable()) return;
            MetaRules.RecordCombination(_save.EnsureProfile(), evt.Status.Def.Id);
        }

        void OnBuildChanged(BuildChangedEvent evt)
        {
            if (_inPractice || Run == null) return;
            if (_save.Document == null && !SaveUsable()) return;
            RecordBuildCodex(_save.EnsureProfile());
        }

        void PersistStory()
        {
            // 练习与正式进度隔离:练习期间不写存档。
            if (_inPractice) return;
            string state = _story?.ExportState();
            try
            {
                if (Run == null)
                {
                    _save.Save(null, state);
                    return;
                }
                if (Run.IsEnded)
                {
                    SettleRun();
                    return;
                }
                if (!Run.UsesCheckpoint)
                {
                    _save.Save(null, state);
                    return;
                }
                if (Run.Phase == RunPhase.RoomCleared)
                {
                    SaveCheckpoint();
                    return;
                }
                TradeLedger trade = CaptureTrade();
                CrossingCheckpoint checkpoint = _checkpoint != null && _checkpoint.RoomIndex == Run.CurrentRoom.RoomIndex
                    ? _checkpoint.WithStoryState(state, trade, Run.RevivesLeft, Run.RevivesUsed)
                    : CrossingCheckpoint.Capture(Run, _runId, state, trade, PlayableCharacters.SelectedId);
                var write = _save.Save(checkpoint, state);
                if (write == ProgressWrite.Saved) _checkpoint = checkpoint;
            }
            catch (Exception error)
            {
                Debug.LogWarning($"[Shards] 叙事持久化失败: {error.Message}");
            }
        }

        TradeLedger CaptureTrade()
        {
            if (_market == null) return null;
            try { return _market.Capture(); }
            catch (InvalidOperationException)
            {
                Debug.LogWarning("[Shards] 交易提交中无法捕获账本，沿用上次快照。");
                return _checkpoint?.Trade;
            }
        }

        void PresentStoryCues()
        {
            if (_story == null || _disposed) return;
            var pending = _story.Pending;
            if (pending.Count == 0)
            {
                if (_shownCueId != null) _menus.HideStory();
                _shownCueId = null;
                return;
            }
            var cue = pending[0];
            if (cue.Id == _shownCueId) return;
            _shownCueId = cue.Id;
            float seconds = Mathf.Clamp(cue.Text.Length * 0.06f, 2.5f, cue.Kind == StoryCueKind.Ending ? 12f : 7f);
            _menus.ShowStory(cue.Text, seconds, () =>
            {
                if (_disposed) return;
                _story.Dismiss(cue.Id);
                PersistStory();
                PresentStoryCues();
            });
        }

        void Enter(IRoomTemplate template)
        {
            _loading = true;
            _boot.Flow.TransitionTo(FlowStateId.RoomEnter);
            _boot.Input.SetMode(InputMode.Ui);
            Player.Interactor.enabled = false;
            Player.Controller.enabled = false;
            Player.Weapons.SetPrimaryHeld(false);
            Player.Weapons.EndSpecial();
            _boot.Flow.TransitionTo(FlowStateId.RoomTransition);
            var plan = Run.CurrentRoom;
            var context = new ViewModeContext { Subject = Player };
            // 在盖满屏幕的回调中才替换导航数据；即使同档也使用新的房间边界和落点。
            _boot.Transitions.Begin(template.ViewMode, context, () =>
            {
                try
                {
                    ReleaseRoom();
                    if (plan.WorldId == "world.cyberpunk")
                        _boot.Rendering.Style.SetProfile(CyberpunkStyles.Profile);
                    else if (plan.WorldId == "world.watercolor")
                        _boot.Rendering.Style.SetProfile(WatercolorStyles.Profile);
                    else if (plan.WorldId == "world.blueprint")
                        _boot.Rendering.Style.SetProfile(BlueprintStyles.Profile);
                    else if (plan.WorldId == "world.woodcut")
                        _boot.Rendering.Style.SetProfile(WoodcutStyles.Profile);
                    Room = template.Build(new RoomBuildContext
                    {
                        Config = _boot.Tuning.Rooms, Parent = _boot.transform, Style = ResolveStyle,
                    });
                    var issues = RoomValidator.Validate(Room, _boot.Tuning.Rooms);
                    if (issues.Count != 0) throw new Shards.Core.Data.ContentValidationException(issues);
                    var next = Room.CreateViewContext(Player);
                    context.RoomBounds = next.RoomBounds;
                    context.FloorHeight = next.FloorHeight;
                    context.RoomScale = next.RoomScale;
                    Player.Teleport(Room.PlayerSpawn);
                    Player.SnapFacing(Quaternion.Euler(0, Room.PlayerSpawnYaw, 0) * Vector3.forward);
                    _sites = new RiftSites(_boot, Room);
                    _boot.Enemies.BindRoom(Room);
                    if (plan.WorldId == "world.ink") _ink = new InkWorld(_boot, Room);
                    else if (plan.WorldId == "world.papercut") _paperCut = new PaperCutWorld(_boot, Room);
                    else if (plan.WorldId == "world.pixel")
                    {
                        _pixelScenery = new PixelScenery(Room, PixelWorld.GridSize, (template as LayoutRoomTemplate)?.Layout);
                        _pixel = new PixelWorld(_boot, Player);
                    }
                    else if (plan.WorldId == "world.cyberpunk")
                    {
                        CyberpunkContent.EnsureWasp(_boot.Combat.Content);
                        _cyberpunk = new CyberpunkWorld(_boot, Room, (template as LayoutRoomTemplate)?.Layout, plan.Seed);
                    }
                    else if (plan.WorldId == "world.ukiyo")
                    {
                        _ukiyo = new UkiyoWave(_boot, Room, plan.Seed);
                        _ukiyo.Warning += OnUkiyoWarning;
                    }
                    else if (plan.WorldId == "world.comic")
                    {
                        ComicContent.EnsureContent(_boot.Combat.Content);
                        _comic = new ComicWorld(_boot, Room);
                    }
                    else if (plan.WorldId == "world.clay")
                    {
                        _clay = new ClayWorld(_boot, Room, (template as LayoutRoomTemplate)?.Layout, plan.Seed);
                    }
                    else if (plan.WorldId == "world.dunhuang")
                    {
                        _dunhuang = new DunhuangWorld(_boot, Room, Player, (template as LayoutRoomTemplate)?.Layout);
                    }
                    else if (plan.WorldId == "world.woodcut")
                    {
                        _woodcut = new WoodcutWorld(_boot, Room, (template as LayoutRoomTemplate)?.Layout);
                    }
                    else if (plan.WorldId == "world.watercolor") _watercolor = new WatercolorWorld(_boot, Room, (template as LayoutRoomTemplate)?.Layout, plan.Seed);
                    else if (plan.WorldId == "world.impasto")
                    {
                        _impasto = new ImpastoWorld(_boot, Room);
                    }
                    else if (plan.WorldId == "world.porcelain")
                    {
                        // 青花瓷世界没有额外战斗规则，只有釉面布景；走独立分支，不落到田园风场的兜底。
                        _porcelain = new PorcelainWorld(_boot, Room);
                    }
                    else if (plan.WorldId == "world.chalkboard")
                    {
                        _chalkboard = new ChalkboardWorld(_boot, Room, Player);
                    }
                    else if (plan.WorldId == "world.origami")
                    {
                        _origami = new OrigamiWorld(_boot, Room, Player);
                    }
                    else if (plan.WorldId == "world.stainedglass") _glass = new StainedGlassWorld(_boot, Room, plan.Seed);
                    else if (plan.WorldId == "world.sketch")
                    {
                        _sketch = new SketchWorld(_boot, Room, Player, (template as LayoutRoomTemplate)?.Layout);
                    }
                    else if (plan.WorldId == "world.embroidery") _embroidery = new EmbroideryWorld(_boot, Room, Player);
                    else if (plan.WorldId == "world.shadowplay") _shadowplay = new ShadowPlayWorld(_boot, Room, Player, plan.Seed);
                    else if (plan.WorldId == "world.blueprint")
                    {
                        _blueprint = new BlueprintWorld(_boot, Room, (template as LayoutRoomTemplate)?.Layout, plan.Seed);
                    }
                    else
                    {
                        _wind = new PastoralWind(_boot, Room, plan.Seed);
                        _wind.Warning += _audio.WindWarning;
                        _boot.Enemies.WindDirection = () => _wind.Direction;
                        _boot.Enemies.GustRequested += _wind.Gust;
                    }
                    Debug.Log($"[Shards] Enter {plan} layout={Room.TemplateId}");
                }
                catch (Exception error) { Fail(error); }
            });
            _boot.Transitions.WhenFinished(() =>
            {
                if (!Live || plan != Run.CurrentRoom) return;
                try { GrantControl(plan); }
                catch (Exception error) { Fail(error); }
            });
        }

        void SaveCheckpoint()
        {
            // 练习与正式进度隔离:练习期间不写断点。
            if (_inPractice || Run == null || !Run.UsesCheckpoint || Run.IsEnded) return;
            string key = StateKey();
            try
            {
                string story = _story?.ExportState();
                TradeLedger trade = CaptureTrade();
                CrossingCheckpoint checkpoint = CrossingCheckpoint.Capture(Run, _runId, story, trade, PlayableCharacters.SelectedId);
                var write = _save.Save(checkpoint, story);
                _savedState = key;
                if (write == ProgressWrite.Saved)
                {
                    _checkpoint = checkpoint;
                    Debug.Log($"[Shards] Save run={_runId} room={checkpoint.RoomIndex} phase={checkpoint.Phase} picks={(checkpoint.Reward == null ? -1 : checkpoint.Reward.Candidates.Count(c => c.IsTaken))}");
                }
                else Debug.LogWarning($"[Shards] 样局断点写入失败: {write}");
            }
            catch (Exception error)
            {
                _savedState = key;
                Debug.LogWarning($"[Shards] 样局断点写入失败: {error.Message}");
            }
        }

        void SaveIfStateChanged()
        {
            if (_inPractice || Run == null || !Run.UsesCheckpoint || Run.IsEnded || Run.Phase != RunPhase.RoomCleared) return;
            if (StateKey() == _savedState) return;
            SaveCheckpoint();
        }

        string StateKey()
        {
            var reward = Run.Reward;
            string picks = reward == null ? "-" : string.Join("", reward.Candidates.Select(c => c.IsTaken ? "1" : "0"))
                + ":" + reward.PicksTaken + ":" + reward.IsSkipped + ":" + reward.IsHealClaimed
                + ":" + (reward.Pending?.Def.Id ?? "");
            string trade = "-";
            if (_market != null)
            {
                try
                {
                    var ledger = _market.Capture();
                    trade = $"{ledger.Coins}|{ledger.Rerolls}|{ledger.Income.Count}|{ledger.Sold.Count}|{ledger.Declined.Count}|{ledger.Redraws.Count}";
                }
                catch (InvalidOperationException) { }
            }
            return $"{Run.CurrentRoom?.RoomIndex}:{Run.Phase}:{Run.RoomsCleared}:{picks}:{Run.CanUseRestPoint}:{trade}";
        }

        Material ResolveStyle(string slot) => _boot.Rendering.Style.GetMaterial(slot switch
        {
            RoomStyleSlots.Ground => StyleSlot.Ground,
            RoomStyleSlots.Wall => StyleSlot.Wall,
            RoomStyleSlots.Cover => StyleSlot.Wood,
            RoomStyleSlots.Platform => StyleSlot.Platform,
            _ => StyleSlot.Prop,
        });

        void OnHint(ViewModeEntry entry)
        {
            if (Live) _menus.Hint(entry.Profile.Id, entry.FirstTimeThisRun);
        }

        void OnUkiyoWarning()
        {
            if (Live) _menus.Banner(T("ukiyo.warning"), UkiyoWave.Lead);
        }

        /// <summary>
        /// 进房规则横幅的唯一解析入口:田园、水墨、剪纸沿用既有三档文案;其余新增世界取
        /// WorldId + ".rule.name",缺键时回退到田园/水墨的旧横幅,避免显示 ⟦键名⟧;
        /// 水墨 Step 3/6 在此追加直线/回溯提示,彩色玻璃世界追加 crossing.glass。
        /// public 供定向用例直接走生产入口。
        /// </summary>
        public string WorldRuleBanner(RoomPlan plan)
        {
            var worldId = plan != null ? plan.WorldId : null;
            string rule;
            if (worldId == "world.papercut") rule = T("journey.field.rule.papercut");
            else if (worldId == "world.ink") rule = T("crossing.ink");
            else if (worldId == "world.pastoral") rule = T("journey.field.rule");
            else
            {
                var key = worldId + ".rule.name";
                if (!string.IsNullOrEmpty(worldId) && _boot.Localizer.HasKey(key)) rule = T(key);
                else rule = T(_ink == null ? "journey.field.rule" : "crossing.ink");
            }
            if (worldId == "world.ink" && plan != null && (plan.Step == 3 || plan.Step == 6))
                rule += "\n" + T(plan.Step == 3 ? "crossing.line" : "crossing.retrace");
            if (worldId == "world.stainedglass") rule += "\n" + T("crossing.glass");
            return rule;
        }

        void GrantControl(RoomPlan plan)
        {
            _boot.Flow.TransitionTo(FlowStateId.RoomRulePrompt);
            var rule = WorldRuleBanner(plan);
            _menus.Banner(rule, 3.5f);
            RuleShown?.Invoke(plan);
            _boot.Flow.TransitionTo(FlowStateId.RoomSealEntrance);
            _sites.SealEntrance();
            Player.Controller.enabled = true;
            Player.Interactor.enabled = true;
            _boot.Input.SetMode(InputMode.Gameplay);
            _loading = false;
            if (_inPractice)
            {
                // 练习不开正式的门、摊位和叙事:只摆靶子、练习武器、出口裂隙和步骤面板。
                _boot.Flow.TransitionTo(FlowStateId.DoorChoice);
                _practice?.GrantControl(Room, _sites, _hud);
                _menus.Banner(_campText.Format("camp.practice.lore"), 8f);
                Debug.Log($"[Shards] Practice control room={plan.RoomIndex} mode={Room.ViewMode} targets={_practice?.Targets.Count ?? 0}");
                ControlGranted?.Invoke(plan);
                return;
            }

            ObserveStory();
            if (plan.HasEnemies && Run.Phase == RunPhase.RoomCleared)
            {
                _boot.Flow.TransitionTo(FlowStateId.RoomCleared);
                _boot.Flow.TransitionTo(FlowStateId.RoomReward);
                PlaceRewardSite();
                _boot.Flow.TransitionTo(FlowStateId.DoorChoice);
                OpenDoors();
            }
            else if (plan.HasEnemies)
            {
                _boot.Flow.TransitionTo(plan.Function == Function.Boss ? FlowStateId.Boss : FlowStateId.RoomWaves);
                Waves = new EncounterWaves(_boot, Room, plan);
            }
            else
            {
                if (plan.Function == Function.Rest && Run.CanUseRestPoint)
                {
                    _boot.Flow.TransitionTo(FlowStateId.Rest);
                    _sites.AddRest(() =>
                    {
                        if (!InControl || Run.CurrentRoom != plan || !Run.CanUseRestPoint) return;
                        var healed = Run.UseRestPoint();
                        _sites.RemoveRest();
                        _menus.Banner(_boot.Localizer.Get("journey.field.rest") + $" +{healed:0.#}", 2f);
                        Debug.Log($"[Shards] Rest healed={healed} hp={Player.Health}");
                        if (Run.UsesCheckpoint) SaveCheckpoint();
                        else PersistStory();
                    });
                }
                else
                {
                    _boot.Flow.TransitionTo(FlowStateId.DoorChoice);
                    RegisterTrade(plan);
                }
                OpenDoors();
            }
            Debug.Log($"[Shards] Control room={plan.RoomIndex} mode={Room.ViewMode} hp={Player.Health} door_ms={(Time.realtimeSinceStartupAsDouble - _doorTime) * 1000:0.0}");
            ControlGranted?.Invoke(plan);
            PresentStoryCues();
        }

        void RegisterTrade(RoomPlan plan)
        {
            if (_market == null || _sites == null) return;
            TradeSite? site = null;
            if (plan.Function == Function.Shop) site = TradeSite.Market;
            else if (plan.Function == Function.Event && _market.CanOfferInkStall) site = TradeSite.InkStall;
            if (!site.HasValue) return;
            var chosen = site.Value;
            _sites.AddTrade(() =>
            {
                if (!InControl || Run == null || Run.CurrentRoom != plan) return;
                OpenTrade(plan, chosen);
            });
        }

        static string RoomKey(RoomPlan plan) => "L" + plan.Layer + "-r" + plan.RoomIndex + "-d" + plan.DoorIndex;

        void OpenTrade(RoomPlan plan, TradeSite site)
        {
            if (_market == null || Run == null || Run.CurrentRoom != plan || !Live) return;
            if (site == TradeSite.InkStall && !_market.CanOfferInkStall) return;
            var visit = _market.Open(RoomKey(plan), site, plan.Layer);
            if (visit == null) return;
            if ((_save.Document != null || SaveUsable()) && visit.Lines != null)
            {
                ProgressProfile profile = _save.EnsureProfile();
                foreach (var line in visit.Lines)
                    if (line?.Item != null) MetaRules.RecordSeen(profile, line.Item.Id);
            }
            DetachTrade();
            _visit = visit;
            var panel = new TradePanel(_market, visit);
            _trade = panel;
            panel.Closed += OnTradeClosed;
            _boot.Ui.PushModal(panel);
        }

        void OnTradeClosed(UiScreen screen)
        {
            screen.Closed -= OnTradeClosed;
            bool paid = _visit?.PaidClue == true;
            if (_visit != null && _visit.Active) _visit.Close();
            _visit = null;
            _trade = null;
            if (_disposed || _finished || Run == null) return;
            bool recorded = false;
            if (paid && _story != null)
            {
                try
                {
                    recorded = _story.RecordWitness(StoryWitness.InkBackReflection) != null;
                }
                catch (Exception error) { Debug.LogWarning($"[Shards] 旁证记录失败: {error.Message}"); }
            }
            if (recorded) PersistStory();
            if (Live)
            {
                if (Run.UsesCheckpoint) SaveCheckpoint();
                else PersistStory();
            }
            if (recorded)
            {
                PersistStory();
                PresentStoryCues();
            }
        }

        void DetachTrade()
        {
            var panel = _trade;
            _trade = null;
            if (panel != null)
            {
                panel.Closed -= OnTradeClosed;
                panel.Close();
            }
            var visit = _visit;
            _visit = null;
            if (visit != null)
            {
                try { visit.Close(); }
                catch (Exception error) { Debug.LogWarning($"[Shards] 收摊失败: {error.Message}"); }
            }
        }

        void OpenDoors()
        {
            var current = Run.CurrentRoom;
            for (var i = 0; i < Run.Doors.Count; i++)
            {
                var index = i;
                var plan = Run.Doors[i];
                _boot.Layouts.Resolve(plan);
                var position = _sites.AddDoor(i, plan, () =>
                {
                    if (!InControl || Run.CurrentRoom != current) return;
                    if (Run.Reward?.HasUnclaimed == true) _menus.ConfirmLeave(() => CommitDoor(index, plan));
                    else CommitDoor(index, plan);
                });
                _hud.TrackDoor(position, plan);
                Debug.Log($"[Shards] Door {i}: {plan}");
            }
        }

        void CommitDoor(int index, RoomPlan plan)
        {
            if (!Live || _loading || index >= Run.Doors.Count || Run.Doors[index] != plan) return;
            try
            {
                var template = _boot.Layouts.Resolve(plan);
                _doorTime = Time.realtimeSinceStartupAsDouble;
                _loading = true;
                DetachTrade();
                _menus.HideStory();
                _shownCueId = null;
                Run.EnterDoor(index);
                ObserveStory();
                if (_story == null) SaveCheckpoint();
                Timing.Enter(plan);
                _sites.Dispose();
                _sites = null;
                _hud.ClearDoors();
                WeaponPickup.ClearRoom();
                _boot.Projectiles.ClearAll();
                Enter(template);
            }
            catch (Exception error) { Fail(error); }
        }

        void OnRewardClosed()
        {
            if (Live && Run.Reward?.IsResolved == true) _sites?.RemoveReward();
            SaveIfStateChanged();
        }

        void PlaceRewardSite()
        {
            if (Run.Reward == null || !Run.Reward.HasUnclaimed) return;
            _sites.AddReward(() =>
            {
                if (InControl && Run != null && Run.Reward != null && Run.Reward.HasUnclaimed) _loot.OpenReward();
            });
            Debug.Log($"[Shards] Reward {Run.Reward.Category} picks={Run.Reward.PicksAllowed} candidates=" +
                string.Join(",", Run.Reward.Candidates.Select(c => c.Def.Id + ":" + c.Rarity)));
        }

        bool IsCoinRoom(RoomPlan plan) =>
            Run != null && Run.IsCrossing && plan != null && plan.Function == Function.Combat && plan.Reward == RewardCategory.None;

        void ClearFight()
        {
            Waves.Dispose();
            Waves = null;
            _boot.Enemies.Clear();
            _boot.Projectiles.ClearAll();
            Run.Build.EnemiesAlive = false;
            var room = Run.CurrentRoom;
            Run.CompleteRoom();
            _boot.Combat.Bus.Publish(new RoomClearedEvent());
            if (!Run.IsEnded && IsCoinRoom(room) && _market != null)
            {
                string source = $"coin:L{room.Layer}-r{room.RoomIndex}-d{room.DoorIndex}";
                if (_market.Credit(source, 12))
                    Debug.Log($"[Shards] Coin +12 source={source} total={_market.Coins}");
                else Debug.LogWarning($"[Shards] 币房入账被拒绝 source={source}");
            }
            ObserveStory();
            if (Run.IsEnded) { Finish(); return; }
            if (_story == null) SaveCheckpoint();
            _boot.Flow.TransitionTo(FlowStateId.RoomCleared);
            _menus.Banner(_boot.Localizer.Get(Run.CurrentRoom.Function == Function.Boss ? "crossing.layer" : "journey.field.clear"), 3f);
            _boot.Flow.TransitionTo(FlowStateId.RoomReward);
            PlaceRewardSite();
            _boot.Flow.TransitionTo(FlowStateId.DoorChoice);
            OpenDoors();
            PresentStoryCues();
        }

        internal void ReadInput()
        {
            if (!Live || _boot.Ui.IsModalOpen || Time.frameCount == _lastModalFrame) return;
            if (_inPractice)
            {
                // 练习只有暂停与跳过:没有放弃本局、保存退出和构筑面板。
                if (_boot.Input.Pause.WasPressedThisFrame())
                {
                    try { _practice?.OpenPause(); }
                    catch (Exception error) { Fail(error); }
                }

                return;
            }

            if (_boot.Input.Pause.WasPressedThisFrame() || (_loading && _boot.Input.UiMap.FindAction(InputNames.Ui.Cancel).WasPressedThisFrame())) Pause();
            else if (!_loading && _boot.Input.BuildPanel.WasPressedThisFrame()) _loot.OpenBuild();
        }

        internal void FocusLost()
        {
            if (!Live || _boot.TimeControl.IsPaused) return;
            if (_inPractice) _practice?.OpenPause();
            else Pause();
        }

        void Pause()
        {
            var run = Run;
            _menus.Pause(_loot.OpenBuild, () => { if (Live && run == Run) run.Abandon(); },
                Run?.UsesCheckpoint == true ? SaveExit : null,
                _story != null ? ShowStoryArchive : null);
        }

        void ShowSaveFailed(string key)
        {
            var run = Run;
            _menus.SaveFailed(key, () => { if (Live && run == Run) SaveExit(); });
        }

        void SaveExit()
        {
            if (!Live || Run == null || !Run.UsesCheckpoint) return;
            try
            {
                string story = _story?.ExportState();
                TradeLedger trade = CaptureTrade();
                CrossingCheckpoint checkpoint;
                if (Run.Phase == RunPhase.InRoom && _checkpoint != null && _checkpoint.RoomIndex == Run.CurrentRoom.RoomIndex)
                    checkpoint = _checkpoint.WithStoryState(story, trade, Run.RevivesLeft, Run.RevivesUsed);
                else
                    checkpoint = CrossingCheckpoint.Capture(Run, _runId, story, trade, PlayableCharacters.SelectedId);
                var write = _save.Save(checkpoint, story);
                if (write == ProgressWrite.Saved)
                {
                    _checkpoint = checkpoint;
                    _savedState = StateKey();
                    Debug.Log($"[Shards] SaveExit run={_runId} room={checkpoint.RoomIndex} phase={checkpoint.Phase}");
                    Retire();
                    Run = null;
                    if (_boot.Flow.CanTransition(FlowStateId.MainMenu))
                    {
                        _boot.Flow.TransitionTo(FlowStateId.MainMenu);
                        ShowMainMenu();
                    }
                    return;
                }
                if (write == ProgressWrite.Changed)
                {
                    try { _save.Open(); } catch (Exception error) { Debug.LogWarning($"[Shards] 重新读取失败: {error.Message}"); }
                    ShowSaveFailed("journey.save.conflict");
                    return;
                }
                ShowSaveFailed(write == ProgressWrite.Unavailable || write == ProgressWrite.Blocked
                    ? "journey.save.unavailable" : "journey.save.failed");
            }
            catch (Exception error)
            {
                Debug.LogWarning($"[Shards] 保存退出失败: {error.Message}");
                ShowSaveFailed("journey.save.failed");
            }
        }

        // 在战斗和所有死亡订阅完成后才检查全灭。末击同帧归零优先判负，延迟爆裂由波次等待。
        internal void Tick(float dt)
        {
            if (_disposed) return;
            if (_campOpen) _campScene?.Tick(Time.unscaledDeltaTime);
            if (_finished || Run == null) return;
            try
            {
                if (_inPractice && Run.IsEnded)
                {
                    // 练习保护之下不应出现;真出现了也只离开练习,不做结算。
                    Debug.LogWarning("[Shards] 练习中出现了结束状态,直接离开练习。");
                    LeavePractice();
                    return;
                }

                if (!Run.IsEnded && Player.IsDead) Run.PlayerDied();
                if (Run.IsEnded) { Finish(); return; }
                SaveIfStateChanged();
                Timing.Sample(Run, _loading, _loot.ChoosingReward, _boot.TimeControl.IsPaused);
                if (_boot.TimeControl.IsPaused || dt <= 0f) return;
                Run.Tick(dt);
                if (_loading) return;
                CheckBoundary(dt);
                _wind?.Tick(dt);
                _ink?.Tick(dt);
                _paperCut?.Tick(dt);
                _cyberpunk?.Tick(dt);
                _ukiyo?.Tick(dt);
                _comic?.Tick(dt);
                _clay?.Tick(dt);
                _dunhuang?.Tick(dt);
                _watercolor?.Tick(dt);
                _impasto?.Tick(dt);
                _glass?.Tick(dt);
                _sketch?.Tick(dt);
                _embroidery?.Tick(dt);
                Waves?.Tick(dt);
                if (Waves?.Complete == true && Live) ClearFight();
                if (Live)
                {
                    _hud.Refresh(Run, _wind?.Direction ?? Vector3.zero, _wind?.Forecast ?? Vector3.zero, _wind?.WarningSeconds ?? 0f, InkStacks);
                    _practice?.Tick(dt);
                }
            }
            catch (Exception error) { Fail(error); }
        }

        void CheckBoundary(float dt)
        {
            var point = Player.Position;
            if (!Room.IsOutOfBounds(point))
            {
                _geometryCheck -= dt;
                if (_geometryCheck > 0) return;
                _geometryCheck = 0.25f;
                int n = Physics.OverlapSphereNonAlloc(Player.Center, 0.1f, _overlaps, ~0, QueryTriggerInteraction.Ignore);
                bool stuck = false;
                for (int i = 0; i < n; i++) stuck |= Room.Owns(_overlaps[i]);
                if (!stuck) return;
            }
            Player.Teleport(Room.NearestValidPosition(point));
            // 练习里送回合法位置不扣血:练习没有致死风险。
            if (!_inPractice)
                Player.Unit.SetHealth(Mathf.Max(Mathf.Min(1f, Player.Health), Player.Health - _boot.Tuning.Rooms.RecoveryDamage));
        }

        void ReleaseRoom()
        {
            DetachTrade();
            Waves?.Dispose();
            Waves = null;
            _sites?.Dispose();
            _sites = null;
            _ink?.Dispose();
            _ink = null;
            _paperCut?.Dispose();
            _paperCut = null;
            _pixel?.Dispose();
            _pixel = null;
            _pixelScenery?.Dispose();
            _pixelScenery = null;
            if (_cyberpunk != null)
            {
                _cyberpunk.Dispose();
                _cyberpunk = null;
                _boot.Rendering.Style.SetProfile(WorldStyles.CreatePastoral());
            }
            if (_ukiyo != null)
            {
                _ukiyo.Warning -= OnUkiyoWarning;
                _ukiyo.Dispose();
                _ukiyo = null;
            }
            _comic?.Dispose();
            _comic = null;
            _clay?.Dispose();
            _clay = null;
            _dunhuang?.Dispose();
            _dunhuang = null;
            if (_woodcut != null)
            {
                _woodcut.Dispose();
                _woodcut = null;
                _boot.Rendering.Style.SetProfile(WorldStyles.CreatePastoral());
            }
            if (_watercolor != null)
            {
                _watercolor.Dispose();
                _watercolor = null;
                _boot.Rendering.Style.SetProfile(WorldStyles.CreatePastoral());
            }
            _impasto?.Dispose();
            _impasto = null;
            _porcelain?.Dispose();
            _porcelain = null;
            _chalkboard?.Dispose();
            _chalkboard = null;
            _origami?.Dispose();
            _origami = null;
            _glass?.Dispose();
            _glass = null;
            _sketch?.Dispose();
            _sketch = null;
            _embroidery?.Dispose();
            _embroidery = null;
            _shadowplay?.Dispose();
            _shadowplay = null;
            if (_blueprint != null)
            {
                _blueprint.Dispose();
                _blueprint = null;
                _boot.Rendering.Style.SetProfile(WorldStyles.CreatePastoral());
            }
            if (_wind != null)
            {
                _boot.Enemies.WindDirection = null;
                _boot.Enemies.GustRequested -= _wind.Gust;
                _wind.Warning -= _audio.WindWarning;
                _wind.Dispose();
                _wind = null;
            }
            if (Room == null) return;
            _boot.Enemies.Clear();
            _boot.Projectiles.ClearAll();
            Room.Dispose();
            Room = null;
        }

        void Retire()
        {
            _finished = true;
            _loading = false;
            _boot.Transitions.Abort();
            DetachTrade();
            try { _market?.EndRun(); }
            catch (Exception error) { Debug.LogWarning($"[Shards] 结束交易失败: {error.Message}"); }
            _market = null;
            _menus.HideStory();
            _shownCueId = null;
            // 清场关页也会触发 ModalsChanged，先解除局内音效订阅，避免退出时向已停用的音源播放点击音。
            _audio?.Dispose();
            _boot.Ui.CloseAllModals();
            _boot.Input.SetMode(InputMode.Ui);
            if (_loot != null)
            {
                _loot.RewardClosed -= OnRewardClosed;
                _loot.Dispose();
                _loot = null;
            }
            ReleaseRoom();
            WeaponPickup.ClearRoom();
            if (_metaSubscribed && Run?.Build?.Context?.Bus != null)
            {
                Run.Build.Context.Bus.UnsubscribeSource(this);
                _metaSubscribed = false;
            }
            if (Run != null) Run.Revived -= OnRevived;
            Run?.Build.LeaveRoom();
            _hud?.Dispose();
            _hud = null;
            _audio = null;
            if (!_disposed) _menuAudio ??= JourneyAudio.BindMenus(_boot);
            _boot.Views.Exit();
            if (Player)
            {
                Player.gameObject.SetActive(false);
                Object.Destroy(Player.gameObject);
                Player = null;
            }
            _boot.Combat.enabled = false;
            _boot.TimeControl.ResetRun();
        }

        void Finish()
        {
            // 练习没有结算:真走到了结束状态也只离开练习。
            if (_inPractice)
            {
                LeavePractice();
                return;
            }

            Timing.Finish(Run);
            // ObserveStory 会记录图鉴/里程碑并在局结束时调用 SettleRun。
            ObserveStory();
            if (_pendingSettlement) RetrySettlement();
            _savedState = null;
            var result = Run.Result;
            Debug.Log($"[Shards] Result {Run.Outcome} seed={Run.Seed} rooms={Run.RoomsReached} kills={Run.Kills} elapsed={Run.ElapsedSeconds:0.0}");
            Retire();
            _boot.Flow.TransitionTo(FlowStateId.Results);
            bool crossingMode = Run.IsCrossing;
            bool fullJourney = Run.IsFullJourney;
            bool fixedDifficulty = Run.FixedDifficulty;
            var settlement = _lastSettlement ?? MetaRules.EvaluateSettlement(result);
            int balance = _save.Document?.Profile?.GrowthCoins ?? 0;
            _menus.ShowResult(result, () => { if (fullJourney) StartFullJourney(fixedDifficulty, LockedWorlds()); else Start(crossingMode); }, Menu, crossingMode,
                CanUseCamp() ? ToCamp : null, settlement, balance);
            ResultShown?.Invoke(result);
            PresentStoryCues();
        }

        /// <summary>把本局结算写入局外档案(幂等:同一局号只入账一次);写盘失败保留待处理标记供重试。</summary>
        void SettleRun()
        {
            if (Run == null || _runId == null) return;
            _lastSettlement = MetaRules.EvaluateSettlement(Run.Result);
            try
            {
                var settled = _save.Settle(_runId, Run.Result, PlayableCharacters.SelectedId, CurrentVersion(), _story?.ExportState());
                _pendingSettlement = !settled.Completed;
                if (_pendingSettlement) Debug.LogWarning($"[Shards] 结算待完成: {settled.Write}");
            }
            catch (Exception error)
            {
                _pendingSettlement = true;
                Debug.LogWarning($"[Shards] 结算保存失败: {error.Message}");
            }
        }

        void RetrySettlement()
        {
            if (Run == null) return;
            if (!_pendingSettlement) return;
            SettleRun();
        }

        void GreetCamp()
        {
            if (_story == null || !_story.IsRunEnded) return;
            try { _story.VisitCamp(); }
            catch (Exception error) { Debug.LogWarning($"[Shards] 营地迎接失败: {error.Message}"); }
            PersistStory();
        }

        void ToCamp()
        {
            if (_boot.Flow.Current != FlowStateId.Results) return;
            RetrySettlement();
            GreetCamp();
            Run = null;
            _boot.Flow.TransitionTo(FlowStateId.MainMenu);
            EnterCamp();
            PresentStoryCues();
        }

        void Menu()
        {
            if (_inPractice)
            {
                LeavePractice();
                return;
            }

            if (_boot.Flow.Current != FlowStateId.Results) return;
            RetrySettlement();
            GreetCamp();
            Run = null;
            _boot.Flow.TransitionTo(FlowStateId.MainMenu);
            ShowMainMenu();
            PresentStoryCues();
        }

        void Fail(Exception error)
        {
            Debug.LogError($"[Shards] {Run?.CurrentRoom}: {error}");
            if (!_finished) Retire();
            if (_inPractice)
            {
                // 练习出错只回收练习:不结算、不写存档。
                _inPractice = false;
                _practice?.Dispose();
                _practice = null;
                Run = null;
                _runId = null;
            }

            if (_boot.Flow.CanTransition(FlowStateId.Results)) _boot.Flow.TransitionTo(FlowStateId.Results);
            _menus.Fatal(_boot.Localizer.Get("journey.field.failed") + "\n" + Run?.CurrentRoom?.TemplateId, Menu);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _boot.Ui.ModalsChanged -= OnModals;
            _boot.Transitions.ControlHintRequested -= OnHint;
            if (!_finished && Run != null) Retire();
            _practice?.Dispose();
            _practice = null;
            _camp?.Close();
            _campScene?.Dispose();
            _menuAudio?.Dispose();
            _menus.Dispose();
        }
    }
}
