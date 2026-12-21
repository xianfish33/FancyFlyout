using FancyFlyout.Helper;
using FancyFlyout.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System;
using System.Collections.Generic;
using System.IO;
using Windows.Storage.Pickers;

namespace FancyFlyout.Views.Settings
{
    /// <summary>
    /// 常规设置：应用语言（zh/en/system，实时应用到 flyout 和
    /// UI chrome）、开机自启动（HKCU Run 键）和设置导入/导出（JSON）。
    /// </summary>
    public sealed partial class GeneralPage : Page
    {
        private readonly SettingsContext _settings = App.Current.SettingsContext;

        public GeneralPage()
        {
            InitializeComponent();
        }

        protected override void OnNavigatedTo(Microsoft.UI.Xaml.Navigation.NavigationEventArgs e)
        {
            ApplyLocalizedChrome();

            // 启动项：注册表是事实来源（可能已被外部编辑）。
            StartupToggle.IsOn = StartupHelper.IsEnabled();
            StartupToggle.Toggled += (s, _) => StartupHelper.SetEnabled(((ToggleSwitch)s).IsOn);

            Unloaded += GeneralPage_Unloaded;
            _settings.PropertyChanged += Settings_PropertyChanged;
        }

        // 语言变化必须刷新当前页面本身，而不仅是之后导航到的页面
        // （语言下拉框就在本页）。
        private void Settings_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName is "AppLanguage" or "" or null)
            {
                DispatcherQueue?.TryEnqueue(ApplyLocalizedChrome);
            }
        }

        private void GeneralPage_Unloaded(object sender, RoutedEventArgs e)
        {
            _settings.PropertyChanged -= Settings_PropertyChanged;
        }

        private bool _applyingChrome;

        /// <summary>应用本地化的卡片 chrome 并重新同步下拉框。</summary>
        private void ApplyLocalizedChrome()
        {
            _applyingChrome = true;

            LanguageCard.Header = LocalizationService.T("LanguageHeader");
            LanguageCard.Description = LocalizationService.T("LanguageDescription");
            StartupCard.Header = LocalizationService.T("StartupHeader");
            StartupCard.Description = LocalizationService.T("StartupDescription");
            ImportExportCard.Header = LocalizationService.T("ImportExportHeader");
            ImportExportCard.Description = LocalizationService.T("ImportExportDescription");
            ExportButton.Content = LocalizationService.T("ExportButton");
            ImportButton.Content = LocalizationService.T("ImportButton");
            ImportInfoBar.Message = LocalizationService.T("ImportFailed");

            // 语言下拉框：在处理器被抑制期间设置值。
            LanguageComboBox.Items.Clear();
            LanguageComboBox.Items.Add(LocalizationService.T("LanguageSystem"));  // 索引 0 = system
            LanguageComboBox.Items.Add(LocalizationService.T("LanguageZh"));      // 索引 1 = zh-CN
            LanguageComboBox.Items.Add(LocalizationService.T("LanguageEn"));      // 索引 2 = en-US
            LanguageComboBox.SelectedIndex = _settings.AppLanguage switch
            {
                "zh-CN" => 1,
                "en-US" => 2,
                _ => 0
            };

            ExportButton.Content = LocalizationService.T("ExportButton");
            ImportButton.Content = LocalizationService.T("ImportButton");

            _applyingChrome = false;
        }

        private void LanguageComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_applyingChrome)
            {
                return;
            }
            var code = LanguageComboBox.SelectedIndex switch
            {
                1 => "zh-CN",
                2 => "en-US",
                _ => "system"
            };
            if (code != _settings.AppLanguage)
            {
                _settings.AppLanguage = code;
                SettingsWindow.UpdateTitle();
            }
        }

        private async void ExportButton_Click(object sender, RoutedEventArgs e)
        {
            var picker = new FileSavePicker();
            WinRT.Interop.InitializeWithWindow.Initialize(picker, SettingsWindow.WindowHandle);
            picker.SuggestedStartLocation = PickerLocationId.DocumentsLibrary;
            picker.FileTypeChoices.Add("JSON", new List<string> { ".json" });
            picker.SuggestedFileName = "FancyFlyout-Settings";

            var file = await picker.PickSaveFileAsync();
            if (file is not null)
            {
                await System.IO.File.WriteAllTextAsync(file.Path, _settings.ToExportJson());
            }
        }

        private async void ImportButton_Click(object sender, RoutedEventArgs e)
        {
            var picker = new FileOpenPicker();
            WinRT.Interop.InitializeWithWindow.Initialize(picker, SettingsWindow.WindowHandle);
            picker.SuggestedStartLocation = PickerLocationId.DocumentsLibrary;
            picker.FileTypeFilter.Add(".json");

            var file = await picker.PickSingleFileAsync();
            if (file is null)
            {
                return;
            }

            try
            {
                _settings.ApplyImportedJson(await System.IO.File.ReadAllTextAsync(file.Path));
                ImportInfoBar.IsOpen = false;

                // 导入的语言立即改变窗口 chrome。
                SettingsWindow.UpdateTitle();
            }
            catch (Exception)
            {
                ImportInfoBar.IsOpen = true;
            }
        }
    }
}
