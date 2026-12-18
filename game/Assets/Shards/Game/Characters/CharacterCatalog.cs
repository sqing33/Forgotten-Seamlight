using Shards.Core.Data;

namespace Shards.Game.Characters
{
    /// <summary>读角色数据表(characters.json,WP-13)的小工具:按角色 id 找到定义,缺数据时返回空。</summary>
    public static class CharacterCatalog
    {
        public static CharacterDef Find(ContentDatabase content, string id)
        {
            if (content == null || content.Characters == null || string.IsNullOrEmpty(id))
            {
                return null;
            }

            CharacterDef def;
            return content.Characters.TryGet(id, out def) ? def : null;
        }

        /// <summary>当前选中角色的数据定义。</summary>
        public static CharacterDef Selected(ContentDatabase content) => Find(content, PlayableCharacters.SelectedId);
    }
}
