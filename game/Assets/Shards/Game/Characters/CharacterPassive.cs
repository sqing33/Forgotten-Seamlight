using System;
using Shards.Core.Combat;
using Shards.Core.Data;
using Shards.Core.Events;
using Shards.Core.Stats;

namespace Shards.Game.Characters
{
    /// <summary>
    /// 角色专属被动的运行时效果(WP-13)。数据在 characters.json 的 passiveId 字段选一种;
    /// 效果挂在玩家单位的属性表与战斗事件总线上,随单位一起消失。
    /// </summary>
    public static class CharacterPassive
    {
        public const string KnightId = "character.passive.knight";
        public const string CloakWomanId = "character.passive.cloak-woman";
        public const string LampkeeperId = "character.passive.lampkeeper";

        /// <summary>骑士「守誓」:格挡时正面伤害减免 +10 个百分点。</summary>
        public const float KnightBlockBonus = 0.1f;

        /// <summary>披风女子「织补」:每击败一名敌人,恢复最大生命的 3%。</summary>
        public const float CloakWomanHealFraction = 0.03f;

        /// <summary>守灯人「灯芯」:主动技能冷却时间乘以 0.8。</summary>
        public const float LampkeeperCooldownScale = 0.8f;

        /// <summary>把一项专属被动挂到玩家单位上;返回的 EffectScope 在不再需要时调用 Revoke。</summary>
        public static EffectScope Apply(CharacterDef def, CombatUnit unit, CombatEventBus bus)
        {
            if (def == null || unit == null || string.IsNullOrEmpty(def.PassiveId))
            {
                return null;
            }

            var scope = new EffectScope(def, bus);
            switch (def.PassiveId)
            {
                case KnightId:
                    scope.AddModifier(unit.Stats, StatIds.BlockDamageReduction, ModifierKind.Add, KnightBlockBonus);
                    break;
                case CloakWomanId:
                    scope.Subscribe<UnitKilledEvent>(evt =>
                    {
                        if (ReferenceEquals(evt.Killer, unit)) unit.Heal(unit.MaxHealth * CloakWomanHealFraction);
                    });
                    break;
                case LampkeeperId:
                    scope.AddModifier(unit.Stats, StatIds.ActiveSkillCooldown, ModifierKind.Multiply, LampkeeperCooldownScale);
                    break;
            }

            return scope;
        }
    }
}
