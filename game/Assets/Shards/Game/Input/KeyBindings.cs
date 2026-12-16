using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;
using Shards.Game.Settings;
using UnityEngine.InputSystem;

namespace Shards.Game.Input
{
    /// <summary>
    /// 键鼠改键(任务 6.1 的键鼠部分;platform-support"按键重绑定"、release-experience"操作重绑"):
    /// 战斗动作表里每一个按键绑定是一项,改动只落在运行时输入实例的绑定覆盖上,再存进用户数据目录的 bindings.json。
    /// 鼠标位移(视线)与鼠标位置(瞄准落点)不是按键,不参与改键;界面动作表(菜单导航)也不参与。
    /// </summary>
    /// <remarks>
    /// 存盘只记与默认不同的项;文件缺失、损坏或来自更新的版本时按默认键位启动(损坏的随即被默认覆盖,未来版本的原件保留)。
    /// 运行时改到已占用的键由界面先问玩家:替换是两项互换,取消什么都不改。
    /// 读盘时任何一项都不会让两个动作落在同一个按键上:重复的项里没改过的让位,改过的退回默认键。
    /// </remarks>
    public sealed class KeyBindings
    {
        public const string FileName = "bindings.json";
        public const int FormatVersion = 1;

        private const string NameKeyPrefix = "settings.rebind.action.";

        /// <summary>一项可改键的绑定:一个动作的一条按键绑定(移动的四个方向各算一项)。</summary>
        public sealed class Entry
        {
            internal Entry(InputAction action, int bindingIndex, string id, string nameKey)
            {
                Action = action;
                BindingIndex = bindingIndex;
                Id = id;
                NameKey = nameKey;
            }

            public InputAction Action { get; }

            public int BindingIndex { get; }

            /// <summary>存盘用的标识:<c>Gameplay/动作名</c>,复合绑定的部件再加 <c>/部件名</c>。</summary>
            public string Id { get; }

            /// <summary>动作名称的本地化键。</summary>
            public string NameKey { get; }

            /// <summary>当前绑定的按键路径(有覆盖时是覆盖的路径)。</summary>
            public string Path => Action.bindings[BindingIndex].effectivePath;

            /// <summary>输入动作资产里的默认路径。</summary>
            public string DefaultPath => Action.bindings[BindingIndex].path;

            public bool IsDefault => InputKeyNames.SamePath(Path, DefaultPath);
        }

        private readonly ShardsInput _input;
        private readonly SettingsStore _store;
        private readonly Action<string> _log;
        private readonly List<Entry> _entries;

        public KeyBindings(ShardsInput input, string userDataDirectory, Action<string> log = null)
        {
            _input = input ?? throw new ArgumentNullException(nameof(input));
            if (string.IsNullOrEmpty(userDataDirectory))
            {
                throw new ArgumentException("用户数据目录不能为空。", nameof(userDataDirectory));
            }

            _log = log;
            _store = new SettingsStore(Path.Combine(userDataDirectory, FileName)) { Log = log };
            _entries = BuildCatalog(input);
        }

        /// <summary>任何一项的绑定改变后触发(读盘时不触发)。</summary>
        public event Action Changed;

        /// <summary>全部可改键的项,顺序与输入动作资产一致。</summary>
        public IReadOnlyList<Entry> Entries => _entries;

        /// <summary>最近一次读盘的结果。</summary>
        public SettingsLoadStatus LoadStatus { get; private set; } = SettingsLoadStatus.Missing;

        /// <summary>键位文件来自更新的版本或读不出来:本次改动不会写盘。</summary>
        public bool IsReadOnly => _store.IsReadOnly;

        public string FilePath => _store.FilePath;

        /// <summary>有没有哪一项与默认不同。</summary>
        public bool HasOverrides
        {
            get
            {
                foreach (var entry in _entries)
                {
                    if (!entry.IsDefault)
                    {
                        return true;
                    }
                }

                return false;
            }
        }

        /// <summary>一项当前绑定的按键名(给界面显示用)。</summary>
        public string DisplayName(Entry entry)
        {
            if (entry == null)
            {
                throw new ArgumentNullException(nameof(entry));
            }

            return _input.GetBindingDisplayName(entry.Action, entry.BindingIndex);
        }

        /// <summary>一条按键路径的显示名(冲突提示里写玩家刚按下的那个键)。</summary>
        public string DisplayName(string path) => _input.GetPathDisplayName(path);

        /// <summary>把 <paramref name="path"/> 改到 <paramref name="entry"/> 上会与哪些项冲突(它们现在就绑在这个按键上)。</summary>
        public IReadOnlyList<Entry> FindConflicts(Entry entry, string path)
        {
            if (entry == null)
            {
                throw new ArgumentNullException(nameof(entry));
            }

            var conflicts = new List<Entry>();
            foreach (var other in _entries)
            {
                if (!ReferenceEquals(other, entry) && InputKeyNames.SameKey(other.Path, path))
                {
                    conflicts.Add(other);
                }
            }

            return conflicts;
        }

        /// <summary>
        /// 把 <paramref name="entry"/> 改到 <paramref name="path"/>。这个按键已被别的项占用时:
        /// <paramref name="swap"/> 为真则把占用者改成本项原来的按键(两边都仍然有键可用),为假则什么都不改并返回 false。
        /// </summary>
        public bool TryRebind(Entry entry, string path, bool swap)
        {
            if (entry == null)
            {
                throw new ArgumentNullException(nameof(entry));
            }

            if (!InputKeyNames.IsBindable(path))
            {
                throw new ArgumentException($"按键路径 {path} 不是可以绑定的按键。", nameof(path));
            }

            var conflicts = FindConflicts(entry, path);
            if (conflicts.Count > 0 && !swap)
            {
                return false;
            }

            var previous = entry.Path;
            foreach (var other in conflicts)
            {
                other.Action.ApplyBindingOverride(other.BindingIndex, previous);
            }

            entry.Action.ApplyBindingOverride(entry.BindingIndex, path.Trim());
            Changed?.Invoke();
            return true;
        }

        /// <summary>全部恢复成输入动作资产里的默认键位。</summary>
        public void ResetToDefaults()
        {
            if (!HasOverrides)
            {
                return;
            }

            foreach (var action in _input.GameplayMap.actions)
            {
                action.RemoveAllBindingOverrides();
            }

            Changed?.Invoke();
        }

        /// <summary>读键位文件并把改动落到绑定上。任何情况下都不抛异常;返回读盘结果。</summary>
        public SettingsLoadStatus Load()
        {
            var status = _store.LoadJson(FormatVersion, out var root);
            foreach (var action in _input.GameplayMap.actions)
            {
                action.RemoveAllBindingOverrides();
            }

            if (status == SettingsLoadStatus.Loaded)
            {
                Apply(root["bindings"] as JObject);
            }
            else if (status == SettingsLoadStatus.Corrupt)
            {
                Save();
            }

            LoadStatus = status;
            return status;
        }

        /// <summary>把与默认不同的项写进键位文件(先写临时文件再替换)。写不了时返回 false,不抛异常。</summary>
        public bool Save()
        {
            var saved = new JObject();
            foreach (var entry in _entries)
            {
                if (!entry.IsDefault)
                {
                    saved[entry.Id] = entry.Path;
                }
            }

            return _store.SaveJson(new JObject
            {
                ["version"] = FormatVersion,
                ["bindings"] = saved,
            });
        }

        private static List<Entry> BuildCatalog(ShardsInput input)
        {
            var entries = new List<Entry>();
            foreach (var action in input.GameplayMap.actions)
            {
                var bindings = action.bindings;
                for (var i = 0; i < bindings.Count; i++)
                {
                    var binding = bindings[i];
                    if (binding.isComposite || !InputKeyNames.IsBindable(binding.path))
                    {
                        continue;
                    }

                    var part = binding.isPartOfComposite ? binding.name.ToLowerInvariant() : string.Empty;
                    var id = InputNames.GameplayMap + "/" + action.name + (part.Length > 0 ? "/" + part : string.Empty);
                    var nameKey = NameKeyPrefix + char.ToLowerInvariant(action.name[0]) + action.name.Substring(1) + (part.Length > 0 ? "." + part : string.Empty);
                    entries.Add(new Entry(action, i, id, nameKey));
                }
            }

            return entries;
        }

        private void Apply(JObject saved)
        {
            if (saved == null)
            {
                return;
            }

            var wanted = new Dictionary<Entry, string>();
            foreach (var entry in _entries)
            {
                var token = saved[entry.Id];
                if (token == null)
                {
                    continue;
                }

                var path = token.Type == JTokenType.String ? ((string)token).Trim() : null;
                if (!InputKeyNames.IsBindable(path))
                {
                    _log?.Invoke($"键位文件 {FilePath} 里 {entry.Id} 的按键 {token} 不可用,保持默认键位。");
                    continue;
                }

                if (!InputKeyNames.SamePath(path, entry.DefaultPath))
                {
                    wanted[entry] = path;
                }
            }

            // 先按存盘的键位排;两个动作落在同一个按键上时,没改过的项不让位,改过的项里排在后面的退回默认键;
            // 退回后又撞上的继续退,直到任何一次按键只触发一个动作。两项互换按键(替换冲突后的结果)照常生效。
            var planned = new Dictionary<Entry, string>();
            foreach (var entry in _entries)
            {
                planned[entry] = wanted.TryGetValue(entry, out var path) ? path : entry.DefaultPath;
            }

            bool changed;
            do
            {
                changed = false;
                var groups = new Dictionary<string, List<Entry>>(StringComparer.Ordinal);
                foreach (var entry in _entries)
                {
                    var key = InputKeyNames.Canonical(planned[entry]);
                    if (!groups.TryGetValue(key, out var list))
                    {
                        list = new List<Entry>();
                        groups[key] = list;
                    }

                    list.Add(entry);
                }

                foreach (var list in groups.Values)
                {
                    if (list.Count < 2)
                    {
                        continue;
                    }

                    var untouched = list.Exists(entry => !wanted.ContainsKey(entry));
                    var losers = new List<Entry>();
                    if (untouched)
                    {
                        losers.AddRange(list.FindAll(entry => wanted.ContainsKey(entry)));
                    }
                    else
                    {
                        losers.Add(list[list.Count - 1]);
                    }

                    foreach (var loser in losers)
                    {
                        _log?.Invoke($"键位文件 {FilePath} 里 {loser.Id} 的按键 {wanted[loser]} 与别的动作的按键重复,保持默认键位。");
                        wanted.Remove(loser);
                        planned[loser] = loser.DefaultPath;
                        changed = true;
                    }
                }
            }
            while (changed);

            foreach (var pair in wanted)
            {
                pair.Key.Action.ApplyBindingOverride(pair.Key.BindingIndex, pair.Value);
            }
        }
    }
}
