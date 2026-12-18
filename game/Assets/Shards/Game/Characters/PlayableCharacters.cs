using System;
using System.Collections.Generic;
using UnityEngine;

namespace Shards.Game.Characters
{
    /// <summary>一个可选角色:标识、界面上的名字(本地化键)、绑定数据在 Resources 下的路径。</summary>
    public sealed class PlayableCharacter
    {
        public PlayableCharacter(string id, string nameKey, string resourcePath)
        {
            Id = id;
            NameKey = nameKey;
            ResourcePath = resourcePath;
        }

        public string Id { get; }

        /// <summary>角色名字的本地化键:界面文案一律走文本表,名字不写死在这里。</summary>
        public string NameKey { get; }

        public string ResourcePath { get; }
    }

    /// <summary>
    /// 可选角色表:玩家用哪一套角色资源。默认是骑士;命令行 <c>-shardsCharacter &lt;id&gt;</c> 或
    /// <see cref="Select"/> 可以换成另一套。选中的角色绑定数据缺失时回退到骑士并打日志(design.md D4:缺资源不崩)。
    /// </summary>
    public static class PlayableCharacters
    {
        public const string KnightId = "knight";

        public const string CloakWomanId = "cloak-woman";

        public const string LampkeeperId = "lampkeeper";

        public const string DefaultId = KnightId;

        public const string CommandLineArgument = "-shardsCharacter";

        // 第一项是默认角色。
        private static readonly PlayableCharacter[] Table =
        {
            new PlayableCharacter(KnightId, "character.knight.name", CharacterRigAsset.PlayerResourcePath),
            new PlayableCharacter(CloakWomanId, "character.cloak-woman.name", CharacterRigAsset.CloakWomanResourcePath),
            new PlayableCharacter(LampkeeperId, "character.lampkeeper.name", CharacterRigAsset.LampkeeperResourcePath),
        };

        private static PlayableCharacter _selected;

        public static IReadOnlyList<PlayableCharacter> All => Table;

        /// <summary>当前选中的角色。第一次读取时按命令行的 <c>-shardsCharacter</c> 决定,没有这个参数时是默认角色。</summary>
        public static PlayableCharacter Selected => _selected ??= Resolve(FromCommandLine(Environment.GetCommandLineArgs()) ?? DefaultId);

        public static string SelectedId => Selected.Id;

        /// <summary>按标识找角色;没有这个角色时返回空。</summary>
        public static PlayableCharacter Find(string id)
        {
            for (var i = 0; i < Table.Length; i++)
            {
                if (string.Equals(Table[i].Id, id, StringComparison.Ordinal))
                {
                    return Table[i];
                }
            }

            return null;
        }

        /// <summary>选中一个角色;没有这个角色时打日志并用默认角色。</summary>
        public static void Select(string id) => _selected = Resolve(id);

        /// <summary>从命令行参数里读出 <c>-shardsCharacter</c> 后面的角色标识;没有这个参数时返回空。</summary>
        public static string FromCommandLine(IReadOnlyList<string> arguments)
        {
            for (var i = 0; i < arguments.Count - 1; i++)
            {
                if (string.Equals(arguments[i], CommandLineArgument, StringComparison.OrdinalIgnoreCase))
                {
                    return arguments[i + 1];
                }
            }

            return null;
        }

        /// <summary>读出指定角色的绑定数据;这套资源缺失时回退到骑士(骑士的也缺失时返回空)。</summary>
        public static CharacterRigAsset Load(string id) => LoadEntry(Resolve(id));

        /// <summary>读出当前选中角色的绑定数据;这套资源缺失时回退到骑士并打日志。</summary>
        public static CharacterRigAsset LoadSelected() => LoadEntry(Selected);

        private static CharacterRigAsset LoadEntry(PlayableCharacter entry)
        {
            var rig = CharacterRigAsset.Load(entry.ResourcePath);
            if (rig != null && rig.Model != null)
            {
                return rig;
            }

            if (entry.Id != DefaultId)
            {
                Debug.LogWarning($"[Shards] 角色 {entry.Id} 的绑定数据(Resources/{entry.ResourcePath})缺失,回退到 {DefaultId}。");
            }

            return CharacterRigAsset.LoadPlayer();
        }

        private static PlayableCharacter Resolve(string id)
        {
            var entry = Find(id);
            if (entry == null)
            {
                Debug.LogWarning($"[Shards] 没有名为 {id} 的可选角色,用默认角色 {DefaultId}。");
                return Table[0];
            }

            return entry;
        }
    }
}
