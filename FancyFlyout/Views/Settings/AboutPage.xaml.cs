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

            // 许可证 / 项目页面 / 开源软件许可的本地化文案；
            // 语言切换时重新应用（与设置页相同的订阅模式）。
            ApplyLocalizedChrome();
            Unloaded += AboutPage_Unloaded;
            App.Current.SettingsContext.PropertyChanged += SettingsContext_PropertyChanged;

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

        /// <summary>应用许可证区段的本地化文案（构造与语言切换时调用）。</summary>
        private void ApplyLocalizedChrome()
        {
            // Expander 1：开源软件 — 左"许可证"（GPL-3.0，点击弹对话框）
            // 右"项目页面"。
            OpenSoftwareExpander.Header = LocalizationService.T("AboutOpenSourceShortHeader");
            LicenseLabel.Text = LocalizationService.T("AboutLicenseLabel");
            GplLinkButton.Content = "GPL-3.0";
            ProjectLabel.Text = LocalizationService.T("AboutProjectLabel");
            ProjectLinkButton.Content = LocalizationService.T("AboutProjectLink");

            // Expander 2：开源软件许可 — 全部许可链接（CommunityToolkit 合并）。
            OpenSourceLicensesExpander.Header = LocalizationService.T("AboutOpenSourceHeader");
            string mit = LocalizationService.T("LicenseMitSuffix");
            WinUIExLinkButton.Content = "WinUIEx" + mit;
            CommunityToolkitLinkButton.Content = "CommunityToolkit" + mit;
            WinAppSdkLinkButton.Content = "Windows App SDK" + mit;
        }

        /// <summary>
        /// 许可证链接：打开 ContentDialog 显示内置资源中的 GPL-3.0 纯文本
        /// 全文（等宽字体、可选中、可滚动）——离线显示，不依赖网络。
        /// 对话框"关闭"左侧的 GPL-3.0 主按钮跳转 gnu.org 在线版本。
        /// 对话框为代码创建（官方文档 "create in code" 模式：new + XamlRoot +
        /// ShowAsync；事件订阅不能写在对象初始值设定项中，故以语句接线）。
        /// </summary>
        private async void GplLinkButton_Click(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
        {
            // 同一时刻只允许一个许可证对话框：前一个尚未关闭时忽略再次点击。
            // （ContentDialog 全线程同时只能开一个，官方文档明确会抛异常。）
            if (_gplDialogOpen)
            {
                return;
            }
            _gplDialogOpen = true;

            // 内容先就绪再 ShowAsync：在打开动画进行中改动内容会导致重新布局、
            // 打开入场动画中断不播放。
            var textBlock = new TextBlock
            {
                Text = LocalizationService.T("GplDialogLoadFailed"),
                TextWrapping = Microsoft.UI.Xaml.TextWrapping.Wrap,
                FontFamily = new Microsoft.UI.Xaml.Media.FontFamily("Consolas, Cascadia Mono, Courier New"),
                IsTextSelectionEnabled = true
            };
            try
            {
                // 内置资源：随打包/部署与 about.html 同目录（Assets\About）。
                string path = Path.Combine(AppContext.BaseDirectory, "Assets", "About", "gpl-3.0.txt");
                textBlock.Text = await File.ReadAllTextAsync(path);
            }
            catch (Exception)
            {
                // 资源文件缺失（理论上不可能）— 保持失败提示并指引用户走在线链接。
            }

            var dialog = new ContentDialog
            {
                Title = LocalizationService.T("GplDialogTitle"),
                Content = new ScrollViewer
                {
                    MaxHeight = 480,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    Content = textBlock
                },
                // 主按钮位于"关闭"左侧：跳转在线全文。
                PrimaryButtonText = "GPL-3.0",
                CloseButtonText = LocalizationService.T("GplDialogClose"),
                DefaultButton = ContentDialogButton.Close,
                XamlRoot = XamlRoot
            };
            dialog.PrimaryButtonClick += async (_, _) =>
                _ = Windows.System.Launcher.LaunchUriAsync(new Uri("https://www.gnu.org/licenses/gpl-3.0.txt"));
            // WinUI 3 已知 bug（microsoft-ui-xaml #8476）：ContentDialog 隐式默认样式
            // 不带动效模板，开/关动画不播放；必须显式赋 XamlControlsResources 中的
            // DefaultContentDialogStyle（社区验证的权威写法：从
            // Application.Current.Resources 显式取出再赋值）。
            if (Microsoft.UI.Xaml.Application.Current.Resources.TryGetValue("DefaultContentDialogStyle", out var styleObj)
                && styleObj is Microsoft.UI.Xaml.Style dialogStyle)
            {
                dialog.Style = dialogStyle;
            }
            dialog.Closed += (_, _) => _gplDialogOpen = false;
            _ = dialog.ShowAsync();
        }

        /// <summary>同一时刻最多一个许可证对话框（防重复点击叠加）。</summary>
        private bool _gplDialogOpen;

        private void SettingsContext_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName is "AppLanguage" or "" or null)
            {
                DispatcherQueue?.TryEnqueue(ApplyLocalizedChrome);
            }
        }

        private void AboutPage_Unloaded(object sender, Microsoft.UI.Xaml.RoutedEventArgs e)
        {
            App.Current.SettingsContext.PropertyChanged -= SettingsContext_PropertyChanged;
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
