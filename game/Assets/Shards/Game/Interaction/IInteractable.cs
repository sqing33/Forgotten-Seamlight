using System;
using System.Collections.Generic;
using UnityEngine;

namespace Shards.Game.Interaction
{
    /// <summary>
    /// 可以用交互键互动的东西:奖励、裂隙门、恢复点、商店物品都实现它(player-character 规格"交互")。
    /// </summary>
    public interface IInteractable
    {
        /// <summary>用来判断距离和朝向的位置(世界坐标)。</summary>
        Vector3 InteractionPoint { get; }

        /// <summary>交互提示文字的本地化键(例如"拾取""进入");界面用它加上按键名拼出提示。</summary>
        string PromptKey { get; }

        /// <summary>现在能不能交互。用过的恢复点、已失效的门返回假,就不会被选中。</summary>
        bool IsAvailable { get; }

        /// <summary>被选为当前交互目标(或不再是)时调用:在这里做"明确标示"。</summary>
        void SetFocused(bool focused);

        /// <summary>玩家按下交互键。</summary>
        void Interact(Interactor interactor);
    }

    /// <summary>界面显示交互提示需要的数据。</summary>
    public readonly struct InteractionPrompt
    {
        public InteractionPrompt(IInteractable target, string promptKey, string keyName)
        {
            Target = target;
            PromptKey = promptKey;
            KeyName = keyName;
        }

        public IInteractable Target { get; }

        /// <summary>提示文字的本地化键。</summary>
        public string PromptKey { get; }

        /// <summary>交互键当前绑定的按键名(取自输入绑定,所以重绑定后自动跟随)。</summary>
        public string KeyName { get; }
    }

    /// <summary>场上全部可交互物的登记表。可交互物在出现时登记、消失时注销。</summary>
    public sealed class InteractionRegistry
    {
        private readonly List<IInteractable> _items = new List<IInteractable>();

        public IReadOnlyList<IInteractable> Items => _items;

        public void Register(IInteractable item)
        {
            if (item == null)
            {
                throw new ArgumentNullException(nameof(item));
            }

            if (!_items.Contains(item))
            {
                _items.Add(item);
            }
        }

        public void Unregister(IInteractable item) => _items.Remove(item);
    }
}
