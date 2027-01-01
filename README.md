# Noctis

一款面向 Windows 10/11 的极简暗黑桌面翻译器（.NET 10 + WPF + WebView2），采用 Antigravity 风格设计，专为外文阅读与论文翻译打造。

## 特性

- **双形态切换（`Alt + M`）**：侧边常驻对照栏 / 极简悬浮迷你条，支持置顶、贴边吸附与四边自由缩放。
- **高效取词**：支持划词即译、剪贴板监听、全局热键 `Alt + Q`（保护原剪贴板），内置 PDF 断行、连字符与连字（`ﬁ`/`ﬂ`）自动修复。
- **中英独立正文字体**：界面保持系统原生字体，正文支持分别选用本机任意中文字体与英文字体，并支持暗黑 / 浅色主题。
- **多引擎与隐私保护**：支持 **Azure Translator（官方 No-Trace 无痕）**、**腾讯云 TMT**、OpenAI 兼容流式大模型、**本地 Ollama 离线模型**（随软件自动静默启停，适配 `TranslateGemma` 等翻译模型）及内置免费引擎；API Key 采用 Windows DPAPI 本机加密存储，提供「未发表论文隐私保护锁」，零遥测、零中转。
- **学科领域与动态术语库**：支持学科领域锚定、内置暖通（HVAC）/ 工程预置词库与自定义批量导入，按句自动命中并注入大模型提示词与 **Azure 原生动态词典**；支持接入 OpenAI 兼容 AI 接口自动提取专业术语并写入词库。
- **高品质朗读（纯内存播放不写盘）**：支持 **Azure Speech 官方神经语音（晓晓多语言 / 新闻播报等，免费 F0 每月 50 万字）**、**MeloTTS 本地纯 CPU 离线语音（0 显存占用）** 与系统离线语音兜底，支持逐句高亮跟随与平滑滚动、自动跳过括号引用/缩写、语速调节与自定义全局朗读快捷键。
- **左侧分组设置栏**：外观字体、翻译引擎、领域术语、朗读语音、快捷键五大分类清晰归档，自适应宽窄窗口。

## 下载安装

前往 [Releases](https://github.com/DTKJS/Noctis/releases/latest) 下载最新版安装包（`Noctis-Setup-1.2.1.exe`）直接安装（已内置 `.NET 10` 运行时，无需管理员权限）。

> 如需启用 **MeloTTS 本地 AI 朗读**，可从 [sherpa-onnx tts-models](https://github.com/k2-fsa/sherpa-onnx/releases/tag/tts-models) 下载 `vits-melo-tts-zh_en.tar.bz2` 解压到任意磁盘目录，并在 Noctis 设置中指定路径（未安装时自动使用系统自带离线语音）。

## 快捷键

| 快捷键 | 功能 |
| :--- | :--- |
| `Alt + Q` | 全局划词翻译 |
| `Alt + S` | 全局朗读 / 停止译文（支持在设置中自定义） |
| `Alt + M` | 切换对照栏 / 极简迷你条 |
| `Enter` | 翻译输入框内容（`Shift + Enter` 换行） |
| `Ctrl + Shift + C` | 复制当前译文 |

## 从源码构建

需要 Windows 10/11 + [.NET 10 SDK](https://dotnet.microsoft.com/)：

```powershell
# 运行测试
dotnet run --project tests/Noctis.Core.Tests/Noctis.Core.Tests.csproj

# 编译运行
dotnet run --project src/Noctis/Noctis.csproj
```

## License

[PolyForm Noncommercial License 1.0.0](LICENSE) — 允许个人学习、学术科研、教育与非商业用途免费使用、修改及分发，**禁止用于任何商业用途**（商业授权请联系作者）。

`Required Notice: Copyright (c) 2026 DTKJS (https://github.com/DTKJS/Noctis)`
