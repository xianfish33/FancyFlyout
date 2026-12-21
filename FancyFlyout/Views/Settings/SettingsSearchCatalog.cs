using FancyFlyout.Services;
using System;
using System.Collections.Generic;
using System.Linq;

namespace FancyFlyout.Views.Settings
{
    /// <summary>侧栏 AutoSuggestBox 的一条可搜索设置项</summary>
    public sealed class SettingsSearchResult
    {
        /// <summary>本地化的设置名称（大的白色行）</summary>
        public string Name { get; init; } = string.Empty;

        /// <summary>本地化的设置导航路径（小的灰色行）</summary>
        public string Location { get; init; } = string.Empty;

        public Type PageType { get; init; } = typeof(GeneralPage);
    }

    /// <summary>
    /// 所有设置卡片的静态目录，以其本地化字符串键及它所在的导航路径（页面 / 区块标题键）为索引
    /// 名称和路径在查询时经 LocalizationService 解析
    /// 每个指示器的卡片（共享的PersonalizationSectionControl）在其宿主页面各出现一次，
    /// 各自拥有唯一的路径路径行会提示配置项归属
    /// </summary>
    public static class SettingsSearchCatalog
    {
        private sealed record Entry(string NameKey, string[] LocationKeys, Type PageType);

        private static readonly Entry[] _entries =
        [
            // 通用
            new("LanguageHeader", ["GeneralHeader"], typeof(GeneralPage)),
            new("StartupHeader", ["GeneralHeader"], typeof(GeneralPage)),
            new("ImportExportHeader", ["GeneralHeader"], typeof(GeneralPage)),

            // 键盘操作指示器
            new("FlyoutCapsHeader", ["FlyoutsHeader", "KeyboardFlyoutHeader"], typeof(KeyboardIndicatorPage)),
            new("FlyoutNumHeader", ["FlyoutsHeader", "KeyboardFlyoutHeader"], typeof(KeyboardIndicatorPage)),
            new("FlyoutScrollHeader", ["FlyoutsHeader", "KeyboardFlyoutHeader"], typeof(KeyboardIndicatorPage)),
            new("FlyoutInsertHeader", ["FlyoutsHeader", "KeyboardFlyoutHeader"], typeof(KeyboardIndicatorPage)),

            new("KeyboardContinuousHeader", ["FlyoutsHeader", "KeyboardFlyoutHeader"], typeof(KeyboardIndicatorPage)),
            // 键盘个性化
            new("ExtendToEdgeHeader", ["FlyoutsHeader", "KeyboardFlyoutHeader", "PersonalizationHeader"], typeof(KeyboardIndicatorPage)),
            new("DwellHeader", ["FlyoutsHeader", "KeyboardFlyoutHeader", "PersonalizationHeader"], typeof(KeyboardIndicatorPage)),
            new("FadeHeader", ["FlyoutsHeader", "KeyboardFlyoutHeader", "PersonalizationHeader"], typeof(KeyboardIndicatorPage)),
            new("FadeInHeader", ["FlyoutsHeader", "KeyboardFlyoutHeader", "PersonalizationHeader"], typeof(KeyboardIndicatorPage)),
            new("FadeOutHeader", ["FlyoutsHeader", "KeyboardFlyoutHeader", "PersonalizationHeader"], typeof(KeyboardIndicatorPage)),
            new("OffsetHeader", ["FlyoutsHeader", "KeyboardFlyoutHeader", "PersonalizationHeader"], typeof(KeyboardIndicatorPage)),
            new("CornerRadiusHeader", ["FlyoutsHeader", "KeyboardFlyoutHeader", "PersonalizationHeader"], typeof(KeyboardIndicatorPage)),
            new("ThicknessHeader", ["FlyoutsHeader", "KeyboardFlyoutHeader", "PersonalizationHeader"], typeof(KeyboardIndicatorPage)),
            new("MinWidthHeader", ["FlyoutsHeader", "KeyboardFlyoutHeader", "PersonalizationHeader"], typeof(KeyboardIndicatorPage)),
            new("MinHeightHeader", ["FlyoutsHeader", "KeyboardFlyoutHeader", "PersonalizationHeader"], typeof(KeyboardIndicatorPage)),
            new("BorderColorHeader", ["FlyoutsHeader", "KeyboardFlyoutHeader", "PersonalizationHeader"], typeof(KeyboardIndicatorPage)),
            new("AccentHeader", ["FlyoutsHeader", "KeyboardFlyoutHeader", "PersonalizationHeader"], typeof(KeyboardIndicatorPage)),

            // 系统操作指示器
            new("SystemFlyoutHeader", ["FlyoutsHeader"], typeof(SystemIndicatorPage)),
            new("FlyoutBluetoothHeader", ["FlyoutsHeader", "SystemFlyoutHeader"], typeof(SystemIndicatorPage)),
            new("FlyoutWifiHeader", ["FlyoutsHeader", "SystemFlyoutHeader"], typeof(SystemIndicatorPage)),
            new("SystemContinuousHeader", ["FlyoutsHeader", "SystemFlyoutHeader", "PersonalizationHeader"], typeof(SystemIndicatorPage)),
            // 系统个性化
            new("ExtendToEdgeHeader", ["FlyoutsHeader", "SystemFlyoutHeader", "PersonalizationHeader"], typeof(SystemIndicatorPage)),
            new("DwellHeader", ["FlyoutsHeader", "SystemFlyoutHeader", "PersonalizationHeader"], typeof(SystemIndicatorPage)),
            new("FadeHeader", ["FlyoutsHeader", "SystemFlyoutHeader", "PersonalizationHeader"], typeof(SystemIndicatorPage)),
            new("FadeInHeader", ["FlyoutsHeader", "SystemFlyoutHeader", "PersonalizationHeader"], typeof(SystemIndicatorPage)),
            new("FadeOutHeader", ["FlyoutsHeader", "SystemFlyoutHeader", "PersonalizationHeader"], typeof(SystemIndicatorPage)),
            new("OffsetHeader", ["FlyoutsHeader", "SystemFlyoutHeader", "PersonalizationHeader"], typeof(SystemIndicatorPage)),
            new("CornerRadiusHeader", ["FlyoutsHeader", "SystemFlyoutHeader", "PersonalizationHeader"], typeof(SystemIndicatorPage)),
            new("ThicknessHeader", ["FlyoutsHeader", "SystemFlyoutHeader", "PersonalizationHeader"], typeof(SystemIndicatorPage)),
            new("MinWidthHeader", ["FlyoutsHeader", "SystemFlyoutHeader", "PersonalizationHeader"], typeof(SystemIndicatorPage)),
            new("MinHeightHeader", ["FlyoutsHeader", "SystemFlyoutHeader", "PersonalizationHeader"], typeof(SystemIndicatorPage)),
            new("BorderColorHeader", ["FlyoutsHeader", "SystemFlyoutHeader", "PersonalizationHeader"], typeof(SystemIndicatorPage)),
            new("AccentHeader", ["FlyoutsHeader", "SystemFlyoutHeader", "PersonalizationHeader"], typeof(SystemIndicatorPage)),

            // 媒体播放指示器
            new("MediaEnableHeader", ["FlyoutsHeader", "MediaFlyoutHeader"], typeof(MediaIndicatorPage)),
            new("MediaProgressBarHeader", ["FlyoutsHeader", "MediaFlyoutHeader"], typeof(MediaIndicatorPage)),
            new("MediaOrderControlsHeader", ["FlyoutsHeader", "MediaFlyoutHeader"], typeof(MediaIndicatorPage)),
            new("MediaPlayPauseHeader", ["FlyoutsHeader", "MediaFlyoutHeader"], typeof(MediaIndicatorPage)),
            // 媒体个性化
            new("ExtendToEdgeHeader", ["FlyoutsHeader", "MediaFlyoutHeader", "PersonalizationHeader"], typeof(MediaIndicatorPage)),
            new("DwellHeader", ["FlyoutsHeader", "MediaFlyoutHeader", "PersonalizationHeader"], typeof(MediaIndicatorPage)),
            new("FadeHeader", ["FlyoutsHeader", "MediaFlyoutHeader", "PersonalizationHeader"], typeof(MediaIndicatorPage)),
            new("FadeInHeader", ["FlyoutsHeader", "MediaFlyoutHeader", "PersonalizationHeader"], typeof(MediaIndicatorPage)),
            new("FadeOutHeader", ["FlyoutsHeader", "MediaFlyoutHeader", "PersonalizationHeader"], typeof(MediaIndicatorPage)),
            new("OffsetHeader", ["FlyoutsHeader", "MediaFlyoutHeader", "PersonalizationHeader"], typeof(MediaIndicatorPage)),
            new("CornerRadiusHeader", ["FlyoutsHeader", "MediaFlyoutHeader", "PersonalizationHeader"], typeof(MediaIndicatorPage)),
            new("ThicknessHeader", ["FlyoutsHeader", "MediaFlyoutHeader", "PersonalizationHeader"], typeof(MediaIndicatorPage)),
            new("MinWidthHeader", ["FlyoutsHeader", "MediaFlyoutHeader", "PersonalizationHeader"], typeof(MediaIndicatorPage)),
            new("MinHeightHeader", ["FlyoutsHeader", "MediaFlyoutHeader", "PersonalizationHeader"], typeof(MediaIndicatorPage)),
            new("BorderColorHeader", ["FlyoutsHeader", "MediaFlyoutHeader", "PersonalizationHeader"], typeof(MediaIndicatorPage)),
            new("MediaPositionHeader", ["FlyoutsHeader", "MediaFlyoutHeader", "PersonalizationHeader"], typeof(MediaIndicatorPage)),
            new("MediaLeftMarginHeader", ["FlyoutsHeader", "MediaFlyoutHeader", "PersonalizationHeader"], typeof(MediaIndicatorPage)),
            new("MediaCenterOffsetHeader", ["FlyoutsHeader", "MediaFlyoutHeader", "PersonalizationHeader"], typeof(MediaIndicatorPage)),
            new("MediaRightMarginHeader", ["FlyoutsHeader", "MediaFlyoutHeader", "PersonalizationHeader"], typeof(MediaIndicatorPage)),
            new("BackgroundHeader", ["FlyoutsHeader", "MediaFlyoutHeader", "PersonalizationHeader"], typeof(MediaIndicatorPage)),
            new("AcrylicAccentHeader", ["FlyoutsHeader", "MediaFlyoutHeader", "PersonalizationHeader"], typeof(MediaIndicatorPage)),
            new("ArtBlurHeader", ["FlyoutsHeader", "MediaFlyoutHeader", "PersonalizationHeader"], typeof(MediaIndicatorPage)),
            new("ArtFillHeader", ["FlyoutsHeader", "MediaFlyoutHeader", "PersonalizationHeader"], typeof(MediaIndicatorPage)),
            new("ArtTintHeader", ["FlyoutsHeader", "MediaFlyoutHeader", "PersonalizationHeader"], typeof(MediaIndicatorPage)),
            new("ArtOpacityHeader", ["FlyoutsHeader", "MediaFlyoutHeader", "PersonalizationHeader"], typeof(MediaIndicatorPage)),
            new("ArtCornerRadiusHeader", ["FlyoutsHeader", "MediaFlyoutHeader", "PersonalizationHeader"], typeof(MediaIndicatorPage)),

            // 媒体切换指示器
            new("SwitchEnableHeader", ["FlyoutsHeader", "TrackSwitchFlyoutHeader"], typeof(MediaSwitchIndicatorPage)),
            new("SwitchContinuousHeader", ["FlyoutsHeader", "TrackSwitchFlyoutHeader", "PersonalizationHeader"], typeof(MediaSwitchIndicatorPage)),
            // 切换个性化（MinWidth 卡片在该页复用为最大宽度）
            new("ExtendToEdgeHeader", ["FlyoutsHeader", "TrackSwitchFlyoutHeader", "PersonalizationHeader"], typeof(MediaSwitchIndicatorPage)),
            new("DwellHeader", ["FlyoutsHeader", "TrackSwitchFlyoutHeader", "PersonalizationHeader"], typeof(MediaSwitchIndicatorPage)),
            new("FadeHeader", ["FlyoutsHeader", "TrackSwitchFlyoutHeader", "PersonalizationHeader"], typeof(MediaSwitchIndicatorPage)),
            new("FadeInHeader", ["FlyoutsHeader", "TrackSwitchFlyoutHeader", "PersonalizationHeader"], typeof(MediaSwitchIndicatorPage)),
            new("FadeOutHeader", ["FlyoutsHeader", "TrackSwitchFlyoutHeader", "PersonalizationHeader"], typeof(MediaSwitchIndicatorPage)),
            new("OffsetHeader", ["FlyoutsHeader", "TrackSwitchFlyoutHeader", "PersonalizationHeader"], typeof(MediaSwitchIndicatorPage)),
            new("CornerRadiusHeader", ["FlyoutsHeader", "TrackSwitchFlyoutHeader", "PersonalizationHeader"], typeof(MediaSwitchIndicatorPage)),
            new("ThicknessHeader", ["FlyoutsHeader", "TrackSwitchFlyoutHeader", "PersonalizationHeader"], typeof(MediaSwitchIndicatorPage)),
            new("MaxWidthHeader", ["FlyoutsHeader", "TrackSwitchFlyoutHeader", "PersonalizationHeader"], typeof(MediaSwitchIndicatorPage)),
            new("MinHeightHeader", ["FlyoutsHeader", "TrackSwitchFlyoutHeader", "PersonalizationHeader"], typeof(MediaSwitchIndicatorPage)),
            new("BorderColorHeader", ["FlyoutsHeader", "TrackSwitchFlyoutHeader", "PersonalizationHeader"], typeof(MediaSwitchIndicatorPage)),
            new("MediaPositionHeader", ["FlyoutsHeader", "TrackSwitchFlyoutHeader", "PersonalizationHeader"], typeof(MediaSwitchIndicatorPage)),
            new("MediaLeftMarginHeader", ["FlyoutsHeader", "TrackSwitchFlyoutHeader", "PersonalizationHeader"], typeof(MediaSwitchIndicatorPage)),
            new("MediaCenterOffsetHeader", ["FlyoutsHeader", "TrackSwitchFlyoutHeader", "PersonalizationHeader"], typeof(MediaSwitchIndicatorPage)),
            new("MediaRightMarginHeader", ["FlyoutsHeader", "TrackSwitchFlyoutHeader", "PersonalizationHeader"], typeof(MediaSwitchIndicatorPage)),
            new("AvoidHeader", ["FlyoutsHeader", "TrackSwitchFlyoutHeader", "PersonalizationHeader"], typeof(MediaSwitchIndicatorPage)),
            new("AvoidDistanceHeader", ["FlyoutsHeader", "TrackSwitchFlyoutHeader", "PersonalizationHeader"], typeof(MediaSwitchIndicatorPage)),
            new("AvoidDirectionHeader", ["FlyoutsHeader", "TrackSwitchFlyoutHeader", "PersonalizationHeader"], typeof(MediaSwitchIndicatorPage)),
            new("DodgeExtendHeader", ["FlyoutsHeader", "TrackSwitchFlyoutHeader", "PersonalizationHeader"], typeof(MediaSwitchIndicatorPage)),
            new("BackgroundHeader", ["FlyoutsHeader", "TrackSwitchFlyoutHeader", "PersonalizationHeader"], typeof(MediaSwitchIndicatorPage)),
            new("AcrylicAccentHeader", ["FlyoutsHeader", "TrackSwitchFlyoutHeader", "PersonalizationHeader"], typeof(MediaSwitchIndicatorPage)),
            new("ArtBlurHeader", ["FlyoutsHeader", "TrackSwitchFlyoutHeader", "PersonalizationHeader"], typeof(MediaSwitchIndicatorPage)),
            new("ArtFillHeader", ["FlyoutsHeader", "TrackSwitchFlyoutHeader", "PersonalizationHeader"], typeof(MediaSwitchIndicatorPage)),
            new("ArtTintHeader", ["FlyoutsHeader", "TrackSwitchFlyoutHeader", "PersonalizationHeader"], typeof(MediaSwitchIndicatorPage)),
            new("ArtOpacityHeader", ["FlyoutsHeader", "TrackSwitchFlyoutHeader", "PersonalizationHeader"], typeof(MediaSwitchIndicatorPage)),
            new("ArtCornerRadiusHeader", ["FlyoutsHeader", "TrackSwitchFlyoutHeader", "PersonalizationHeader"], typeof(MediaSwitchIndicatorPage)),
        ];

        private const int MaxResults = 8;

        /// <summary>
        /// 过滤目录：查询与每个条目的名称和路径在每种受支持语言中匹配（多语言搜索）
        /// 不区分大小写，结果以当前语言显示
        /// </summary>
        public static List<SettingsSearchResult> Match(string query)
        {
            return _entries
                .Where(e => Matches(e, query))
                .Take(MaxResults)
                .Select(ToResult)
                .ToList();
        }

        /// <summary>与查询匹配的第一条目录项（回车回退）</summary>
        public static SettingsSearchResult? FirstMatch(string query)
        {
            return _entries
                .Where(e => Matches(e, query))
                .Select(ToResult)
                .FirstOrDefault();
        }

        private static bool Matches(Entry entry, string query)
        {
            if (string.IsNullOrWhiteSpace(query))
            {
                return false;
            }
            // 名称 + 路径，在每种语言表中解析。
            if (ContainsInAnyLanguage(entry.NameKey, query)
                || entry.LocationKeys.Any(k => ContainsInAnyLanguage(k, query)))
            {
                return true;
            }
            // 总是允许匹配当前语言的显示文本（覆盖某个语言表缺少该键的情况：T 的跨表回退输出）
            return ResolveName(entry).Contains(query, StringComparison.OrdinalIgnoreCase)
                || entry.LocationKeys.Any(k => LocalizationService.T(k).Contains(query, StringComparison.OrdinalIgnoreCase));
        }

        private static bool ContainsInAnyLanguage(string key, string query)
        {
            foreach (var language in LocalizationService.SupportedLanguages)
            {
                if (LocalizationService.TryGet(language, key, out var text)
                    && text.Contains(query, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        private static string ResolveName(Entry entry) => LocalizationService.T(entry.NameKey);

        private static SettingsSearchResult ToResult(Entry entry) => new()
        {
            Name = ResolveName(entry),
            Location = string.Join(" > ", entry.LocationKeys.Select(LocalizationService.T)),
            PageType = entry.PageType
        };
    }
}
