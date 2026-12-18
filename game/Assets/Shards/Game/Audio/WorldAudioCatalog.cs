using System.Collections.Generic;

namespace Shards.Game.Audio
{
    /// <summary>
    /// 七类可区分的旅程事件音(完整版建设计划 WP-20,R02「密集交锋」)。
    /// 命中、受击、技能、清房、界面、世界预告走音效池;预警单独走预留的预警声道与独立音色。
    /// 新武器、新首领、新角色需要新增音色时,通过 <see cref="JourneyAudio.PlayClip"/> /
    /// <see cref="JourneyAudio.PlayEvent"/> 接入,不必改本表之外的混音逻辑。
    /// </summary>
    public enum JourneyEventKind
    {
        Hit,
        Hurt,
        Skill,
        Warning,
        Clear,
        Ui,
        WorldPreview,
    }

    /// <summary>一个世界的听觉配置:一首循环音乐 + 一条循环环境声,以及各自的相对音量。</summary>
    public readonly struct WorldAudioTheme
    {
        public WorldAudioTheme(string worldId, string musicClip, string ambienceClip, float musicVolume, float ambienceVolume)
        {
            WorldId = worldId;
            MusicClip = musicClip;
            AmbienceClip = ambienceClip;
            MusicVolume = musicVolume;
            AmbienceVolume = ambienceVolume;
        }

        public string WorldId { get; }

        /// <summary>Resources/JourneyAudio 下的音乐片段名(不含扩展名)。</summary>
        public string MusicClip { get; }

        /// <summary>Resources/JourneyAudio 下的环境声片段名;没有时为 null 或空。</summary>
        public string AmbienceClip { get; }

        public float MusicVolume { get; }

        public float AmbienceVolume { get; }

        public bool HasAmbience => !string.IsNullOrEmpty(AmbienceClip);
    }

    /// <summary>
    /// 首发六世界的听觉目录与七类事件音的片段映射。世界 id 与 worlds.json / 水墨与彩窗专属数据一致;
    /// 未纳入首发清单的储备世界回退到旧的单曲,不带环境声,不改变已有游玩体验。
    /// </summary>
    public static class WorldAudioCatalog
    {
        /// <summary>旧版单层旅程唯一的背景音乐;未配置主题的世界与局外默认沿用。</summary>
        public const string LegacyMusicClip = "determined_pursuit_loop";

        /// <summary>旧版唯一音乐下的默认音乐相对音量(与 13.2 一致)。</summary>
        public const float DefaultMusicVolume = 0.25f;

        /// <summary>环境声默认相对音量;走音乐音量通道(总音量 × 音乐音量)。</summary>
        public const float DefaultAmbienceVolume = 0.2f;

        /// <summary>不可弹反预警的独立音色(与可弹反预警同一类,但更醒目)。</summary>
        public const string UnparryableWarningClip = "error_003";

        /// <summary>首发六世界(D01 裁定):田园、水墨、剪纸、彩色玻璃、像素、浮世绘。</summary>
        public static readonly string[] LaunchWorlds =
        {
            "world.pastoral",
            "world.ink",
            "world.papercut",
            "world.stainedglass",
            "world.pixel",
            "world.ukiyo",
        };

        private static readonly WorldAudioTheme LegacyTheme =
            new WorldAudioTheme(null, LegacyMusicClip, null, DefaultMusicVolume, 0f);

        private static readonly Dictionary<string, WorldAudioTheme> Themes = new Dictionary<string, WorldAudioTheme>
        {
            { "world.pastoral", new WorldAudioTheme("world.pastoral", "world_music_pastoral", "world_ambience_pastoral", 0.25f, DefaultAmbienceVolume) },
            { "world.ink", new WorldAudioTheme("world.ink", "world_music_ink", "world_ambience_ink", 0.25f, DefaultAmbienceVolume) },
            { "world.papercut", new WorldAudioTheme("world.papercut", "world_music_papercut", "world_ambience_papercut", 0.25f, DefaultAmbienceVolume) },
            { "world.stainedglass", new WorldAudioTheme("world.stainedglass", "world_music_stainedglass", "world_ambience_stainedglass", 0.25f, DefaultAmbienceVolume) },
            { "world.pixel", new WorldAudioTheme("world.pixel", "world_music_pixel", "world_ambience_pixel", 0.25f, DefaultAmbienceVolume) },
            { "world.ukiyo", new WorldAudioTheme("world.ukiyo", "world_music_ukiyo", "world_ambience_ukiyo", 0.25f, DefaultAmbienceVolume) },
        };

        /// <summary>世界是否有独立主题(首发六世界);储备世界与空 id 返回 false。</summary>
        public static bool TryGet(string worldId, out WorldAudioTheme theme)
        {
            if (!string.IsNullOrEmpty(worldId) && Themes.TryGetValue(worldId, out theme))
            {
                return true;
            }

            theme = default;
            return false;
        }

        /// <summary>取一个世界的听觉主题;没有配置的世界回退到旧版默认音乐(无环境声)。</summary>
        public static WorldAudioTheme Resolve(string worldId) =>
            TryGet(worldId, out var theme) ? theme : LegacyTheme;

        /// <summary>七类事件各自的片段名。预警用独立音色 error_002,与其余六类都不相同。</summary>
        /// <summary>WP-07 新武器音效片段:复用 Resources/JourneyAudio 里已有的片段,走 JourneyAudio.PlayClip。</summary>
        public const string ClubSwingClip = "chop";

        public const string ClubSlamClip = "impactMetal_004";

        public const string StaffCastClip = "click_004";

        public const string StaffBurstClip = "confirmation_002";

        public static string EventClipName(JourneyEventKind kind)
        {
            switch (kind)
            {
                case JourneyEventKind.Hit: return "chop";
                case JourneyEventKind.Hurt: return "impactMetal_004";
                case JourneyEventKind.Skill: return "knifeSlice2";
                case JourneyEventKind.Warning: return "error_002";
                case JourneyEventKind.Clear: return "confirmation_002";
                case JourneyEventKind.Ui: return "click_004";
                case JourneyEventKind.WorldPreview: return "world_preview";
                default: return "chop";
            }
        }

        /// <summary>该类事件是否走预留的预警声道(目前只有敌方攻击预警);世界预告不占预警声道。</summary>
        public static bool UsesWarningPool(JourneyEventKind kind) => kind == JourneyEventKind.Warning;
    }
}
