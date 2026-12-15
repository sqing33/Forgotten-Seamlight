using System;
using Shards.Core.Difficulty;
using Shards.Core.Run;
using Shards.Game.Boot;
using Shards.Game.Interaction;
using Shards.Game.Rendering.Readability;
using Shards.Game.Views;
using UnityEngine;

namespace Shards.Game.Rooms
{
    /// <summary>一间房内已激活的裂隙和交互点。这里只转发意图;流程确认成功后才移除物件或释放整房。</summary>
    public sealed class RiftSites : IDisposable
    {
        private readonly Room _room;
        private readonly InteractionRegistry _registry;
        private readonly ReadabilityKit _readability;
        private readonly RiftSitesVisuals _visuals;
        private readonly Site[] _doors;
        private Site _reward;
        private Site _rest;
        private Site _trade;
        private bool _sealed;
        private bool _disposed;

        public RiftSites(GameBootstrap boot, Room room)
        {
            if (boot == null) throw new ArgumentNullException(nameof(boot));
            _room = room ?? throw new ArgumentNullException(nameof(room));
            CheckRoom();
            _registry = boot.Interactions;
            _readability = boot.Rendering.Readability;
            _doors = new Site[room.Exits.Count];
            _visuals = new RiftSitesVisuals(room.PropRoot, room.ViewMode == ViewModeId.TopDown2D, _readability);
        }

        public void SealEntrance()
        {
            CheckRoom();
            if (_sealed) return;
            _visuals.Rift(_room.Entry, false, true);
            _sealed = true;
        }

        /// <summary>返回裂隙的世界坐标,也是交互距离和门牌共用的锚点。</summary>
        public Vector3 AddDoor(int index, RoomPlan plan, Action interact)
        {
            CheckRoom();
            if (plan == null) throw new ArgumentNullException(nameof(plan));
            if (interact == null) throw new ArgumentNullException(nameof(interact));
            if (_doors[index] != null) throw new InvalidOperationException($"出口 {index} 已经激活。");

            var socket = _room.Exits[index];
            var model = _visuals.Rift(socket, plan.Tier == DifficultyTier.Hard, false);
            var point = model.TransformPoint(Vector3.up * 1.5f);
            _doors[index] = Register(model, point, socket.StandPosition, "interact.rift.enter", interact, plan);
            return point;
        }

        public void AddReward(Action interact) => _reward = AddSpot(false, "interact.reward.claim", interact);
        public void AddRest(Action interact) => _rest = AddSpot(true, "interact.rest.heal", interact);
        public void AddTrade(Action interact) => _trade = AddSpot(false, "interact.trade.browse", interact);
        public void RemoveReward() => Remove(ref _reward);
        public void RemoveRest() => Remove(ref _rest);
        public void RemoveTrade() => Remove(ref _trade);

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            for (var i = 0; i < _doors.Length; i++) Remove(ref _doors[i]);
            RemoveReward();
            RemoveRest();
            RemoveTrade();
            _visuals.Dispose();
        }

        private void CheckRoom()
        {
            if (_disposed || _room.IsDisposed) throw new ObjectDisposedException(nameof(RiftSites));
        }

        private Site AddSpot(bool rest, string prompt, Action interact)
        {
            CheckRoom();
            if (interact == null) throw new ArgumentNullException(nameof(interact));
            if (_reward != null || _rest != null || _trade != null) throw new InvalidOperationException("奖励点已经被占用。");
            var point = _room.RewardSpot;
            return Register(_visuals.Spot(point, rest), point, point, prompt, interact, null);
        }

        private Site Register(Transform model, Vector3 point, Vector3 focusAt, string prompt, Action interact, RoomPlan plan)
        {
            var focus = _readability.CreateGroundMark("Focus", ReadabilityRole.Pickup, model);
            focus.transform.position = focusAt + Vector3.up * ReadabilityKit.GroundLift;
            focus.transform.rotation = Quaternion.identity;
            focus.SetCircle(1.05f);
            focus.SetHatch(0f);
            focus.gameObject.SetActive(false);
            var site = new Site(model, focus.gameObject, point, prompt, interact, plan);
            _registry.Register(site);
            return site;
        }

        private void Remove(ref Site site)
        {
            if (site == null) return;
            _registry.Unregister(site);
            site.Release();
            site = null;
        }

        /// <summary>门保留生成时的计划,可由当前提示的 Target 读取;奖励和恢复点没有目标房间。</summary>
        public sealed class Site : IInteractable
        {
            private readonly Transform _model;
            private readonly GameObject _focus;
            private Action _interact;

            internal Site(Transform model, GameObject focus, Vector3 point, string prompt, Action interact, RoomPlan plan)
            {
                _model = model;
                _focus = focus;
                InteractionPoint = point;
                PromptKey = prompt;
                Plan = plan;
                _interact = interact;
            }

            public RoomPlan Plan { get; }
            public Vector3 InteractionPoint { get; }
            public string PromptKey { get; }
            public bool IsAvailable => _interact != null && _model != null && _model.gameObject.activeInHierarchy;

            public void SetFocused(bool focused)
            {
                if (!IsAvailable) return;
                _focus.SetActive(focused);
                // 第一人称下可能看不见脚边的光圈,同时点亮裂面或花托,不改共享材质。
                MaterialPropertyBlock glow = null;
                if (focused)
                {
                    glow = new MaterialPropertyBlock();
                    glow.SetColor("_EmissionColor", new Color(0.36f, 0.28f, 0.08f));
                }
                _model.GetComponent<MeshRenderer>().SetPropertyBlock(glow);
            }

            public void Interact(Interactor interactor)
            {
                if (IsAvailable) _interact();
            }

            internal void Release()
            {
                _interact = null;
                if (_model == null) return;
                _model.gameObject.SetActive(false);
                RoomObjects.Destroy(_model.gameObject);
            }
        }
    }
}
