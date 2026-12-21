using FancyFlyout.Services;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Web.WebView2.Core;
using System;
using System.IO;
using System.Reflection;

namespace FancyFlyout.Views.Settings
{
    /// <summary>
    /// 关于页：应用名称 + 版本（跟随 Package.appxmanifest 的 Identity）
    /// 以及由 WebView2 中的自包含 HTML 渲染的动画应用图标。
    /// </summary>
    public sealed partial class AboutPage : Page
    {
        public AboutPage()
        {
            InitializeComponent();
            // 透明 WebView 背景，使 Mica/系统背景在动画图标周围透出。
            // 构造时也在代码中设置：仅靠 XAML 应用的值已被证明不可靠。
            AboutWebView.DefaultBackgroundColor = Microsoft.UI.Colors.Transparent;
#if DEBUG
            // Debug 标识药丸：仅 Debug 构建显示（Release 中 XAML 默认 Collapsed 且
            // 此赋值被编译剔除）。
            DebugPill.Visibility = Microsoft.UI.Xaml.Visibility.Visible;
#endif
            VersionTextBlock.Text = string.Format(
                System.Globalization.CultureInfo.CurrentCulture,
                LocalizationService.T("VersionFormat"),
                GetAppVersion());

            // 图标砖块与右侧文本列同高（两行文本）并保持 1:1，圆角矩形裁剪 —
            // 布局后与文本列尺寸变化时都要重新计算（WebView2 无法用 CornerRadius
            // 造型，圆角由 UIElement.Clip 矩形几何实现）。
            TextColumn.SizeChanged += (_, _) => UpdateIconTileLayout();
            Loaded += (_, _) => UpdateIconTileLayout();
        }

        /// <summary>
        /// 图标砖块尺寸：高度 = 右侧两行文本的实际高度，宽度 = 高度（1:1），
        /// 大圆角裁剪。文本列尚未布局时（高度 0）跳过 —
        /// Loaded / SizeChanged 会再次触发。
        /// 圆角通过 composition 圆角矩形几何裁剪实现：WinUI 的
        /// RectangleGeometry 没有 RadiusX/RadiusY（那是 WPF 的 API），
        /// Border.CornerRadius 也不裁剪子元素。
        /// </summary>
        private void UpdateIconTileLayout()
        {
            double height = TextColumn.ActualHeight;
            if (height <= 0 || double.IsNaN(height) || double.IsInfinity(height))
            {
                return;
            }

            IconTile.Height = height;
            IconTile.Width = height;
            AboutWebView.Width = height;
            AboutWebView.Height = height;

            // 大圆角：约 tile 高度的 1/4，限制在 8–24 DIP。
            double radius = Math.Clamp(height * 0.25, 8, 24);

            var visual = Microsoft.UI.Xaml.Hosting.ElementCompositionPreview.GetElementVisual(IconTile);
            var compositor = visual.Compositor;
            var geometry = compositor.CreateRoundedRectangleGeometry();
            geometry.Size = new System.Numerics.Vector2((float)height, (float)height);
            geometry.CornerRadius = new System.Numerics.Vector2((float)radius, (float)radius);
            var clip = compositor.CreateGeometricClip();
            clip.Geometry = geometry;
            visual.Clip = clip;
        }

        protected override void OnNavigatedTo(Microsoft.UI.Xaml.Navigation.NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            _ = InitializeWebViewAsync();
        }

        /// <summary>
        /// 把 Assets\About 映射到虚拟主机下，使打包（ms-appx）与
        /// 非打包（应用基目录）两种布局行为一致。
        /// </summary>
        private async System.Threading.Tasks.Task InitializeWebViewAsync()
        {
            try
            {
                await AboutWebView.EnsureCoreWebView2Async();

                // 在浏览器附加之后重新断言：环境附加会把预初始化的
                // Transparent 替换为默认的不透明白色 —
                // 这是"图标交互区域仍然不透明"报告背后的已知 WinUI3 WebView2 怪癖
                // （HTML 已是 background:transparent；不透明的是 WebView 自身的默认背景）。
                AboutWebView.DefaultBackgroundColor = Microsoft.UI.Colors.Transparent;

                // 禁用 WebView 自身的上下文菜单（右键）— 按用户要求，
                // 动画图标页用不到浏览器菜单。双保险：原生事件抑制系统菜单；
                // 注入的脚本同时取消页面级 contextmenu 事件，
                // 以覆盖缺少原生 API 的旧运行时。
                AboutWebView.CoreWebView2.ContextMenuRequested += (_, args) => args.Handled = true;
                _ = AboutWebView.CoreWebView2.AddScriptToExecuteOnDocumentCreatedAsync(
                    "document.addEventListener('contextmenu', function(e){e.preventDefault();});");

                var folder = Path.Combine(AppContext.BaseDirectory, "Assets", "About");
                AboutWebView.CoreWebView2.SetVirtualHostNameToFolderMapping(
                    "appassets.local", folder, CoreWebView2HostResourceAccessKind.Allow);
                AboutWebView.CoreWebView2.Navigate("https://appassets.local/about.html");
            }
            catch (Exception)
            {
                // WebView2 运行时不可用 — 页面只保留静态信息。
            }
        }

        /// <summary>
        /// 打包 / 带标识运行时读取实时包版本；普通
        /// 非打包运行回退到 csproj 的 XmlPeek 目标盖进
        /// 程序集信息性版本中的清单版本。
        /// </summary>
        internal static string GetAppVersion()
        {
            try
            {
                var v = Windows.ApplicationModel.Package.Current.Id.Version;
                return $"{v.Major}.{v.Minor}.{v.Build}.{v.Revision}";
            }
            catch (Exception)
            {
                var info = Assembly.GetEntryAssembly()
                    ?.GetCustomAttribute<AssemblyInformationalVersionAttribute>()
                    ?.InformationalVersion;
                return string.IsNullOrWhiteSpace(info) ? "1.0.0.0" : info;
            }
        }
    }
}
