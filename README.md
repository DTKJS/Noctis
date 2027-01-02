<div align="center">

<img src="docs/assets/hero_banner.png" alt="Noctis — Minimalist Dark Desktop Translator for Windows" width="100%" />

<br />

[![Release](https://img.shields.io/github/v/release/DTKJS/Noctis?style=for-the-badge&color=8AB4F8&labelColor=18191B)](https://github.com/DTKJS/Noctis/releases/latest)
[![Platform](https://img.shields.io/badge/Windows-10%20%2F%2011-7FCFB6?style=for-the-badge&logo=windows&logoColor=white&labelColor=18191B)](https://github.com/DTKJS/Noctis/releases/latest)
[![DotNet](https://img.shields.io/badge/.NET-10.0%20WPF-C58AF9?style=for-the-badge&logo=dotnet&logoColor=white&labelColor=18191B)](https://dotnet.microsoft.com/)
[![Privacy](https://img.shields.io/badge/Privacy-Zero%20Telemetry%20%C2%B7%20DPAPI-81C995?style=for-the-badge&labelColor=18191B)](#隐私与安全架构)
[![License](https://img.shields.io/badge/License-PolyForm%20Noncommercial%201.0-FDD663?style=for-the-badge&labelColor=18191B)](LICENSE)

<p align="center">
  <strong>一款专为科研与外文阅读打造的 Windows 暗黑桌面翻译器</strong><br />
  PDF 断行连字自动修复 · 中英独立正文字体 · 本地离线 0.08s 极速翻译 · 专业名词动态术语库 · 逐句高亮朗读
</p>

<p align="center">
  <a href="https://github.com/DTKJS/Noctis/releases/latest"><strong>⬇️ 下载最新安装包 (v1.2.2)</strong></a>
  &nbsp;·&nbsp;
  <a href="docs/SETUP_GUIDE.md"><strong>📘 保姆级配置与 API 注册指南</strong></a>
  &nbsp;·&nbsp;
  <a href="#纯本地免-api-vs-可选云端-api-一览">⚡ 本地 vs 云端一览</a>
  &nbsp;·&nbsp;
  <a href="#快捷键">⌨️ 快捷键</a>
  &nbsp;·&nbsp;
  <a href="#常见问题">❓ FAQ</a>
</p>

</div>

---

## 纯本地免 API vs 可选云端 API 一览

> [!TIP]
> **不注册任何云端 API 也能完整离线使用！** Noctis 将「纯本地免注册能力」与「可选云端 API 能力」清晰解耦，你可以按硬件条件与隐私需求自由组合。

| 使用模式 | 包含功能 | 是否需要注册 API | 离线 / 隐私特性 | 配置说明 |
| :--- | :--- | :---: | :--- | :--- |
| **🟢 纯本地运行** | **本地翻译**：Ollama（推荐腾讯混元 7B / TranslateGemma 等） | **免 API** | 100% 纯离线 · 数据零出境 · 退出释放显存 | [Ollama 非 C 盘安装指南](docs/SETUP_GUIDE.md#五本地纯离线-ollama-翻译模型零联网--随开随启) |
| **🟢 纯本地运行** | **本地朗读**：纯 CPU 离线 MeloTTS & Windows 系统语音 | **免 API** | 纯 CPU 推理 · 0 显存占用 · 纯内存播放不写盘 | [MeloTTS 离线朗读指南](docs/SETUP_GUIDE.md#六本地纯-cpu-离线朗读-melotts0-显存占用) |
| **🟢 纯本地运行** | **核心体验**：PDF 断行/连字清洗、中英独立字体、本地术语库、隐私锁、快捷键、自动朗读与跳过括号 | **免 API** | 开箱即用 · 零遥测 | 安装即生效 |
| **🔵 可选云端** | **Azure Translator 官方无痕** | 需自配免费 API | 微软 No-Trace 无留存 · **F0 免费层 200 万字/月** | [Azure 翻译免费注册教程](docs/SETUP_GUIDE.md#二azure-translator-官方无痕推荐--免费-200-万字月) |
| **🔵 可选云端** | **Azure Speech 晓晓神经语音** | 需自配免费 API | 真人级中英混读 · **F0 免费层 50 万字/月** · 不写盘 | [晓晓语音免费注册教程](docs/SETUP_GUIDE.md#三azure-speech-神经语音晓晓免费-50-万字月) |
| **🔵 可选云端** | **腾讯云 TMT / DeepSeek / 任意 OpenAI 兼容大模型** | 需自配 API | 官方直连 · 密钥经 Windows DPAPI 系统级加密 | [腾讯云 & 大模型配置教程](docs/SETUP_GUIDE.md#四腾讯云机器翻译-tmt免费-500-万字月) |
| **🟣 双轨可选** | **AI 一键「提术语」自动入库** | **免 API（本地）或自配 API** | 可直接调用本地 Ollama，也可接 DeepSeek 等云端模型 | [AI 术语提取配置](docs/SETUP_GUIDE.md#七自定义大模型领域术语库与-ai-自动整理入库) |

---

## 界面预览与核心特性

<p align="center">
  <img src="docs/assets/preview_workspace.png" alt="Noctis 双形态工作台、PDF 断行修复与中英独立字体预览" width="100%" />
</p>

### 1. 极简暗黑美学与双形态窗口
- **无边框深炭黑界面**：采用 `#131314` 深炭黑画布与极简无框流式阅读布局，支持暗黑 / 浅色主题切换。
- **完整对照栏 + `Alt + M` 极简迷你条**：一键在侧边常驻对照栏与超紧凑悬浮迷你条之间切换，阅读 PDF 不遮挡正文。
- **顺手窗口控制**：支持**四边八向自由拖拽缩放**、屏幕左/右侧贴边吸附、置顶常驻与关闭隐藏到系统托盘。
- **中英正文独立字体**：正文支持分别选用 Windows 本机任意中文字体与英文字体，而顶栏、按钮、设置面板等所有 UI 控件严格锁定系统原生清晰字体，长时间阅读不累眼。

### 2. 学术 PDF 划词秒译与断行清洗
- **多种高效取词**：支持鼠标划词即译、剪贴板自动监听、以及不破坏原剪贴板的全局热键 `Alt + Q`。
- **内置 PDF 学术断行修复**：自动拼接跨行连字符（如 `surro-\ngate → surrogate`）、还原 `ﬁ / ﬂ` 等 PDF 特殊连字并消除多余硬回车；点击 `PDF 已优化` 徽章可随时对比原始文本。

---

<p align="center">
  <img src="docs/assets/preview_privacy_glossary.png" alt="Noctis 5 分组设置中心、隐私保护锁、专业名词术语库与双轨朗读预览" width="100%" />
</p>

### 3. 未发表论文隐私保护锁 & 多引擎协同
- **一键隐私锁**：开启后从底层强制拦截 B 站 / Bing / Google 等公共免费网页接口，仅放行本地 Ollama、官方无痕 API 或用户自定义端点，安心翻译未发表论文与涉密手稿。
- **本地 Ollama 按需托管**：无需设置 Ollama 开机自启——打开 Noctis 时自动无黑框静默拉起 `ollama serve`，彻底退出时自动清理自身拉起的进程树并释放显存（完整继承 `OLLAMA_MODELS` 自定义磁盘路径）。
- **多云端无缝切换**：同时支持 **Azure Translator（官方 No-Trace 无痕）**、**腾讯云 TMT** 以及 **DeepSeek / OpenAI / Gemini 等任意 OpenAI 兼容流式大模型**。

### 4. 专业名词动态术语库 + AI 一键「提术语」
- **按句自动动态干预**：采用词边界保护的最长匹配算法，按句实时命中专业名词，自动注入本地/云端大模型 Prompt 以及 **Azure 原生 `<mstrans:dictionary>` 动态词典**，彻底告别 `ground truth → 地面真相`、`state-of-the-art → 艺术状态` 等机翻惨案。
- **AI 一键提取并重译**：遇到陌生专业名词，点击主界面 **`提术语`** 按钮，即可调用本地 Ollama 或自配大模型 API 自动提炼中英对照词条、写入本地词库并立刻触发整段重译。
- **灵活管理**：支持学科领域锚定、预置词库一键导入、自定义增删改查与批量导入。

### 5. 高品质双轨朗读（逐句高亮 · 自动跳过括号 · 零写盘）
- **译完自动朗读**：主界面内置 **`自读`** 一键开关（与设置同步），开启后每次翻译完成自动开始朗读；随时按 `Alt + S`（可自定义）启停。
- **逐句高亮跟随 + 平滑滚动**：精确映射原文字符区间，随真实音频播放进度逐句高亮当前朗读内容并平滑滚动视野。
- **智能跳过括号与文献编号**：朗读时自动跳过成对的 `()`、`（）`、`[]`、`【】`（如 `(ABC)`、`[12-15]`），听论文更流畅，同时屏幕正文完整保留不删字。
- **纯内存流式播放**：无论是 **Azure 晓晓神经语音** 还是 **纯 CPU 离线 MeloTTS**，音频均在内存中实时解码播放，**绝不在 C 盘生成任何临时音频文件**。

---

## 引擎能力对比

### 翻译引擎

| 引擎 | 运行方式 | 是否需 API | 隐私保护 | 动态术语干预 | 适用场景 |
| :--- | :---: | :---: | :---: | :---: | :--- |
| **本地 Ollama（混元 7B / TranslateGemma 等）** | 纯本地 GPU/CPU | **免 API** | **100% 离线零出境** | ✅ 提示词注入 | 未发表论文主力（~0.08s 极速出词） |
| **Azure Translator 官方无痕** | 官方云端 | 需自配（月免 200 万字） | **官方 No-Trace 无痕** | ✅ 原生动态词典 | 无独显设备的未发表论文主力 |
| **DeepSeek / OpenAI 兼容大模型** | 云端 / 自建 | 需自配 | 开发者协议直连 | ✅ 提示词注入 | 长难句精翻、学术润色 |
| **腾讯云机器翻译 TMT** | 官方云端 | 需自配（有免费额度） | 官方签名直连 | — | 国内低延迟常规翻译 |
| **内置公共引擎（B 站 / Bing / Google）** | 公共接口 | 免 API | 公共通道（隐私锁会拦截） | — | 仅适合阅读已公开发表文献 |

### 语音朗读引擎

| 语音引擎 | 运行方式 | 是否需 API | 显存占用 | 磁盘写入 | 特点 |
| :--- | :---: | :---: | :---: | :---: | :--- |
| **MeloTTS（sherpa-onnx）** | 纯本地 CPU 离线 | **免 API** | **0 显存** | **0 临时文件** | 断网可用，中英混读顺口，不抢大模型显存 |
| **Azure 晓晓神经语音** | 官方云端 | 需自配（月免 50 万字） | 0 显存 | **0 临时文件** | 真人级情感与中英混读（晓晓/晓辰/云希） |
| **Windows 系统语音** | 纯本地离线 | **免 API** | 0 显存 | **0 临时文件** | 零下载体积，系统原生兜底 |

---

## 下载与快速开始

### 1. 安装 Noctis
1. 前往 [**GitHub Releases**](https://github.com/DTKJS/Noctis/releases/latest) 下载最新独立安装包（`Noctis-Setup-1.2.2.exe`，约 `56 MB`）。
2. 双击安装（已内置完整 `.NET 10` 运行时，**无需管理员权限**，支持自由选择安装到 D/E 盘）。

### 2. 配置引擎（按需 1–3 分钟完成）
- **完全离线使用**：安装 Ollama 并拉取模型（如 `tencent/HY-MT1.5-7B` 或 `translategemma`），在 **设置 → 翻译引擎** 启用本地模型并开启「隐私锁」即可。
- **使用免费云端额度 / 晓晓语音**：请阅读保姆级图文教程 👉 [**配置与 API 注册指南 (`docs/SETUP_GUIDE.md`)**](docs/SETUP_GUIDE.md)，手把手带你配置：
  - Azure 学生免费认证（免信用卡）与 Translator / 晓晓 Speech 密钥申请；
  - 腾讯云 TMT 密钥与地域填写；
  - Ollama 非 C 盘安装与显存管理；
  - MeloTTS 纯 CPU 离线语音模型部署。

---

## 快捷键

| 快捷键 | 功能说明 | 可自定义 |
| :--- | :--- | :---: |
| `Alt + Q` | 全局划词翻译（自动保护当前剪贴板内容） | — |
| `Alt + M` | 在「完整对照栏」与「极简悬浮迷你条」之间切换 | — |
| `Alt + S` | 全局朗读 / 停止朗读当前译文 | ✅ 设置中可改 |
| `Enter` | 翻译输入框中的文本（`Shift + Enter` 换行） | — |
| `Ctrl + Shift + C` | 一键复制当前译文 | — |

---

## 隐私与安全架构

> [!IMPORTANT]
> Noctis 最初就是为了安全翻译**未发表的学术论文手稿**而设计的，每一条数据链路都遵循最小暴露原则。

- **零遥测、零中转**：软件无任何埋点、统计或第三方中转服务器，所有请求仅直连本机 `127.0.0.1` 或用户明确配置的官方服务地址。
- **Windows DPAPI 本机账户级加密**：所有云端 API 密钥在落盘至 `%APPDATA%\Noctis\settings.json` 前均经 Windows `CryptProtectData`（CurrentUser 作用域）加密；即使配置文件被拷走，在其他电脑或账户下也无法解密。
- **打包零残留隔离**：安装包严格隔离运行期用户数据，绝不携带任何开发者个人密钥或本地配置。
- **纯内存流式音频**：所有 TTS 音频直接通过内存缓冲区传入 Web Audio API 播放，不在系统盘残留临时音频文件。

---

## 项目结构与从源码构建

### 目录结构

```text
Noctis/
├── src/
│   ├── Noctis/                  # WPF + WebView2 桌面宿主、全局热键、Ollama/MeloTTS 本地服务
│   │   ├── Services/            # GlobalCaptureService · OllamaService · LocalTtsService · TrayService
│   │   └── wwwroot/             # 极简深色 Web UI (index.html / styles.css / app.js)
│   └── Noctis.Core/             # 纯 .NET 10 核心库（翻译引擎、DPAPI、PDF 清洗、术语引擎、TTS 分句）
│       ├── Security/            # SecretProtector (Windows DPAPI)
│       ├── Speech/              # AzureSpeechEngine (SSML 24kHz MP3 流式合成)
│       ├── Terminology/         # GlossaryEngine · AiTerminologyService
│       ├── Text/                # PdfTextCleaner · TtsTextSplitter (精确偏移 & 跳过括号)
│       └── Translation/         # Ollama/OpenAI · Azure · Tencent TMT · 公共兜底引擎
├── tests/
│   └── Noctis.Core.Tests/       # 核心单元测试套件（PDF 清洗、术语边界匹配、括号跳过与偏移映射）
├── installer/                   # Inno Setup 安装包脚本
└── docs/
    ├── SETUP_GUIDE.md           # 保姆级 API 注册与离线部署教程
    └── assets/                  # README 展示图素材
```

### 从源码编译与测试

环境要求：Windows 10/11 + [.NET 10 SDK](https://dotnet.microsoft.com/) + WebView2 Runtime（Win11 默认自带）。

```powershell
# 1. 运行核心单元测试
dotnet run --project tests/Noctis.Core.Tests/Noctis.Core.Tests.csproj

# 2. 启动桌面应用
dotnet run --project src/Noctis/Noctis.csproj
```

---

## 常见问题

<details>
<summary><strong>Q1：为什么安装包里没有内置 Ollama 或 MeloTTS 模型？</strong></summary>

本地大模型（约 4–8 GB）与离线语音模型体积较大，且许多同学希望把模型放在 D/E 盘以节省 C 盘空间。将核心客户端保持在约 56 MB 并按需联动本地 Ollama / 自定义路径 MeloTTS，既轻量又绝不悄悄占用 C 盘。详细非 C 盘配置见 [SETUP_GUIDE.md](docs/SETUP_GUIDE.md)。

</details>

<details>
<summary><strong>Q2：没有独立显卡，或者不想折腾本地模型，怎么用最省心？</strong></summary>

推荐直接使用 **Azure Translator 官方无痕（F0 免费层 200 万字符/月）** + **Azure 晓晓语音（F0 免费层 50 万字符/月）**，在校学生可通过教育邮箱免费认证 Azure for Students（免信用卡），日常读论文几乎用不完，且享受微软官方 No-Trace 无留存协议。

</details>

<details>
<summary><strong>Q3：支持我自己的学科（如计算机、材料、机械、生物医学）专业名词吗？</strong></summary>

完全支持！在 **设置 → 领域术语** 中可以自由选择学科锚定或输入自定义领域说明，支持手动维护与批量导入任意学科的术语对照表；阅读论文遇到新词时，直接点击主界面的 **`提术语`** 按钮，AI 就能自动帮你整理入库并重译。

</details>

<details>
<summary><strong>Q4：朗读功能会产生很多缓存占满 C 盘吗？</strong></summary>

不会。无论选择 Azure 晓晓语音还是本地离线 MeloTTS，音频全部在内存中完成流式合成与播放，播放结束即刻释放，**全程零磁盘写入**。

</details>

---

## License

本项目采用 [**PolyForm Noncommercial License 1.0.0**](LICENSE) 开源协议：

- ✅ **允许**：个人学习、学术科研、高校教学及一切非商业用途的免费使用、修改与分发。
- ❌ **禁止**：未经作者书面授权用于任何商业用途（包括但不限于商业转售、付费打包分发或集成到商业软件中）。

```text
Required Notice: Copyright (c) 2026 DTKJS (https://github.com/DTKJS/Noctis)
```

---

## 致谢

特别致谢 **Gemini Neon** 与 **Google Antigravity** 在本项目架构设计、功能开发与文档完善过程中的协助开发。

<div align="center">
  <sub>如果 Noctis 帮你的论文阅读变得更顺畅，欢迎点一颗 ⭐ <strong>Star</strong> 支持！</sub>
</div>
