using Shards.Core.Data;
using Shards.Core.Difficulty;
using Shards.Core.Run;
using UnityEngine;
using UnityEngine.UIElements;

namespace Shards.Game.UI
{
    // 24 × 24 线稿。形状独立于字体覆盖范围，颜色由各自的 USS 类决定。
    internal enum FieldSymbol
    {
        Meadow, Eye, Shoulder, Map, Arrow, Sword, Gun, Club, Staff, Mod, Relic, Boon, Skill, Heal, Rest,
        Boss, Normal, Hard, Shield, Split, Blast, Fire, Frost, Stagger, Shock, Poison,
        Swift, Leech, Elemental, Summon,
    }

    internal static class FieldHudSymbols
    {
        public static FieldSymbol View(ViewMode mode) => mode switch
        {
            ViewMode.FirstPerson => FieldSymbol.Eye,
            ViewMode.TopDown2D => FieldSymbol.Map,
            ViewMode.TopDown3D => FieldSymbol.Map,
            _ => FieldSymbol.Shoulder,
        };

        /// <summary>武器类型对应的 HUD 图标:剑、枪、棍棒、法杖各有独立线稿。</summary>
        public static FieldSymbol Weapon(WeaponType type) => type switch
        {
            WeaponType.Gun => FieldSymbol.Gun,
            WeaponType.Club => FieldSymbol.Club,
            WeaponType.Staff => FieldSymbol.Staff,
            _ => FieldSymbol.Sword,
        };

        public static FieldSymbol Reward(RoomPlan plan) => plan.Reward switch
        {
            RewardCategory.Weapon => FieldSymbol.Sword,
            RewardCategory.Mod => FieldSymbol.Mod,
            RewardCategory.Relic => FieldSymbol.Relic,
            RewardCategory.Boon => FieldSymbol.Boon,
            RewardCategory.Skill => FieldSymbol.Skill,
            RewardCategory.Heal => FieldSymbol.Heal,
            _ => plan.Function == RoomFunction.Boss ? FieldSymbol.Boss : FieldSymbol.Rest,
        };

        public static void Draw(MeshGenerationContext context, FieldSymbol symbol, float progress = -1f)
        {
            var element = context.visualElement;
            var rect = element.contentRect;
            var scale = Mathf.Min(rect.width, rect.height) / 24f;
            if (!(scale > 0)) return;
            var pen = context.painter2D;
            pen.strokeColor = element.resolvedStyle.color;
            pen.lineCap = LineCap.Round;
            pen.lineJoin = LineJoin.Round;
            pen.lineWidth = 1.8f * scale;
            var unit = scale;
            Vector2 Point(float x, float y) => rect.center + new Vector2(x - 12, y - 12) * unit;
            void Move(float x, float y) => pen.MoveTo(Point(x, y));
            void Line(float x, float y) => pen.LineTo(Point(x, y));
            void Diamond(float x, float y, float r)
            {
                Move(x, y - r); Line(x + r, y); Line(x, y + r); Line(x - r, y); pen.ClosePath();
            }

            if (progress >= 0f)
            {
                pen.BeginPath();
                pen.Arc(rect.center, 10.8f * scale, Angle.Degrees(-90f), Angle.Degrees(-90f + 359.9f * Mathf.Max(0.001f, progress)));
                pen.Stroke();
                unit *= 0.68f;
            }

            pen.BeginPath();
            switch (symbol)
            {
                case FieldSymbol.Meadow:
                    Move(12, 22); Line(12, 9); Move(12, 17); Line(5, 14); Line(3, 8); Line(9, 11); Line(12, 17);
                    Move(12, 13); Line(14, 6); Line(21, 2); Line(19, 9); Line(12, 13); break;
                case FieldSymbol.Eye:
                    Move(2, 12); pen.QuadraticCurveTo(Point(12, -2), Point(22, 12));
                    pen.QuadraticCurveTo(Point(12, 26), Point(2, 12)); Diamond(12, 12, 3); break;
                case FieldSymbol.Shoulder:
                    Diamond(8, 9, 4); Move(2, 21); Line(3, 17); Line(8, 15); Line(13, 17); Line(14, 21);
                    Move(15, 7); Line(22, 7); Move(18.5f, 3.5f); Line(18.5f, 10.5f); break;
                case FieldSymbol.Map:
                    Diamond(12, 9, 7); Move(2, 11); Line(12, 21); Line(22, 11); Diamond(12, 9, 1); break;
                case FieldSymbol.Arrow:
                    Move(3, 20); Line(12, 3); Line(21, 20); Line(12, 16); pen.ClosePath(); break;
                case FieldSymbol.Sword:
                    Move(8, 13); Line(17, 4); Line(21, 3); Line(20, 7); Line(11, 16);
                    Move(5, 11); Line(13, 19); Move(9, 15); Line(3, 21); break;
                case FieldSymbol.Gun:
                    Move(3, 7); Line(21, 7); Line(21, 11); Line(11, 11); Line(8, 19); Line(3, 19); Line(5, 11); Line(3, 11); pen.ClosePath();
                    Move(15, 11); Line(14, 15); Line(10, 15); break;
                case FieldSymbol.Club:
                    Move(5, 20); Line(14, 8); Move(9, 5); Line(13, 2); Line(21, 7); Line(18, 12); Line(14, 8);
                    Move(7, 16); Line(11, 18); break;
                case FieldSymbol.Staff:
                    Move(5, 21); Line(16, 6); Move(13, 4); Line(17, 1); Line(21, 4); Line(19, 8); Line(15, 5);
                    Move(14, 13); Line(20, 19); Move(20, 13); Line(14, 19); break;
                case FieldSymbol.Mod:
                    Move(3, 8); Line(12, 3); Line(21, 8); Line(21, 16); Line(12, 21); Line(3, 16); pen.ClosePath();
                    Diamond(12, 12, 4); break;
                case FieldSymbol.Relic:
                    Move(2, 9); Line(7, 4); Line(17, 4); Line(22, 9); Line(12, 21); pen.ClosePath();
                    Move(2, 9); Line(22, 9); Move(8, 9); Line(12, 21); Line(16, 9); break;
                case FieldSymbol.Boon:
                    Move(4, 12); Line(12, 4); Line(20, 12); Move(4, 20); Line(12, 12); Line(20, 20); break;
                case FieldSymbol.Skill:
                    Move(15, 2); Line(4, 14); Line(11, 14); Line(9, 22); Line(20, 10); Line(13, 10); pen.ClosePath(); break;
                case FieldSymbol.Heal:
                    Move(9, 3); Line(15, 3); Line(15, 9); Line(21, 9); Line(21, 15); Line(15, 15);
                    Line(15, 21); Line(9, 21); Line(9, 15); Line(3, 15); Line(3, 9); Line(9, 9); pen.ClosePath(); break;
                case FieldSymbol.Rest:
                    Move(3, 11); Line(5, 18); Line(15, 18); Line(17, 11); pen.ClosePath();
                    Move(17, 11); Line(21, 11); Line(20, 15); Line(17, 15); Move(7, 7); Line(9, 3); Move(12, 7); Line(14, 3); break;
                case FieldSymbol.Boss:
                    Move(3, 6); Line(8, 11); Line(12, 3); Line(16, 11); Line(21, 6); Line(18, 18); Line(6, 18); pen.ClosePath(); break;
                case FieldSymbol.Normal: Diamond(12, 12, 8); break;
                case FieldSymbol.Hard:
                    Move(2, 21); Line(12, 3); Line(22, 21); pen.ClosePath(); Move(12, 10); Line(12, 14); Move(12, 17); Line(12, 17.5f); break;
                case FieldSymbol.Shield:
                    Move(4, 6); Line(12, 3); Line(20, 6); Line(18, 16); Line(12, 21); Line(6, 16); pen.ClosePath(); Move(12, 4); Line(12, 20); break;
                case FieldSymbol.Split:
                    Move(12, 21); Line(12, 13); Line(4, 5); Move(12, 13); Line(20, 5);
                    Move(4, 10); Line(4, 5); Line(9, 5); Move(15, 5); Line(20, 5); Line(20, 10); break;
                case FieldSymbol.Blast:
                    Move(12, 2); Line(15, 9); Line(22, 12); Line(15, 15); Line(12, 22); Line(9, 15); Line(2, 12); Line(9, 9); pen.ClosePath(); break;
                case FieldSymbol.Fire:
                    Move(12, 22); Line(5, 17); Line(4, 9); Line(9, 12); Line(12, 2); Line(19, 12); Line(18, 18); pen.ClosePath(); break;
                case FieldSymbol.Frost:
                    Move(12, 2); Line(12, 22); Move(3, 7); Line(21, 17); Move(3, 17); Line(21, 7); Diamond(12, 12, 4); break;
                case FieldSymbol.Stagger:
                    Move(2, 14); Line(8, 5); Line(12, 17); Line(16, 5); Line(22, 14); Move(6, 21); Line(18, 21); break;
                case FieldSymbol.Shock:
                    Move(12, 2); Line(7, 10); Line(11, 10); Line(8, 22); Line(17, 11); Line(13, 11); Line(16, 2); pen.ClosePath(); break;
                case FieldSymbol.Poison:
                    Move(12, 2); Line(5, 12); Line(7, 18); Line(12, 22); Line(17, 18); Line(19, 12); pen.ClosePath();
                    Move(9, 13); Line(15, 19); Move(15, 13); Line(9, 19); break;
                case FieldSymbol.Swift:
                    Move(3, 19); Line(10, 12); Line(5, 7); Line(14, 4); Line(21, 11); Move(9, 20); Line(16, 15); break;
                case FieldSymbol.Leech:
                    Move(12, 2); Line(6, 11); Line(5, 16); Line(8, 20); Line(12, 21); Line(16, 20); Line(19, 16); Line(18, 11); pen.ClosePath(); break;
                case FieldSymbol.Elemental:
                    Move(12, 2); Line(15, 9); Line(22, 12); Line(15, 15); Line(12, 22); Line(9, 15); Line(2, 12); Line(9, 9); pen.ClosePath();
                    Diamond(12, 12, 3); break;
                case FieldSymbol.Summon:
                    Move(12, 3); Line(18, 13); Line(6, 13); pen.ClosePath(); Move(4, 21); Line(8, 15); Move(20, 21); Line(16, 15); break;
            }
            pen.Stroke();
        }
    }
}
