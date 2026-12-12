using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace Shards.Game.Characters
{
    /// <summary>
    /// 角色的动画图,运行时用 Playables 搭出来(design.md D2:不用动画控制器资产)。
    /// 三层:移动层(全身)、上半身动作层(带骨骼遮罩)、全身动作层。
    /// 图是手动推进的:每个剪辑播到哪一刻、各占多少权重都由调用方每帧给出,然后 <see cref="Evaluate"/> 立即把姿势写进骨骼。
    /// 所以姿势只是"代码时间轴此刻状态"的函数(design.md D8),暂停时自然静止,测试里也是确定的。
    /// </summary>
    public sealed class CharacterAnimationGraph : IDisposable
    {
        private const int LayerCount = 3;

        private sealed class Slot
        {
            public CharacterMotionClip Spec;
            public AnimationClipPlayable Playable;
            public int Layer;
            public int Input;
            public float Weight;
            public float Time;
        }

        private readonly Dictionary<CharacterMotion, Slot> _slots = new Dictionary<CharacterMotion, Slot>();
        private readonly List<Slot>[] _layerSlots = new List<Slot>[LayerCount];
        private readonly AnimationMixerPlayable[] _mixers = new AnimationMixerPlayable[LayerCount];
        private readonly float[] _layerWeights = new float[LayerCount];
        private readonly CharacterMotion[] _current = new CharacterMotion[LayerCount];
        private readonly float[] _fade = new float[LayerCount];
        private PlayableGraph _graph;
        private AnimationLayerMixerPlayable _layers;
        private AvatarMask _upperBodyMask;

        public CharacterAnimationGraph(Animator animator, CharacterRigAsset rig)
        {
            if (animator == null)
            {
                throw new ArgumentNullException(nameof(animator));
            }

            if (rig == null)
            {
                throw new ArgumentNullException(nameof(rig));
            }

            _graph = PlayableGraph.Create($"Character {rig.DisplayName}");
            _graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            _layers = AnimationLayerMixerPlayable.Create(_graph, LayerCount);

            for (var layer = 0; layer < LayerCount; layer++)
            {
                _layerSlots[layer] = new List<Slot>();
            }

            foreach (var spec in rig.Motions)
            {
                if (spec.Clip == null || _slots.ContainsKey(spec.Motion))
                {
                    continue;
                }

                var slot = new Slot { Spec = spec, Layer = (int)spec.Layer };
                slot.Input = _layerSlots[slot.Layer].Count;
                _layerSlots[slot.Layer].Add(slot);
                _slots.Add(spec.Motion, slot);
            }

            for (var layer = 0; layer < LayerCount; layer++)
            {
                var slots = _layerSlots[layer];
                var mixer = AnimationMixerPlayable.Create(_graph, slots.Count);
                for (var i = 0; i < slots.Count; i++)
                {
                    var playable = AnimationClipPlayable.Create(_graph, slots[i].Spec.Clip);
                    playable.SetApplyFootIK(false);
                    playable.SetApplyPlayableIK(false);
                    playable.SetSpeed(0d);
                    slots[i].Playable = playable;
                    _graph.Connect(playable, 0, mixer, i);
                    mixer.SetInputWeight(i, 0f);
                }

                _mixers[layer] = mixer;
                _graph.Connect(mixer, 0, _layers, layer);
                _layers.SetInputWeight(layer, layer == 0 ? 1f : 0f);
            }

            _upperBodyMask = CreateUpperBodyMask(animator.transform, rig);
            if (_upperBodyMask != null)
            {
                _layers.SetLayerMaskFromAvatarMask((uint)CharacterMotionLayer.UpperBody, _upperBodyMask);
            }

            var output = AnimationPlayableOutput.Create(_graph, "Pose", animator);
            output.SetSourcePlayable(_layers);
        }

        public bool IsValid => _graph.IsValid();

        public bool Has(CharacterMotion motion) => _slots.ContainsKey(motion);

        public CharacterMotionClip SpecOf(CharacterMotion motion) => _slots.TryGetValue(motion, out var slot) ? slot.Spec : null;

        /// <summary>某一层当前的动作;没有时为 <see cref="CharacterMotion.None"/>。移动层不走这个。</summary>
        public CharacterMotion CurrentOn(CharacterMotionLayer layer) => _current[(int)layer];

        /// <summary>某一层此刻的权重(0 到 1)。</summary>
        public float LayerWeight(CharacterMotionLayer layer) => _layerWeights[(int)layer];

        /// <summary>某个动作在它那一层里的权重(0 到 1)。</summary>
        public float WeightOf(CharacterMotion motion) => _slots.TryGetValue(motion, out var slot) ? slot.Weight : 0f;

        /// <summary>某个动作的剪辑此刻播到哪里(秒)。</summary>
        public float TimeOf(CharacterMotion motion) => _slots.TryGetValue(motion, out var slot) ? slot.Time : 0f;

        /// <summary>设置一个动作的剪辑播到哪一刻(秒)。循环的剪辑自动回绕,不循环的夹在首尾之间。</summary>
        public void SetTime(CharacterMotion motion, float seconds)
        {
            if (!_slots.TryGetValue(motion, out var slot))
            {
                return;
            }

            var length = slot.Spec.Length;
            if (length > 0f)
            {
                seconds = slot.Spec.Loop ? Mathf.Repeat(seconds, length) : Mathf.Clamp(seconds, 0f, length);
            }

            slot.Time = seconds;
        }

        /// <summary>直接设置移动层里一个动作的权重(调用方自己做平滑;一层内的权重在求值时归一)。</summary>
        public void SetLocomotionWeight(CharacterMotion motion, float weight)
        {
            if (_slots.TryGetValue(motion, out var slot) && slot.Layer == 0)
            {
                slot.Weight = Mathf.Max(0f, weight);
            }
        }

        /// <summary>
        /// 让一个动作层播放某个动作(在 <paramref name="fadeSeconds"/> 内淡入,同层的其他动作同时淡出)。
        /// <paramref name="motion"/> 为 <see cref="CharacterMotion.None"/> 时这一层淡出,露出下面的层。
        /// </summary>
        public void SetAction(CharacterMotionLayer layer, CharacterMotion motion, float fadeSeconds)
        {
            var index = (int)layer;
            if (index == 0)
            {
                throw new ArgumentException("移动层的权重用 SetLocomotionWeight 设置。", nameof(layer));
            }

            if (motion != CharacterMotion.None && (!_slots.TryGetValue(motion, out var slot) || slot.Layer != index))
            {
                motion = CharacterMotion.None;
            }

            _current[index] = motion;
            _fade[index] = Mathf.Max(0f, fadeSeconds);
        }

        /// <summary>推进权重的淡入淡出,把各剪辑的时刻与权重写进图里并立即求值:骨骼在这次调用返回时已经是新的姿势。</summary>
        public void Evaluate(float deltaTime)
        {
            if (!_graph.IsValid())
            {
                return;
            }

            for (var layer = 1; layer < LayerCount; layer++)
            {
                StepActionLayer(layer, deltaTime);
            }

            _layerWeights[0] = 1f;
            for (var layer = 0; layer < LayerCount; layer++)
            {
                var slots = _layerSlots[layer];
                var total = 0f;
                for (var i = 0; i < slots.Count; i++)
                {
                    total += slots[i].Weight;
                }

                for (var i = 0; i < slots.Count; i++)
                {
                    var slot = slots[i];
                    _mixers[layer].SetInputWeight(i, total > 1e-5f ? slot.Weight / total : 0f);

                    // 设两次:第二次把"上一刻"也对齐到这一刻,避免图把时间跳变当成经过了一段时间。
                    slot.Playable.SetTime(slot.Time);
                    slot.Playable.SetTime(slot.Time);
                }

                _layers.SetInputWeight(layer, _layerWeights[layer]);
            }

            _graph.Evaluate(0f);
        }

        public void Dispose()
        {
            if (_graph.IsValid())
            {
                _graph.Destroy();
            }

            if (_upperBodyMask != null)
            {
                UnityEngine.Object.Destroy(_upperBodyMask);
                _upperBodyMask = null;
            }
        }

        private void StepActionLayer(int layer, float deltaTime)
        {
            var slots = _layerSlots[layer];
            var current = _current[layer];
            var step = _fade[layer] > 1e-5f ? deltaTime / _fade[layer] : 1f;

            if (current == CharacterMotion.None)
            {
                // 整层淡出;层内各动作保持原有比例,淡到底之后清空。
                _layerWeights[layer] = Mathf.MoveTowards(_layerWeights[layer], 0f, step);
                if (_layerWeights[layer] <= 0f)
                {
                    for (var i = 0; i < slots.Count; i++)
                    {
                        slots[i].Weight = 0f;
                    }
                }

                return;
            }

            // 这一层原本是空的:直接把新动作放满,由层的权重负责淡入,免得和一个不存在的"旧动作"混合。
            var empty = _layerWeights[layer] <= 0f;
            for (var i = 0; i < slots.Count; i++)
            {
                var slot = slots[i];
                var target = slot.Spec.Motion == current ? 1f : 0f;
                slot.Weight = empty ? target : Mathf.MoveTowards(slot.Weight, target, step);
            }

            _layerWeights[layer] = Mathf.MoveTowards(_layerWeights[layer], 1f, step);
        }

        /// <summary>上半身遮罩:上半身根骨骼和它下面的骨骼(去掉排除的分支)受上半身层控制,其余不受。</summary>
        private static AvatarMask CreateUpperBodyMask(Transform animatorRoot, CharacterRigAsset rig)
        {
            if (string.IsNullOrEmpty(rig.UpperBodyRootBone))
            {
                return null;
            }

            var upperRoot = CharacterModel.FindDeep(animatorRoot, rig.UpperBodyRootBone);
            if (upperRoot == null)
            {
                Debug.LogError($"[Shards] 角色 {rig.DisplayName} 里找不到上半身根骨骼 {rig.UpperBodyRootBone};上半身动作会盖住全身。");
                return null;
            }

            var excluded = new List<Transform>();
            foreach (var name in rig.UpperBodyExcludedBones)
            {
                var bone = CharacterModel.FindDeep(animatorRoot, name);
                if (bone != null)
                {
                    excluded.Add(bone);
                }
            }

            // 路径相对动画器所在的节点(根节点是空串),和剪辑里的曲线路径是同一种写法。
            var all = animatorRoot.GetComponentsInChildren<Transform>(true);
            var mask = new AvatarMask { name = "Upper Body (runtime)" };
            mask.transformCount = all.Length;
            for (var index = 0; index < all.Length; index++)
            {
                var bone = all[index];
                var isUpper = bone == upperRoot || bone.IsChildOf(upperRoot);
                for (var i = 0; isUpper && i < excluded.Count; i++)
                {
                    isUpper = bone != excluded[i] && !bone.IsChildOf(excluded[i]);
                }

                mask.SetTransformPath(index, AnimationPath(animatorRoot, bone));
                mask.SetTransformActive(index, isUpper);
            }

            return mask;
        }

        private static string AnimationPath(Transform root, Transform bone)
        {
            if (bone == root)
            {
                return string.Empty;
            }

            var path = bone.name;
            for (var parent = bone.parent; parent != null && parent != root; parent = parent.parent)
            {
                path = parent.name + "/" + path;
            }

            return path;
        }
    }
}
