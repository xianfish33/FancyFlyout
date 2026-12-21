using Microsoft.UI.Dispatching;
using System;
using System.Threading.Tasks;

namespace FancyFlyout.Services
{
    /// <summary>
    /// 面向系统操作指示器的系统无线设备（蓝牙 / Wi-Fi）状态监视器。
    /// InitializeAsync 时枚举一次 Windows.Devices.Radios，订阅
    /// 蓝牙和 Wi-Fi 无线设备的 Radio.StateChanged，并将其状态以普通事件
    /// <c>(radioKey, isOn)</c> 重新抛出，事件被封送到初始化线程的 dispatcher 上。
    /// 缺失的无线设备自然不产生事件；由消费者自行守护各自的显示条件。
    /// 不轮询注册表 — 仅使用 WinRT 无线设备状态。
    /// </summary>
    public sealed class SystemRadioService
    {
        public static SystemRadioService Instance { get; } = new();

        public event Action<string, bool>? RadioStateChanged;

        private DispatcherQueue? _dispatcher;
        private bool _initialized;

        private SystemRadioService()
        {
        }

        /// <summary>
        /// 枚举无线设备并挂接 StateChanged。可重复调用安全
        /// （后续调用为 no-op）。必须在 UI 线程调用（会捕获
        /// 该线程的 dispatcher）。之后出现的无线设备由 <see cref="RefreshAsync"/> 捕获。
        /// </summary>
        public async Task InitializeAsync()
        {
            if (_initialized)
            {
                return;
            }
            _initialized = true;

            _dispatcher = DispatcherQueue.GetForCurrentThread();
            await RefreshAsync();
        }

        /// <summary>
        /// 重新枚举无线设备（对每个无线设备对象重复订阅是幂等的；
        /// 启动时缺失的无线设备在此处出现）并抛出每个找到的无线设备的当前状态。
        /// </summary>
        public async Task RefreshAsync()
        {
            try
            {
                var radios = await Windows.Devices.Radios.Radio.GetRadiosAsync();
                foreach (var radio in radios)
                {
                    string? radioKey = radio.Kind switch
                    {
                        Windows.Devices.Radios.RadioKind.Bluetooth => "Bluetooth",
                        Windows.Devices.Radios.RadioKind.WiFi => "Wifi",
                        _ => null
                    };
                    if (radioKey is null)
                    {
                        continue;
                    }

                    // 幂等：同一个无线设备出现两次也不会挂接两个处理程序。
                    radio.StateChanged -= Radio_StateChanged;
                    radio.StateChanged += Radio_StateChanged;

                    // 这里绝不立即抛出状态：接线时报告当前状态会导致
                    // 每次应用启动时指示器都弹出一次。
                    // 指示器只对实际的状态变化（StateChanged）作出反应。
                }
            }
            catch (Exception)
            {
                // 无线设备枚举不可用（系统不支持 / 无权限）—
                // 系统指示器自然永远不会触发。
            }
        }

        public void Uninitialize()
        {
            RadioStateChanged = null;
            _initialized = false;
        }

        private void Radio_StateChanged(Windows.Devices.Radios.Radio sender, object args)
        {
            string? radioKey = sender.Kind switch
            {
                Windows.Devices.Radios.RadioKind.Bluetooth => "Bluetooth",
                Windows.Devices.Radios.RadioKind.WiFi => "Wifi",
                _ => null
            };
            if (radioKey is null)
            {
                return;
            }

            // RadioState.Unknown / Disabled / Off → "未开启"（只有 On 才抛出 isOn=true）。
            Raise(radioKey, sender.State == Windows.Devices.Radios.RadioState.On);
        }

        /// <summary>将事件封送到初始化线程的 dispatcher 上。</summary>
        private void Raise(string radioKey, bool isOn)
        {
            _dispatcher?.TryEnqueue(() => RadioStateChanged?.Invoke(radioKey, isOn));
        }
    }
}
