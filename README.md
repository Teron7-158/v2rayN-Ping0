# v2rayN Ping0

在节点列表里，一次查看真连接延迟和出口 IP 信息。基于 [v2rayN 7.25.6](https://github.com/2dust/v2rayN/releases/tag/7.25.6) 的非官方定制版，适用于 **macOS 14 及以上版本的 Apple 芯片 Mac**。

[下载 macOS arm64 版本](https://github.com/Teron7-158/v2rayN-Ping0/releases/latest) · [使用说明](Ping0/README.zh-Hans.md) · [构建与测试](Ping0/BUILD.md) · [上游与许可](THIRD-PARTY.md)

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="Ping0/images/profiles-dark.png">
  <img alt="节点列表中的 IP 位置、IP 类型、风控值和共享人数" src="Ping0/images/profiles.png">
</picture>

*截图使用本地示例数据。实际结果由 Ping0 返回。*

## 使用

1. 从 [Releases](https://github.com/Teron7-158/v2rayN-Ping0/releases/latest) 下载文件名以 `macOS-arm64.zip` 结尾的安装包，解压后把 **v2rayN Ping0.app** 拖到“应用程序”。
2. 从菜单栏完全退出原版 v2rayN，再打开定制版。两版共用节点、订阅和代理设置，请一次只运行一个版本。建议先备份已有配置。
3. 选择分组或筛选节点，点击闪电按钮 **一键测试真连接延迟**。程序会通过每个成功连接的节点查询 [Ping0](https://ping0.cc/)，无需切换当前活动节点。

“延迟”右侧仅显示 **IP 位置、IP 类型、风控值、共享人数**。点击表头可以排序，悬停可查看完整位置和出口 IP。共享人数是估算区间。网站没有提供的字段显示为“—”。若提示“需要验证”，可单独选中相应节点，右键重测并在弹窗内完成验证。

## 查询超时

在 **设置 → 参数设置 → v2rayN 设置** 下找到 **Ping0 查询超时（秒）**。默认 **90 秒**，支持 1 到 3600 秒的整数，点击“确定”后下次测试生效。每个节点单独计时，包含定位、网页加载和验证。排队和真连接测试时间另计。按 Esc 或点击“取消”可停止查询并保留已完成的结果。

<details>
<summary>查看设置界面</summary>

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="Ping0/images/settings-dark.png">
  <img alt="v2rayN 设置中的 Ping0 查询超时，默认值为 90 秒" src="Ping0/images/settings.png">
</picture>

</details>

## 数据与分发

- 真连接成功后，Ping0 会看到该节点的出口 IP。网页可能加载第三方资源。定制功能不向 Ping0 发送订阅链接、节点密码或账号。四列结果仅在本次运行期间保留。
- 发行包已在本机签名，未经 Apple 开发者公证。macOS 可能提示无法验证开发者。可核对发行页的 SHA-256，或按[构建说明](Ping0/BUILD.md)自行编译。
- 定制功能只在 macOS Apple Silicon 版本上测试。使用官方更新包会覆盖定制功能。

本项目沿用 [GPL-3.0](LICENSE)，感谢 [2dust/v2rayN](https://github.com/2dust/v2rayN) 和[各组件维护者](THIRD-PARTY.md)。本项目与 v2rayN 官方及 Ping0 均无隶属关系。
