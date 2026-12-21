using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace FancyFlyout.Services
{
    /// <summary>
    /// 轻量级应用本地化：每种语言在 Assets/Localization 下一个 JSON 字符串表
    /// （数据驱动；不使用资源框架）——表文件以 culture 命名（zh-CN.json、en-US.json 等），
    /// 因此新增语言纯属增量操作。表由 SettingsContext 的语言设置解析
    /// （"system" 跟随操作系统 UI culture）。字符串按需解析，因此语言切换在下一次显示时生效。
    /// </summary>
    public static class LocalizationService
    {
        private const string DataDirectory = "Assets/Localization";

        // 懒加载一次：本地化目录中每个 *.json 生成 { culture: { key: text } }。
        // 数据缺失/损坏 → 表为 null → T() 直接返回 key 本身。
        private static readonly Dictionary<string, Dictionary<string, string>>? _tables = LoadTables();

        private static Dictionary<string, Dictionary<string, string>>? LoadTables()
        {
            try
            {
                var dir = Path.Combine(AppContext.BaseDirectory, DataDirectory.Replace('/', Path.DirectorySeparatorChar));
                var tables = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
                foreach (var file in Directory.EnumerateFiles(dir, "*.json"))
                {
                    var culture = Path.GetFileNameWithoutExtension(file);
                    if (JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(file)) is { } table)
                    {
                        tables[culture] = table;
                    }
                }
                return tables.Count > 0 ? tables : null;
            }
            catch (Exception)
            {
                // 数据文件缺失或损坏 — 退化为原样返回 key。
                return null;
            }
        }

        /// <summary>拥有表文件的 culture（如 "zh-CN"、"en-US"）。</summary>
        public static IEnumerable<string> SupportedLanguages => _tables?.Keys ?? Enumerable.Empty<string>();

        /// <summary>
        /// 按语言直接查找（无跨表回退）——供设置搜索使用，
        /// 以在每种受支持语言中匹配查询。
        /// </summary>
        public static bool TryGet(string language, string key, out string text)
        {
            text = string.Empty;
            return _tables is not null
                && _tables.TryGetValue(language, out var table)
                && table.TryGetValue(key, out text!);
        }

        /// <summary>生效的 UI culture：显式设置或操作系统语言。</summary>
        public static string CurrentLanguage => App.Current.SettingsContext.AppLanguage switch
        {
            "zh-CN" => "zh-CN",
            "en-US" => "en-US",
            _ => CultureInfo.CurrentUICulture.Name.StartsWith("zh", StringComparison.OrdinalIgnoreCase) ? "zh-CN" : "en-US"
        };

        /// <summary>
        /// 在当前语言的表中查找该 key，回退到另一语言的表；
        /// 未知 key 返回 key 本身。
        /// </summary>
        public static string T(string key)
        {
            if (_tables is not null)
            {
                var primary = CurrentLanguage;
                var fallback = primary == "zh-CN" ? "en-US" : "zh-CN";
                if (_tables.TryGetValue(primary, out var table) && table.TryGetValue(key, out var text))
                {
                    return text;
                }
                if (_tables.TryGetValue(fallback, out table) && table.TryGetValue(key, out text))
                {
                    return text;
                }
            }
            return key;
        }
    }
}
