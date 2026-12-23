# FancyFlyout

<span align="center"> <svg xmlns="http://www.w3.org/2000/svg" width="256" height="256" viewBox="0 0 256 256"><metadata id="ff-state">{"nW":128,"nR":28,"nTilt":-14,"kW":120,"kR":26,"kTilt":12,"aW":172,"aR":28,"spread":18,"lift":12,"pillDist":16,"surface":"color","gradient":false,"stroke":true,"borderGradient":true,"content":true,"bar":true,"pill":true,"pillBorder":false,"palette":0,"duration":720,"stagger":70,"ease":"back"}</metadata><defs><linearGradient id="ff-gA" gradientUnits="userSpaceOnUse" x1="41" y1="99.25" x2="41" y2="196">
    <stop offset="0" stop-color="#60CDFF"/><stop offset="0.55" stop-color="#0078D4"/><stop offset="1" stop-color="#005A9E"/></linearGradient><linearGradient id="ff-gN" gradientUnits="userSpaceOnUse" x1="36" y1="34" x2="36" y2="106">
    <stop offset="0" stop-color="#B4A0FF"/><stop offset="0.55" stop-color="#8860E6"/><stop offset="1" stop-color="#5E35B1"/></linearGradient><linearGradient id="ff-gK" gradientUnits="userSpaceOnUse" x1="98" y1="42.5" x2="98" y2="110">
    <stop offset="0" stop-color="#FFD75E"/><stop offset="0.55" stop-color="#FFB900"/><stop offset="1" stop-color="#DB8A00"/></linearGradient>
    <linearGradient id="ff-gP" gradientUnits="userSpaceOnUse" x1="100" y1="212" x2="100" y2="224">
    <stop offset="0" stop-color="#6A7382"/><stop offset="0.55" stop-color="#535B69"/><stop offset="1" stop-color="#3C4350"/></linearGradient></defs><g data-anim="cardN" data-pivot="100,106" data-tilt="-14">
      <g transform="rotate(-14 100 106)">
      <rect x="36" y="34" width="128" height="72" rx="28" fill="#8860E6"/><rect x="36.63" y="34.63" width="126.75" height="70.75" rx="27.38" fill="none" stroke="url(#ff-gN)" stroke-opacity="1" stroke-width="1.25"/><g transform="translate(100 70) scale(1.1)"><g fill="none" stroke="#FFFFFF" stroke-linecap="round" stroke-linejoin="round">
    <path d="M -12 -2 L -17 14 M -12 -2 L -7 14 M -15 8 H -9" stroke-width="3.5"/>
    <path d="M 6 -14 L -3 14 M 6 -14 L 15 14 M 0.5 5 H 11.5" stroke-width="4.5"/></g></g></g></g><g data-anim="cardK" data-pivot="158,110" data-tilt="12">
      <g transform="rotate(12 158 110)">
      <rect x="98" y="42.5" width="120" height="67.5" rx="26" fill="#FFB900"/><rect x="98.63" y="43.13" width="118.75" height="66.25" rx="25.38" fill="none" stroke="url(#ff-gK)" stroke-opacity="1" stroke-width="1.25"/><g transform="translate(158 76.25) scale(1.11)"><g fill="none" stroke="#FFFFFF" stroke-linecap="round" stroke-linejoin="round">
    <rect x="-16" y="-15" width="32" height="26" rx="9.1" stroke-width="4"/>
    <path d="M -12 7 L -4 -2 L 2 4 L 8 -4 L 13 7" stroke-width="3.5"/>
    <circle cx="-6" cy="-7" r="3.2" fill="#FFFFFF" stroke="none"/></g></g></g></g><g data-anim="cardA" data-pivot="127,196" data-tilt="0">
      <g transform="rotate(0 127 196)">
      <rect x="41" y="99.25" width="172" height="96.75" rx="28" fill="#0078D4"/><rect x="41.63" y="99.88" width="170.75" height="95.5" rx="27.38" fill="none" stroke="url(#ff-gA)" stroke-opacity="1" stroke-width="1.25"/><g transform="translate(127 147.63) scale(1.16)"><path d="M -8 -6 v -6 a 8 8 0 0 1 16 0 v 6" fill="none" stroke="#FFFFFF" stroke-opacity="0.95" stroke-width="4.5" stroke-linecap="round"/>
    <rect x="-14" y="-6" width="28" height="21" rx="9.8" fill="#FFFFFF" fill-opacity="0.95"/>
    <circle cx="0" cy="4.5" r="2.8" fill="#0078D4"/><rect x="-21" y="26.63" width="42" height="6" rx="3" fill="#FFFFFF" fill-opacity="0.9"/></g></g></g><g data-anim="pill" data-pivot="128,218">
      <rect x="100" y="212" width="56" height="12" rx="6" fill="#535B69"/></g></svg> </span>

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
    <td><img src="./.assets/.images/flyout3.png" alt="flyout3"></td>
    <td><img src="./.assets/.images/flyout4.png" alt="flyout4"></td>
  </tr>
</table>

## 改进和反馈

项目仍处于早期阶段，如有任何建议和反馈欢迎创建issue。
