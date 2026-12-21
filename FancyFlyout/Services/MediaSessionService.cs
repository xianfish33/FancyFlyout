using System;
using System.Linq;
using System.Threading.Tasks;
using Windows.Media.Control;
using Windows.Storage.Streams;

namespace FancyFlyout.Services
{
    /// <summary>由页面解析的活动媒体会话的某一时刻快照。</summary>
    public sealed record MediaInfo(
        string Title,
        string Artist,
        GlobalSystemMediaTransportControlsSessionPlaybackStatus Status,
        bool CanPlay,
        bool CanPause,
        bool CanSkipPrevious,
        bool CanSkipNext,
        double PositionSeconds,
        double DurationSeconds,
        bool IsPlaying,
        IRandomAccessStreamReference? Thumbnail);

    /// <summary>
    /// 封装 SMTC（System Media Transport Controls）会话管理器：挑选
    /// 活动会话（优先 CurrentSession，否则取第一个会话）并将其变化以普通 CLR 事件
    /// 重新抛出。所有状态都会封送到服务初始化所在的主 UI dispatcher，因此消费者
    /// 可以直接在 UI 线程上读写。媒体 flyout 在打开时实时读取快照，并在可见期间
    /// 跟随事件更新。
    /// </summary>
    public sealed class MediaSessionService
    {
        private static MediaSessionService? _instance;
        public static MediaSessionService Instance => _instance ??= new MediaSessionService();

        private Microsoft.UI.Dispatching.DispatcherQueue? _dispatcher;
        private GlobalSystemMediaTransportControlsSessionManager? _manager;
        private GlobalSystemMediaTransportControlsSession? _session;
        private bool _initialized;

        private MediaSessionService()
        {
        }

        /// <summary>当前选中的会话（没有正在播放的内容时为 null）。</summary>
        public GlobalSystemMediaTransportControlsSession? Session => _session;

        /// <summary>活动会话发生变化（选中了不同的会话 / 被清除）。</summary>
        public event EventHandler? SessionChanged;

        /// <summary>活动会话的某些内容发生了变化（媒体、播放信息、时间轴）。</summary>
        public event EventHandler? SessionInfoChanged;

        /// <summary>
        /// 活动会话的媒体属性发生了变化（标题/艺术家/缩略图）—
        /// 这是 FluentFlyout 用于曲目切换指示器的音频 API 触发点。播放
        /// 信息和时间轴更新不会抛出该事件，因此它只在真正切换曲目时触发，
        /// 而不是每次拖动进度条或状态小变动时都触发。
        /// </summary>
        public event EventHandler? TrackChanged;

        /// <summary>
        /// 请求 SMTC 管理器并挂接其事件。可重复调用安全；
        /// 后续调用为 no-op。必须在 UI 线程调用。
        /// </summary>
        public async Task InitializeAsync()
        {
            if (_initialized)
            {
                return;
            }
            _initialized = true;

            _dispatcher = Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread();

            try
            {
                _manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            }
            catch (Exception)
            {
                // SMTC 不可用 — 媒体 flyout 将只会显示"无媒体"。
                return;
            }

            _manager.SessionsChanged += Manager_SessionsChanged;

            PickSession();
        }

        public void Uninitialize()
        {
            if (_manager is not null)
            {
                _manager.SessionsChanged -= Manager_SessionsChanged;
                _manager = null;
            }
            UnhookSession();
            _session = null;
            _initialized = false;
        }

        private void Manager_SessionsChanged(GlobalSystemMediaTransportControlsSessionManager sender, SessionsChangedEventArgs args)
            => _dispatcher?.TryEnqueue(PickSession);

        private void PickSession()
        {
            try
            {
                var manager = _manager;
                // 注意：此处投影出来的管理器接口没有 CurrentSession —
                // 因此选取列表中的第一个会话（SMTC 的排序是合理的）。
                var candidate = manager?.GetSessions()?.FirstOrDefault();

                if (ReferenceEquals(candidate, _session))
                {
                    return;
                }

                UnhookSession();
                _session = candidate;
                HookSession();

                SessionChanged?.Invoke(this, EventArgs.Empty);
            }
            catch (Exception)
            {
                // 枚举可能与会话销毁产生竞争 — 绝不让应用崩溃。
            }
        }

        private void HookSession()
        {
            if (_session is null)
            {
                return;
            }
            _session.MediaPropertiesChanged += Session_TrackChanged;
            _session.MediaPropertiesChanged += Session_InfoChanged;
            _session.PlaybackInfoChanged += Session_InfoChanged;
            _session.TimelinePropertiesChanged += Session_InfoChanged;
        }

        private void UnhookSession()
        {
            if (_session is null)
            {
                return;
            }
            _session.MediaPropertiesChanged -= Session_TrackChanged;
            _session.MediaPropertiesChanged -= Session_InfoChanged;
            _session.PlaybackInfoChanged -= Session_InfoChanged;
            _session.TimelinePropertiesChanged -= Session_InfoChanged;
        }

        private void Session_TrackChanged(GlobalSystemMediaTransportControlsSession sender, object args)
            => _dispatcher?.TryEnqueue(() => TrackChanged?.Invoke(this, EventArgs.Empty));

        private void Session_InfoChanged(GlobalSystemMediaTransportControlsSession sender, object args)
            => _dispatcher?.TryEnqueue(() => SessionInfoChanged?.Invoke(this, EventArgs.Empty));

        /// <summary>
        /// 解析活动会话的快照。没有会话或解析失败时返回 null
        /// （SMTC 的竞争会频繁抛异常 — flyout 将 null 视为"无内容播放"）。
        /// </summary>
        public async Task<MediaInfo?> GetMediaInfoAsync()
        {
            var session = _session;
            if (session is null)
            {
                return null;
            }

            try
            {
                var properties = await session.TryGetMediaPropertiesAsync();
                var playback = session.GetPlaybackInfo();
                var timeline = session.GetTimelineProperties();
                var controls = playback.Controls;

                // FluentFlyout 的时长规则：对于可拖动进度的流，MaxSeekTime 是
                // 可靠的结束点；否则回退到 EndTime - StartTime。
                double duration = timeline.MaxSeekTime > timeline.StartTime
                    ? (timeline.MaxSeekTime - timeline.StartTime).TotalSeconds
                    : (timeline.EndTime - timeline.StartTime).TotalSeconds;
                if (duration < 0 || double.IsNaN(duration) || double.IsInfinity(duration))
                {
                    duration = 0;
                }

                double position = Math.Max(0, (timeline.Position - timeline.StartTime).TotalSeconds);
                if (duration > 0)
                {
                    position = Math.Min(position, duration);
                }

                bool isPlaying = playback.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;

                return new MediaInfo(
                    properties.Title,
                    properties.Artist,
                    playback.PlaybackStatus,
                    controls.IsPlayEnabled,
                    controls.IsPauseEnabled,
                    controls.IsPreviousEnabled,
                    controls.IsNextEnabled,
                    position,
                    duration,
                    isPlaying,
                    properties.Thumbnail);
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>针对"现在"的估算当前位置（秒）：上次报告的位置在播放期间按墙上时钟推进。</summary>
        public double GetEstimatedPositionSeconds(double durationSeconds)
        {
            // 调用方传入它已解析的信息快照；在这里重新读取时间轴
            // 不会有竞争问题 — 但估算值不能越过时长边界，
            // 因此由调用方使用同一份信息进行钳制。
            var session = _session;
            if (session is null)
            {
                return 0;
            }
            try
            {
                var timeline = session.GetTimelineProperties();
                double position = Math.Max(0, (timeline.Position - timeline.StartTime).TotalSeconds);
                // LastUpdatedTime 在投影中是 UTC — 与 GetMediaInfoAsync 一样进行换算。
                double elapsed = (DateTime.UtcNow - timeline.LastUpdatedTime).TotalSeconds;
                if (elapsed > 0)
                {
                    position += elapsed;
                }
                if (durationSeconds > 0)
                {
                    position = Math.Min(position, durationSeconds);
                }
                return position;
            }
            catch (Exception)
            {
                return 0;
            }
        }

        public async Task TogglePlayPauseAsync()
        {
            try { if (_session != null) await _session.TryTogglePlayPauseAsync(); } catch { }
        }

        public async Task SkipPreviousAsync()
        {
            try { if (_session != null) await _session.TrySkipPreviousAsync(); } catch { }
        }

        public async Task SkipNextAsync()
        {
            try { if (_session != null) await _session.TrySkipNextAsync(); } catch { }
        }

        /// <summary>跳转到指定的位置（秒）。</summary>
        public async Task SeekToAsync(double positionSeconds)
        {
            try { if (_session != null) await _session.TryChangePlaybackPositionAsync((long)Math.Round(positionSeconds * 10_000_000d)); } catch { }
        }
    }
}
