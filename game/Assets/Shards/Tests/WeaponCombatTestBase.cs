using System.Collections;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using Shards.Core.Combat;
using Shards.Core.Weapons;
using Shards.Game.Projectiles;
using Shards.Game.TestFixtures;
using Shards.Game.Views;
using Shards.Game.Weapons;
using UnityEngine;

namespace Shards.Tests
{
    /// <summary>
    /// 任务组 8 的 PlayMode 测试共用的工具:生成手持正式武器的玩家、在指定的方位放靶子、走完一次连击,
    /// 以及把截图写到仓库根下的 <c>_work</c> 目录(任务 8.6、8.7 要求"截图确认")。
    /// </summary>
    public abstract class WeaponCombatTestBase : GameplayTestBase
    {
        protected PlayerWeapons Weapons => Player.Weapons;

        protected MeleeWeaponPresenter Presentation => Weapons.Presentation;

        protected WeaponCombatFeedback Feedback => Weapons.Feedback;

        protected ProjectileSystem Projectiles => Bootstrap.Projectiles;

        /// <summary>仓库根目录:<c>game/Assets</c> 往上两级。截图与快照写在这里的 _work 下,不写进 Assets。</summary>
        protected static string RepositoryRoot
        {
            get
            {
                var assets = Application.dataPath;
                return Path.GetFullPath(Path.Combine(assets, "..", ".."));
            }
        }

        /// <summary>把一个 PNG 写进 <c>_work</c>,返回绝对路径。</summary>
        protected static string SaveSnapshot(string fileName, Texture2D image)
        {
            var directory = Path.Combine(RepositoryRoot, "_work");
            Directory.CreateDirectory(directory);
            var path = Path.Combine(directory, fileName);
            File.WriteAllBytes(path, image.EncodeToPNG());
            Debug.Log($"[Shards][Test] 截图:{path}");
            return path;
        }

        /// <summary>生成一个面朝 +Z、关掉暴击的玩家,并给一把正式的武器(按定义 id)。</summary>
        protected IEnumerator SpawnArmed(string weaponDefId, float cameraYaw = 0f, Vector3? position = null)
        {
            SpawnPlayerWithFixedCamera(cameraYaw, position ?? Vector3.up * Arena.FloorHeight);
            yield return WaitUntilGrounded();
            yield return WaitFrames(10);
            DisablePlayerCrits();
            Assert.That(Weapons.Give(weaponDefId), Is.Not.Null, $"应该能拿到 {weaponDefId}。");
            Assert.That(Vector3.Angle(Player.Combat.Aim.PlanarDirection, Vector3.forward), Is.LessThan(0.5f), "前提:瞄准方向朝 +Z。");
        }

        /// <summary>在 <paramref name="origin"/> 周围放一个靶子:方位角从 +Z 顺时针算。</summary>
        protected TestDummy DummyAt(Vector3 origin, float bearingDegrees, float distance, string id, Faction faction = Faction.Enemy)
        {
            return TestDummy.Create(Combat, origin + Quaternion.Euler(0f, bearingDegrees, 0f) * Vector3.forward * distance, id, faction);
        }

        protected TestDummy DummyInFront(float distance, string id = "dummy") => DummyAt(Player.Position, 0f, distance, id);

        /// <summary>等当前这次攻击结束。</summary>
        protected IEnumerator WaitUntilIdle(int maxFrames = 900)
        {
            for (var i = 0; i < maxFrames && Weapons.CurrentAttack != null; i++)
            {
                yield return null;
            }

            Assert.That(Weapons.CurrentAttack, Is.Null, "攻击没有结束。");
            yield return null;
        }

        /// <summary>
        /// 等正在打的这一段到了可以接下一段的时间点(连击数据里的 chainFrom),再按一次普攻键。
        /// 返回按下之前那一段的定义,调用方据此记下打出的段序。
        /// </summary>
        protected IEnumerator ChainNext()
        {
            var runner = Weapons.CurrentAttack;
            Assert.That(runner, Is.Not.Null, "前提:有一段攻击正在打。");
            for (var i = 0; i < 300; i++)
            {
                var current = Weapons.CurrentAttack;
                if (current == null)
                {
                    break;
                }

                if (current.CanCancel(ActionCancelKind.Combo))
                {
                    break;
                }

                yield return null;
            }

            yield return Tap(Mouse.leftButton);
        }

        /// <summary>把整套连击打完,返回依次打出的段 id。</summary>
        protected IEnumerator PlayFullCombo(List<string> stageIds, int stages = 3)
        {
            yield return Tap(Mouse.leftButton);
            stageIds.Add(Weapons.CurrentAttack != null ? Weapons.CurrentAttack.Def.Id : "<none>");
            for (var i = 1; i < stages; i++)
            {
                yield return ChainNext();
                stageIds.Add(Weapons.CurrentAttack != null ? Weapons.CurrentAttack.Def.Id : "<none>");
            }

            yield return WaitUntilIdle();
        }

        /// <summary>滚轮一格(下一把武器)。按下与复位各等一帧。</summary>
        protected IEnumerator ScrollDown()
        {
            Set(Mouse.scroll, new Vector2(0f, -120f));
            yield return null;
            Set(Mouse.scroll, Vector2.zero);
            yield return null;
        }

        /// <summary>滚轮一格(上一把武器)。</summary>
        protected IEnumerator ScrollUp()
        {
            Set(Mouse.scroll, new Vector2(0f, 120f));
            yield return null;
            Set(Mouse.scroll, Vector2.zero);
            yield return null;
        }

        /// <summary>朝北瞄准(鼠标瞄准的档位把鼠标放到角色北边;准星瞄准的档位本来就朝北)。</summary>
        protected IEnumerator AimNorth()
        {
            Player.SnapFacing(Vector3.forward);
            Set(Mouse.position, (Vector2)Bootstrap.MainCamera.WorldToScreenPoint(Player.AimOrigin + Vector3.forward * 3f));
            yield return WaitFrames(CameraSettleFrames);
            Assert.That(Vector3.Angle(Player.Combat.Aim.PlanarDirection, Vector3.forward), Is.LessThan(5f), "前提:瞄准方向朝北。");
        }

        /// <summary>拿出一个靶子,把它当成"有弱点"的敌人:任何命中都算打中弱点(武器的弱点判定由游戏层填)。</summary>
        protected static void MarkWeakPoint(TestDummy dummy) => dummy.Actor.WeakPointTest = (point, direction) => true;

        /// <summary>正在飞的投射物里,表现标识是 <paramref name="visual"/> 的那些。</summary>
        protected List<Projectile> ProjectilesWithVisual(string visual)
        {
            var found = new List<Projectile>();
            var active = Projectiles.Active;
            for (var i = 0; i < active.Count; i++)
            {
                if (active[i].Spec != null && active[i].Spec.Visual == visual)
                {
                    found.Add(active[i]);
                }
            }

            return found;
        }
    }
}
