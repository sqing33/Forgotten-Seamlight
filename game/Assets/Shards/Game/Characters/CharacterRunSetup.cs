using Shards.Core.Build;
using Shards.Core.Data;

namespace Shards.Game.Characters
{
    /// <summary>
    /// 把选中角色的起始主动技能与专属被动装到这一局的构筑上(WP-13)。新局与续玩都调用;
    /// 已经装过的技能用 <see cref="PlayerBuild.Skills"/> 的 Has 判断跳过,被动用 <see cref="PlayerBuild.CharacterPassiveScope"/> 防止重复叠加。
    /// </summary>
    public static class CharacterRunSetup
    {
        public static bool Apply(PlayerBuild build, ContentDatabase content, CharacterDef def)
        {
            if (build == null || def == null)
            {
                return false;
            }

            bool changed = false;
            if (content != null && !string.IsNullOrEmpty(def.StartingSkill))
            {
                SkillDef skill;
                if (content.Skills.TryGet(def.StartingSkill, out skill) && !build.Skills.Has(skill.Id))
                {
                    AcquireResult result = build.AcquireSkill(skill);
                    if (result.Succeeded)
                    {
                        changed = true;
                    }
                }
            }

            if (build.CharacterPassiveScope == null)
            {
                build.CharacterPassiveScope = CharacterPassive.Apply(def, build.Player, build.Context.Bus);
                changed |= build.CharacterPassiveScope != null;
            }

            return changed;
        }
    }
}
