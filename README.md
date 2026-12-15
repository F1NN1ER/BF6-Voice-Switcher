# BF6 Voice Switcher

> 本项目与 EA、DICE、Steam 无任何隶属关系，仅供个人学习使用。

[![BF6 Voice Switcher 演示视频](https://img.shields.io/badge/Bilibili-观看演示视频-00A1D6?logo=bilibili&logoColor=white)](https://www.bilibili.com/video/BV1SrCvzVESa/)

一个面向《战地风云6》（Steam / EA 版）的配音切换工具，用于在**中/英/日/韩等多种配音语言**之间切换，并可直接下载、删除对应的配音包。

界面基于 WPF（.NET 10），下载引擎内嵌 [DepotDownloader](https://github.com/SteamRE/DepotDownloader) ，无需单独安装命令行程序。

---

## 界面与操作流程

程序主窗口分为三个步骤。

### 第一步：选择游戏根目录

- 点击 **「选择目录…」** 手动选择，或点击 **「扫描」** 自动探测游戏目录：
  - **Steam 版**：读取各 Steam 库的 `appmanifest_*.acf`，并在库的 `common` 下查找 `bf6.exe`；
  - **EA 版**：读取注册表 `EA Games\<标题>` 的 `Install Dir` 与 `Locale`（界面语言）、卸载项的 `InstallLocation`、EA 默认安装目录 `%ProgramFiles%\EA Games`，最后浅层扫描固定盘查找 `bf6.exe`。
- 点击 **「确定」** 校验路径，校验通过后会加载：
  - 当前游戏界面语言；
  - 已安装的配音包；
  - 当前设置文件中的配音语言。


### 第二步：下载音频文件

> 下载/合并期间请先关闭游戏，并使用**拥有《战地风云6》或《战地风云：禁区冲突》的 Steam 账号**登录。

- 列表展示可下载的语言包及其 Depot ID，并标记「界面语言」「已安装配音」。
- 选中某语言后点击 **「下载配音包」**（已安装则显示「更新配音包」）。
- 首次下载会弹出 **Steam 登录窗口**，支持：
  - **扫码登录**：用 Steam 手机 App 扫描二维码；
  - **账号密码登录**：可等待 Steam 手机 App 确认，也可直接输入 5 位验证码。
- 登录状态在本次运行内复用；下载窗口可设置 **并发下载数**（1–32，默认 8）和 **使用 Lancache**。
- 文件**直接写入游戏目录**，并在游戏根目录生成 `.DepotDownloader` 增量记录，后续更新为增量下载。
- 点击 **「删除配音包」** 会把所选语言的配音目录移入回收站。若删除的是第三步当前选中的配音语言，则自动把配音语言恢复为默认（Depot `0`）。

### 第三步：修改音频配置

- 在下拉框选择目标配音语言，点击 **「确认」** 写入设置文件。
- 点击 **「恢复默认」** 立即写回默认值（Depot `0`）。
- 点击 **「清空备份」** 把整个 `bak` 备份目录移入回收站（可在回收站还原）。

修改成功后会提示备份文件夹与备份文件名；备份默认只保留最近 **3** 份。

---

## 环境要求

| 项目 | 要求 |
| --- | --- |
| 操作系统 | Windows 10 / 11（x64） |
| 运行时 | [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0)（自行构建时需要 .NET 10 SDK 或更新版本） |
| 账号 | 下载/更新配音包需要拥有该游戏的 Steam 账号 |
| 网络 | 构建时需访问 NuGet；下载时需能连接 Steam CDN |

---

## 配音语言与 Depot 对照表

### 可用配音包

| 语言 | Depot ID | 配音目录 |
| --- | --- | --- |
| 英语 | 3028321 | `voen` |
| 法语 | 3028322 | `vofr` |
| 德语 | 3028323 | `vode` |
| 西班牙语（西班牙） | 3028324 | `voes` |
| 西班牙语（拉丁美洲） | 3028325 | `vomx` |
| 意大利语 | 3028326 | `voit` |
| 日语 | 3028327 | `voja` |
| 波兰语 | 3028328 | `vopl` |
| 简体中文 | 3028329 | `vocn` |
| 韩语 | 3028331 | `voko` |
| 葡萄牙语（巴西） | 3028332 | `vobr` |
| 阿拉伯语 | 3028333 | 借用英语配音 |
| 繁体中文 | 3028334 | 借用英语配音 |

### 设置文件`GstAudio.AudioLanguage` 取值

| 语言 | 代码 | 写入值 |
| --- | --- | --- |
| 默认 | Default | `0` |
| 英语 | EN | `5861806` |
| 法语 | FR | `5861905` |
| 意大利语 | IT | `5862200` |
| 德语 | DE | `5861956` |
| 西班牙语（西班牙） | ES | `5861811` |
| 波兰语 | PL | `5862617` |
| 日语 | JP | `5862303` |
| 葡萄牙语（巴西） | BR | `5862037` |
| 简体中文 | SC | `5862645` |
| 西班牙语（拉美） | MX | `5862064` |
| 韩语 | KR | `5862396` |

---

## 设置文件与数据位置

《战地风云6》的设置文件（纯文本 `key value` 行），两种平台布局不同：

- **Steam 版**：位于平台子目录 `文档\Battlefield 6\settings\steam\`
  ```
  PROFSAVE_profile          # 单人
  PROFSAVEbf6mp_profile     # 多人
  ```
- **EA 版**：`PROFSAVE_profile` / `PROFSAVEbf6mp_profile` **直接放在 `文档\Battlefield 6\settings\` 根下**（没有 `steam/ea/origin` 子目录）。

程序会依次尝试「我的文档」、`%USERPROFILE%\Documents`、`OneDrive\Documents` 下的路径，并**优先选用实际存在 `PROFSAVE*_profile` 文件的目录**，以自动区分 Steam（`settings\steam`）与 EA（`settings`）两种布局。

本工具只会修改其中的一行：

```
GstAudio.AudioLanguage <DepotId>
```

### 备份机制

- 每次修改前，把原文件复制到 `设置目录\bak\yyyyMMdd_HHmmss\`。
- 写入后**读回校验**文件长度与目标值，任一不符即用备份自动回滚。
- 默认仅保留最近 **3** 份备份；「清空备份」会把整个 `bak` 移入回收站。

### 日志

- 未识别到游戏目录时，日志暂存在 `%LOCALAPPDATA%\BF6 VoiceSwitcher\logs\app-yyyyMMdd.log`。
- 程序启动时会把最开始的默认日志目录写入 `%TEMP%\BF6VoiceSwitcher\initial-log-dir.txt`，便于排障定位。
- 在第一步点击「确定」正确识别游戏目录后，日志目录切换为 `游戏根目录\BF6VoiceSwitcher\logs`，并把 AppData 中的旧日志迁移过去（同名当天日志合并）。
- 若游戏目录不可写（如安装在 `Program Files` 且无权限），会自动回退到 AppData 目录，不影响主流程。
- 仅保留最近 **7** 天日志，超过会在启动时自动删除。

---

## 常见问题

**Q：点「确定」提示“路径错误”？**
请确认选择的是**游戏根目录**（该目录下应有 `bf6.exe`），而不是 `Data` 或 `steamapps` 等子目录。

**Q：我是 EA 平台下载的《战地风云6》，能用吗？**
- **「下载/更新配音包」与本地安装平台无关**：配音包是 Steam Depot 内容，只要用**拥有《战地风云6》或《战地风云：禁区冲突》的 Steam 账号**登录即可下载/更新（EA 版同样适用）；
- EA 版也可正常识别已安装配音，并修改 `GstAudio.AudioLanguage`（前提是对应配音文件已存在）。

**Q：修改配音语言时提示无法写入设置目录？**
通常是权限或受控文件夹访问导致。可尝试**右键以管理员身份运行**，或检查 Windows 安全中心／OneDrive 是否锁定了该目录。

**Q：提示“未找到设置文件（PROFSAVE_profile / PROFSAVEbf6mp_profile）”？**
先启动一次游戏生成设置文件，确认设置目录路径正确后再试。

**Q：下载时要求登录，登录失败怎么办？**
需使用**拥有《战地风云6》的 Steam 账号**。扫码登录失败可改用账号密码登录；启用 Steam 令牌的账号可输入 5 位验证码或在手机 App 上确认登录。

**Q：取消下载后再次下载要重新登录？**
不需要。取消只中止本次下载，登录状态会保留，直接再次下载即可。

**Q：为什么不能删除某些配音包？**
- 当前**界面语言**对应的配音包被保护，需先在 Steam 中切换界面语言；
- 繁体中文、阿拉伯语**借用英文配音包**，因此在这两种界面语言下英文配音包不可删除；
- 阿拉伯语、繁体中文没有独立配音包，本身也不提供单独删除。

**Q：改完语言进游戏没变化？**
请先确认对应配音包已安装，然后**完全退出并重启游戏**；若游戏启用了云存档，注意云同步可能覆盖本地设置文件。

---

## 第三方组件

| 组件 | 用途 | 许可 |
| --- | --- | --- |
| [DepotDownloader](https://github.com/SteamRE/DepotDownloader)（v3.4.0，内嵌源码） | Steam Depot 下载引擎 | **GPL-2.0** |
| [SteamKit2](https://github.com/SteamRE/SteamKit) | Steam 网络协议 | LGPL-2.1 |
| [protobuf-net](https://github.com/protobuf-net/protobuf-net) | 协议序列化 | Apache-2.0 |
| [QRCoder](https://github.com/codebude/QRCoder) | 二维码生成 | MIT |

> 第三方组件的许可以其各自仓库的最新声明为准。

`DepotDownloaderCore` 目录内附有原始 `LICENSE` 与 `README.txt`（含本地修改说明）。**再分发本程序时，请保留该许可证，并按 GPL-2.0 要求提供包含修改的对应源码。**

---

## 许可证

本项目以 **GNU General Public License v2.0（GPL-2.0）** 发布，完整许可证文本见根目录 [LICENSE](LICENSE)。

你可以自由使用、修改和分发本程序，但再分发时须遵守 GPL-2.0：提供完整的对应源码、保留版权与许可声明，并以相同许可证分发衍生作品。

---

## 免责声明

- 本工具仅修改本机游戏设置文件并下载你账号**已拥有**的内容，不提供、不破解、不分发任何游戏资源。
- 使用前请自行备份重要数据；请遵守《战地风云6》的用户协议及所在地区法律法规。
- 因使用本工具造成的任何损失，作者不承担责任。
