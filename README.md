# NetDesk · 网络观测台

NetDesk 是一个 Windows 桌面网络诊断工具，主要用来回答「刚才掉线时，我的电脑、网关和目标服务分别发生了什么？」。在校园网、游戏或会议前打开程序，故障发生时打一个时间标记，恢复后即可把当时的探测结果与 Windows 无线事件放在同一条时间线上查看。

[下载 Windows 版](https://github.com/gugubirdwdnmd/netdesk/releases/latest) · [查看源代码](https://github.com/gugubirdwdnmd/netdesk) · [反馈问题](https://github.com/gugubirdwdnmd/netdesk/issues)

## 第一次使用

1. 在 Releases 的 Assets 中下载 `NetDesk-v0.1.0-windows.exe`，双击启动。本版使用 Windows Forms 和 .NET Framework；最低兼容的 Windows / Framework 版本尚未系统测试。
2. 可在「设置掉线对照目标」里填写一至两个平时应能访问的服务域名或 HTTP(S) 地址，空格分隔。支持显式端口。留空运行会清除本次的目标设置。
3. 保持程序运行。出现异常时点「刚才断了」，或在主窗口按 F8。窗口标题会提示 Ctrl+Alt+F10 是否成功注册。
4. 约 30 秒后点「回看掉线」。查找自己的标记，比较前后各 30 秒内网关、目标端口和无线连接的记录。
5. 需要分享时点「导出报告」，先检查预览，再保存文本。Release 同时提供 SHA-256 校验文件，可用 PowerShell 的 `Get-FileHash .\NetDesk-v0.1.0-windows.exe` 对照下载内容。

## 怎样读一次回放

程序约每 5 秒安排一轮采样，上一轮尚未结束时会跳过本轮。它检查在线接口的 IPv4 网关是否响应 ICMP，并尝试连接所选目标的 TCP 端口；无线关联发生变化时记录 SSID 和 BSSID。回放再读取标记附近的 Windows WLAN 事件。最近七个自然日内最多展开最近 12 个标记，末尾附最近 60 条记录。

| 看到的现象 | 可以得到的线索 |
| --- | --- |
| Windows 在标记附近记录无线断开 | 优先看无线关联变化，以及故障后是否重新连接。 |
| 网关有响应，一个目标端口失败，另一个成功 | 失败范围可能与特定服务或路径有关；对照目标是否平时就允许 TCP 连接。 |
| 只有标记，没有目标 TCP 记录 | 检查是否提前配置了服务目标，以及故障前程序是否在运行。 |
| 游戏掉线，但 TCP 对照正常 | 短暂中断可能落在采样间隙，游戏使用的 UDP 流量也不在主动探测范围内。 |

「校园网断线」和「游戏掉线」入口可同时打场景标记、查看附近记录，并取得当前代理状态。**需要保留现场的即时报告时，请当场导出**；后续回放读取的是已写入的标记和周期样本。建议一次只开一个实例，当前多个实例会共用事件目录。

## 辅助工具

| 入口 | 用法 |
| --- | --- |
| 谁在联网 | 查看进程、PID、本地和远端 TCP 地址、监听状态；支持暂停、筛选、分组和双击查看程序详情。 |
| 网站打不开 / DNS 工作台 | 分层检查域名解析、TCP、IPv4/IPv6 直连与系统请求路径；DNS 可选指定服务器与系统解析器并排比较。 |
| 网络配置快照 / 与基线对比 | 正常时先保存配置；故障时查看地址、网关、DNS、路由和代理等差异。再次保存会更新基线。 |
| 代理检查 | 核对用户手动代理开关、自动配置脚本地址和本机回环代理的监听情况。 |
| 文件哈希与签名 | 输入发布方的 SHA-256 或单行 sha256sum 记录，再拖入文件，核对摘要、文件名和 Windows 签名状态。 |
| 链接拆解 / 二维码图片检查 | 离线查看网址的注册域、完整主机名和路径；Wi-Fi 配置二维码显示网络名和加密类型，隐藏密码。 |
| 通信实验 | 使用 IPv4 子网与 VLSM 规划、文本与编码转换、离线 pcap/pcapng 预览；抓包预览最多显示 2,000 个包。 |

## 从源码构建

在 Windows 上下载源码 ZIP 并解压，或克隆仓库，然后在仓库根目录运行：

```powershell
.\build.cmd
.\NetDesk.exe
```

脚本查找系统 .NET Framework 的 csc.exe，优先使用 Framework64，找不到时回退到 Framework。编译输出是根目录的 `NetDesk.exe`；Release 下载件按版本命名。构建引用 `vendor/zxing.dll`，同时把 `checks.ps1`、公共后缀数据和 ZXing DLL 以 `checks.ps1`、`suffixes`、`zxing.dll` 三个资源名嵌入 EXE。

| 源码位置 | 适合从这里了解 |
| --- | --- |
| Desk.cs | 程序入口、定时采样、用户标记和工具分发 |
| ServiceProbe.cs / WirelessAssociation.cs | 网关与服务探测、Windows 无线关联读取 |
| EventJournal.cs | 日志保留、时间窗口和回放观察 |
| ConnectionWatch.cs | Windows TCP 表、进程关联、列表增量刷新和滚动位置保持 |
| checks.ps1 | 网站、DNS、代理和网络配置检查 |
| tests/Verify-IPv6.ps1 | 针对已构建 EXE 的 IPv6 回环集成检查 |

## 数据、验证与限制

- 事件文件位于 `%LOCALAPPDATA%\NetDesk\events`，配置基线位于 `%LOCALAPPDATA%\NetDesk\baseline.txt`。发布截图、样例或 Issue 前，请检查 SSID、BSSID、地址、代理、路径和程序备注。配置的目标会收到 TCP 探测，网站体检和 DNS 查询也会产生网络请求。
- 已在 Windows 上验证代表流程，包括场景打点与回放、配置对比、文件拖放核验，以及约 150 条连接下刷新后的滚动位置。真实校园网或游戏掉线尚未复现。
- 测试机此前的 IPv6 回环被 Windows 以 10013 拒绝；全局快捷键已观察到注册成功，真实跨窗口按键待确认。
- 后续计划包含 SDK-style net48 工程、自动化测试、即时证据持久化和多实例日志隔离。当前发布版本使用 build.cmd。

## 第三方组件与许可

二维码使用 ZXing，随附许可见 [LICENSE-ZXing.txt](vendor/LICENSE-ZXing.txt)。公共后缀名单的来源和 MPL 2.0 声明见[数据文件开头](vendor/public_suffix_list.dat)。NetDesk 自身的开源许可证尚待作者选定。
