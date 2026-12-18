using System;
using System.Collections.Generic;
using Shards.Core.Build;
using Shards.Core.Data;
using Shards.Core.Weapons;
using Shards.Game.Interaction;
using Shards.Game.Presentation;
using UnityEngine;

namespace Shards.Game.Weapons
{
    /// <summary>
    /// 可拾取的武器(任务 8.9):掉在房间地上的武器是场景里的一个物体,靠近时给出与手持武器的对比数据,
    /// 交给交互器(玩家在原地面向它按交互键)处理拾取与替换。
    /// <list type="bullet">
    /// <item>栏位没满:直接放进空栏位,规则核心负责发放(weapons 规格"拾取与替换武器")。</item>
    /// <item>栏位已满:只发起替换请求。确认后由规则核心发出掉落事件,统一生成旧武器的场景物体。</item>
    /// <item>离开房间:<see cref="ClearRoom"/> 只清场景物体,不推进规则状态。</item>
    /// </list>
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class WeaponPickup : MonoBehaviour, IInteractable
    {
        /// <summary>栏位没满时的交互提示:"拾取"。</summary>
        public const string PickupPromptKey = "interact.weapon.pickup";

        /// <summary>栏位已满时的交互提示:"替换"(换回原来的武器也用它)。</summary>
        public const string ReplacePromptKey = "interact.weapon.replace";

        private static readonly List<WeaponPickup> Spawned = new List<WeaponPickup>();
        private static readonly Color GripColor = new Color(0.42f, 0.28f, 0.16f);

        private InteractionRegistry _registry;
        private Transform _modelRoot;
        private bool _removed;

        /// <summary>地上这把武器在规则核心里的实例。</summary>
        public WeaponInstance Weapon { get; private set; }

        /// <summary>最近一次被选中时算出的对比数据;还没被靠近过时为空。</summary>
        public WeaponComparison Comparison { get; private set; }

        /// <summary>被靠近、算出了对比数据时触发(界面据此显示面板)。</summary>
        public event Action<WeaponPickup, WeaponComparison> Compared;

        /// <summary>栏位已满、玩家要替换一把现有武器时触发;参数是新武器。接上选择框后由它调用 <see cref="ReplaceExisting"/>。</summary>
        public event Action<WeaponPickup, WeaponInstance> ReplaceRequested;

        /// <summary>被拾取或被替换掉之后触发(物体即将销毁)。</summary>
        public event Action<WeaponPickup> Taken;

        public Vector3 InteractionPoint => transform.position + Vector3.up * 0.4f;

        public string PromptKey => Weapon != null && Weapon.Build.Weapons.IsFull ? ReplacePromptKey : PickupPromptKey;

        public bool IsAvailable => !_removed && Weapon != null && !Weapon.IsCarried;

        /// <summary>场景里还留在房间里的武器数(离开房间前可以换回)。</summary>
        public static int StandingCount => Spawned.Count;

        /// <summary>在一个位置放一把可拾取的武器,并登记进交互表。</summary>
        public static WeaponPickup Create(InteractionRegistry registry, WeaponInstance weapon, Vector3 position, Transform parent = null)
        {
            if (registry == null)
            {
                throw new ArgumentNullException(nameof(registry));
            }

            if (weapon == null)
            {
                throw new ArgumentNullException(nameof(weapon));
            }

            var root = new GameObject($"Weapon Pickup {weapon.Def.Id}");
            root.transform.SetParent(parent, false);
            root.transform.position = position;

            var pickup = root.AddComponent<WeaponPickup>();
            pickup.Weapon = weapon;
            pickup._registry = registry;
            pickup.BuildModel();
            Spawned.Add(pickup);
            registry.Register(pickup);
            return pickup;
        }

        /// <summary>把玩家被替换下来的武器放到地上(与它被换下时同一个位置)。</summary>
        public static WeaponPickup Drop(InteractionRegistry registry, WeaponInstance weapon, Vector3 position, Transform parent = null)
        {
            return Create(registry, weapon, position, parent);
        }

        /// <summary>离房或结束时只清理场景。规则核心的掉落清单由局流程管理。</summary>
        public static void ClearRoom()
        {
            for (var i = Spawned.Count - 1; i >= 0; i--)
            {
                var pickup = Spawned[i];
                if (pickup == null)
                {
                    continue;
                }

                pickup._removed = true;
                pickup._registry?.Unregister(pickup);
                Destroy(pickup.gameObject);
            }

            Spawned.Clear();
        }

        public void SetFocused(bool focused)
        {
            if (_modelRoot != null)
            {
                _modelRoot.localRotation = focused ? Quaternion.Euler(0f, 35f, 0f) : Quaternion.identity;
            }

            if (!focused)
            {
                return;
            }

            // 靠近就算一次对比:参数是这把武器相对手持武器的逐项高低(weapons 规格"武器比较")。
            Comparison = Weapon.Build.Weapons.Compare(Weapon);
            Compared?.Invoke(this, Comparison);
        }

        public void Interact(Interactor interactor)
        {
            if (!IsAvailable)
            {
                return;
            }

            var inventory = Weapon.Build.Weapons;
            if (!inventory.IsFull)
            {
                if (inventory.PickUp(Weapon).Succeeded)
                {
                    Consume();
                }

                return;
            }

            ReplaceRequested?.Invoke(this, Weapon);
        }

        /// <summary>用地上这把武器替换掉携带中的一把;被换下来的武器在原地变成新的可拾取物。</summary>
        public WeaponInstance ReplaceExisting(WeaponInstance existing, IReadOnlyList<ModInstance> discards = null)
        {
            if (!IsAvailable || existing == null || !existing.IsCarried || existing.Build != Weapon.Build)
            {
                return null;
            }

            // Replace 同步发布 WeaponDroppedEvent。订阅方在 Consume 注销前可读取这个物体的落点。
            var dropped = Weapon.Build.Weapons.Replace(existing, Weapon, discards);
            if (dropped == null) return null;
            Consume();
            return dropped;
        }

        private void Consume()
        {
            _removed = true;
            Spawned.Remove(this);
            _registry.Unregister(this);
            Taken?.Invoke(this);
            Destroy(gameObject);
        }

        private void OnDestroy()
        {
            if (!_removed)
            {
                _registry?.Unregister(this);
                Spawned.Remove(this);
            }
        }

        /// <summary>地上武器的样子:按类型做握柄加刃/枪管/棍头/杖头,按品质上色。只是占位外观(design.md D4)。</summary>
        private void BuildModel()
        {
            _modelRoot = new GameObject("Model").transform;
            _modelRoot.SetParent(transform, false);

            Color head = QualityColor(Weapon.Quality);
            PrimitiveKit.Create(PrimitiveType.Cube, "Grip", _modelRoot, new Vector3(0f, 0f, -0.12f), new Vector3(0.06f, 0.06f, 0.24f), GripColor, solid: false);
            switch (Weapon.Def.Type)
            {
                case WeaponType.Club:
                    PrimitiveKit.Create(PrimitiveType.Cube, "Haft", _modelRoot, new Vector3(0f, 0f, 0.22f), new Vector3(0.05f, 0.05f, 0.5f), GripColor, solid: false);
                    PrimitiveKit.Create(PrimitiveType.Cube, "ClubHead", _modelRoot, new Vector3(0f, 0f, 0.56f), new Vector3(0.18f, 0.18f, 0.34f), head, solid: false);
                    break;
                case WeaponType.Staff:
                    PrimitiveKit.Create(PrimitiveType.Cube, "Rod", _modelRoot, new Vector3(0f, 0f, 0.3f), new Vector3(0.04f, 0.04f, 0.86f), GripColor, solid: false);
                    PrimitiveKit.Create(PrimitiveType.Sphere, "Orb", _modelRoot, new Vector3(0f, 0f, 0.76f), new Vector3(0.17f, 0.17f, 0.17f), head, solid: false);
                    break;
                case WeaponType.Gun:
                    PrimitiveKit.Create(PrimitiveType.Cube, "Barrel", _modelRoot, new Vector3(0f, 0f, 0.3f), new Vector3(0.1f, 0.1f, 0.6f), head, solid: false);
                    break;
                default:
                    PrimitiveKit.Create(PrimitiveType.Cube, "Blade", _modelRoot, new Vector3(0f, 0f, 0.3f), new Vector3(0.08f, 0.04f, 0.7f), head, solid: false);
                    break;
            }

            transform.rotation = Quaternion.Euler(0f, 20f, 0f);
        }

        private static Color QualityColor(Rarity quality)
        {
            switch (quality)
            {
                case Rarity.Rare: return new Color(0.35f, 0.62f, 1f);
                case Rarity.Epic: return new Color(0.72f, 0.42f, 0.95f);
                case Rarity.Legendary: return new Color(1f, 0.72f, 0.25f);
                default: return new Color(0.88f, 0.9f, 0.94f);
            }
        }
    }
}
