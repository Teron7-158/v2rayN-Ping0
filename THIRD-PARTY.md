# 上游项目与组件

应用基于 [2dust/v2rayN 7.25.6](https://github.com/2dust/v2rayN/tree/1883178b5f1e222b6c6db2782e7a3d989b7cc18f) 修改，保留原项目的 [GPL-3.0 许可证](LICENSE) 和 [原始说明](README.upstream.md)。本次修改日期为 2026-12-16，改动范围见 [构建与测试说明](Ping0/BUILD.md)。本项目独立发布，不代表上游或 Ping0。

## 随附组件

下表列出 Apple Silicon 发行包所用的主要组件。内核以原版 macOS 应用所附文件为准，均保持原样。相应项目的源码、构建脚本和许可文件可从以下链接查阅。

| 组件 | 对应源码 | 许可文件 |
| --- | --- | --- |
| Xray 26.10.10 | [XTLS/Xray-core · 701af60](https://github.com/XTLS/Xray-core/tree/701af60) | [MPL-2.0](licenses/Xray-LICENSE.txt) |
| sing-box 1.14.3 | [SagerNet/sing-box · 7054cac](https://github.com/SagerNet/sing-box/tree/7054cac5124465ffdb145870d7c01885566711b1) | [sing-box 许可与声明](licenses/sing-box-LICENSE.txt) |
| Mihomo 1.19.29 | [MetaCubeX/mihomo · e26714a](https://github.com/MetaCubeX/mihomo/tree/e26714a181ac0e2fa803453c0a8e9a9ce94e31cb) | [GPL-3.0](licenses/mihomo-LICENSE.txt) |
| GlobalHotKeys | [2dust/GlobalHotKeys · 162d401](https://github.com/2dust/GlobalHotKeys/tree/162d401dfe0140b41d1fa349b9aadb4060e739b1) | [GlobalHotKeys 许可](v2rayN/GlobalHotKeys/LICENSE) |
| Noto Sans SC | [Google Fonts](https://github.com/google/fonts/tree/main/ofl/notosanssc) | [SIL OFL 1.1](licenses/NotoSansSC-OFL.txt) |

.NET 和 Avalonia 依赖版本见 [Directory.Packages.props](v2rayN/Directory.Packages.props) 和各项目文件。运行时、图标、更新工具及地理数据的基础版本来自 [v2rayN 7.25.6 的 macOS arm64 发行包](https://github.com/2dust/v2rayN/releases/tag/7.25.6)。Ping0 服务由其运营方提供。使用该服务时须遵守其使用条件。
