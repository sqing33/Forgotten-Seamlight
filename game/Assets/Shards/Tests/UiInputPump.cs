using System;
using System.Collections;
using System.Linq;
using System.Reflection;

namespace Shards.Tests
{
    /// <summary>
    /// 让 UI Toolkit 面板在批处理模式的测试里收到虚拟键鼠的输入。
    /// </summary>
    /// <remarks>
    /// 批处理模式没有游戏窗口,程序始终处于"没有获得焦点"的状态。UI Toolkit 的事件系统每帧更新时
    /// 按"应用没有焦点就忽略输入"处理(<c>DefaultEventSystem.Update(UpdateMode.IgnoreIfAppNotFocused)</c>),
    /// 于是虚拟键鼠的指针事件进了事件系统的队列却一直没人处理:有窗口时能点到的按钮,测试里点不到。
    /// <para>
    /// 这里在输入更新之后手动调用一次事件系统的更新(模式为"总是处理")。走的是与有窗口时完全相同的
    /// 输入路径:虚拟设备 → 输入系统 → UI 输入提供者 → 事件系统 → 面板 → 控件;只是最后那一步的
    /// "每帧更新一次"由测试来推。输入动作表的按键(例如 Esc)走的是游戏自己的动作,不经过这里。
    /// </para>
    /// <para>
    /// 用到的是引擎的内部类型,只通过反射访问,名字对不上时抛出带说明的异常,不静默跳过。
    /// </para>
    /// </remarks>
    public static class UiInputPump
    {
        private const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public;

        private static MethodInfo _update;
        private static object _always;

        /// <summary>处理面板事件系统里排队的输入事件;没有 UI Toolkit 面板在接收输入时抛出异常。</summary>
        public static void Pump()
        {
            var pumped = 0;
            foreach (var system in FindEventSystems())
            {
                if (_update == null)
                {
                    var update = system.GetType().GetMethods(Any).FirstOrDefault(method =>
                        method.Name == "Update" && method.GetParameters().Length == 1 && method.GetParameters()[0].ParameterType.IsEnum);
                    var modeType = update?.GetParameters()[0].ParameterType;
                    if (modeType == null || !Enum.GetNames(modeType).Contains("Always"))
                    {
                        throw Missing("找不到 DefaultEventSystem.Update(UpdateMode.Always)。");
                    }

                    _update = update;
                    _always = Enum.Parse(modeType, "Always");
                }

                _update.Invoke(system, new[] { _always });
                pumped++;
            }

            if (pumped == 0)
            {
                throw new InvalidOperationException("没有 UI Toolkit 面板在接收输入(事件系统没有注册)。");
            }
        }

        private static IEnumerable FindEventSystems()
        {
            var provider = AppDomain.CurrentDomain.GetAssemblies()
                .Select(assembly => assembly.GetType("UnityEngine.InputForUI.EventProvider"))
                .FirstOrDefault(type => type != null);
            var registrations = provider?.GetField("_registrations", BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null) as IEnumerable;
            if (registrations == null)
            {
                throw Missing("找不到 InputForUI.EventProvider._registrations。");
            }

            foreach (var registration in registrations)
            {
                var handler = registration.GetType().GetField("handler", Any)?.GetValue(registration) as Delegate;
                var processor = handler?.Target;
                var system = processor?.GetType().GetField("m_EventSystem", Any)?.GetValue(processor);
                if (system != null)
                {
                    yield return system;
                }
            }
        }

        private static InvalidOperationException Missing(string what) =>
            new InvalidOperationException(
                what + " UI Toolkit 的内部结构可能变了;批处理模式下需要它来把虚拟键鼠的输入送进面板,见本类的说明。");
    }
}
