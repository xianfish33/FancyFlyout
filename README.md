# FancyFlyout

<span align="center"> ![fancyFlyout](./.assets/.images/fancyFlyout.svg) </span>

基于 WinAppSDK 的 Flyout 解决方案，现代 Windows 视觉体验。

## TL;DR

本项目受 FluentFlyout 启发，基于 WinAppSDK 的 Flyout 指示器解决方案，带来平台层UI和原生视觉体验。

<details>
<summary>有FluentFlyout，本项目是重复吗？FancyFlyout的特性一览</summary>

区别于 FluentFlyout 的 WPF + Win32API 整体模糊窗口方案，其方案存在以下限制：

- 整体给 Flyout 窗口设置系统预设模糊背景，缺失自定义圆角、背景强调色的能力。
- 整体位移窗口，缺失元素级控制能力，无动画绘制范围控制；无法做到联动亚克力背景的 Flyout 整体渐显、渐隐。

得益于 DirectComposition 能力和 WinAppSDK 特性，Flyout 元素渲染在透明可穿透窗口内，亚克力背景采用 SystemBackdropAPI 绘制，可作为独立的绘制树元素控制，不依赖 setWindowsAttribute 等 Win32 属性。

由此带来的视觉特性：

- 飞入动画支持高帧率的曲线动画，非线性渐显/渐隐作用于整个 Flyout 组件（含亚克力背景层）。
- 支持自定义亚克力强调色、圆角、飞入距离，以及动画播放区域切割。
- Flyout 大小改变或二次位移时，背景也有非线性动画（且区别于改变整个窗口大小的方案，本项目指示器的亚克力背景可规避渲染延时，因为变动的只有窗口内的XAML元素）。

[FancyFlyout1.webm](https://github.com/user-attachments/assets/43c46aa6-f4b1-4da3-9fbe-827400967640)

</details>

## 媒体指示器

媒体指示器包含 *媒体播放指示器* 和 *媒体切换指示器*。

![Flyout1](./.assets/.images/Flyout1.png)

*媒体切换指示器* 支持自动避让 *媒体播放指示器*，避让过程仍带有非线性位移动画。启用配置 *持续显示* 后，当媒体状态切换时，若内容长度改变，卡片会非线性延伸、缩放 Flyout 元素的大小而非重新播放飞入动画。

![Flyout2](./.assets/.images/Flyout2.png)

## 键盘和系统操作指示器

键盘操作指示器包含 *Insert按下指示*、*大写锁定指示*、*小键盘开关指示*、*滚动锁定开关指示*。

系统操作指示器包含 *WLAN开关指示*、*蓝牙开关指示*。
<table>
  <tr>
    <td><img src="./.assets/.images/Flyout3.png" alt="flyout3"></td>
    <td><img src="./.assets/.images/Flyout4.png" alt="flyout4"></td>
  </tr>
</table>

## 改进和反馈

项目仍处于早期阶段，如有任何建议和反馈欢迎创建issue。
