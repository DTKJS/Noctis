# Noctis 配置与 API 注册指南

本指南面向首次使用 Noctis 的同学与科研用户，按步骤说明各翻译引擎、朗读语音、本地离线模型与专业术语库的配置方法。

> **安全提示**：你在 Noctis 中填写的所有 API 密钥均通过 **Windows DPAPI 当前用户级加密**保存在本机 `%APPDATA%\Noctis\settings.json`，不会明文落盘，也不经过任何第三方中转服务器。

---

## 一、该选哪种翻译方案？（速查表）

| 方案 | 费用与额度 | 隐私级别 | 术语表干预 | 适用场景 |
| :--- | :--- | :--- | :---: | :--- |
| **本地 Ollama（混元 7B）** | 永久免费（需 8–12G 显存） | **100% 纯离线** | 支持 | 未发表论文、机密手稿主力 |
| **Azure Translator 官方** | 免费层 F0：200 万字/月 | **官方 No-Trace 无痕** | 支持（动态词典） | 无独显机器的未发表论文主力 |
| **腾讯云机器翻译 TMT** | 免费额度：500 万字/月 | 官方直连 API | 暂不支持 | 通用文献快速翻译 |
| **DeepSeek / OpenAI / Gemini** | 按量付费（极低） | 商业/开发者 API | 支持 | 复杂长难句、高精学术润色 |
| **内置免费（B 站 / Bing / Google）** | 免费免配置 | 消费级公共接口 | 暂不支持 | 仅适合阅读**已公开发表**文献 |

> **未发表论文隐私保护锁**：在 **设置 → 翻译引擎** 中开启后，Noctis 会从底层强制拦截 B 站 / Bing / Google 等公共免费接口，仅允许使用官方 API、自定义大模型或本地离线模型。

---

## 二、Azure Translator 官方无痕（推荐 · 免费 200 万字/月）

Microsoft Azure Translator 的 **F0 免费层**与付费层同样享受微软 **No-Trace（无痕）**承诺：翻译内容仅在内存中处理，不落盘存储，不用于模型训练。

### 第 1 步：注册 Azure 账户（在校学生免信用卡）
- **高校学生（推荐）**：访问 [Azure for Students](https://azure.microsoft.com/zh-cn/free/students)，使用学校 `.edu` / 教育邮箱完成学生认证，无需绑定信用卡即可直接激活。
- **非学生用户**：注册普通 Azure 免费/即用即付账户（仅使用 F0 免费层不扣费）。

### 第 2 步：创建「翻译工具（Translator）」资源
1. 登录 [Azure 门户](https://portal.azure.com)，顶部搜索栏搜索 **`Translator`**（中文界面显示为 **翻译工具**），点击 **创建**。
2. 按如下填写：
   - **订阅**：选择 `Azure for Students`（或你的订阅）
   - **资源组**：新建一个（例如 `noctis-rg`）
   - **区域**：选 **`Global`（全局）** 即可（也可按需选 `East Asia`）
   - **名称**：任意全局唯一名称（例如 `my-noctis-trans`）
   - **定价层**：务必选择 **`Free F0`（每月免费 200 万字符）**
3. 点击 **审阅并创建 → 创建**，等待约 20 秒部署完成后点击 **转到资源**。

### 第 3 步：填入 Noctis
1. 在资源左侧菜单点击 **密钥和终结点（Keys and Endpoint）**，复制 **`密钥 1 (KEY 1)`** 和 **`位置/区域`**（全局填 `global`，东亚填 `eastasia`）。
2. 打开 Noctis → **设置 → 翻译引擎** → 找到 **Azure Translator 官方无痕** 卡片 → 粘贴密钥与区域 → 点击 **测试连接** → **保存并启用**。

---

## 三、Azure Speech 神经语音——晓晓（免费 50 万字/月）

支持 **晓晓 · 多语言（中英混读最自然）**、**晓晓 · 新闻播报**、**晓辰**、**云希** 等微软真人级神经语音，音频全程纯内存流式播放，不写 C 盘临时文件，开启隐私保护锁也可放心使用。

> **重要避坑**：Azure 语音（Speech）与翻译（Translator）是**两个独立的资源**，密钥不能混用；且语音服务**不能**选择 `Global`，必须选择具体区域。

### 创建与配置步骤
1. 打开 [Azure 创建语音服务](https://portal.azure.com/#create/Microsoft.CognitiveServicesSpeechServices)。
2. 填写表单：
   - **订阅**：`Azure for Students`（同上）
   - **资源组**：直接复用刚才建好的 `noctis-rg`
   - **区域**：推荐 **`East Asia`（东亚）** 或 **`Southeast Asia`（东南亚）**（记住对应的英文代码 `eastasia` / `southeastasia`）
   - **名称**：任意唯一名称（例如 `my-noctis-speech`）
   - **定价层**：选择 **`Free F0`（每月免费 50 万字符神经语音）**
3. 部署完成后进入 **转到资源 → 密钥和终结点**，复制 **`KEY 1`** 和 **`位置/区域`**（如 `eastasia`）。
4. 打开 Noctis → **设置 → 朗读语音** → 切到 **`Azure 晓晓`** → 选择喜欢的音色预设 → 填入 `KEY 1` 与区域 → 点击 **试听晓晓** / **保存并启用**。

---

## 四、腾讯云机器翻译 TMT（免费 500 万字/月）

1. 访问 [腾讯云机器翻译控制台](https://console.cloud.tencent.com/tmt) 并开通文本翻译服务（每月有 500 万字符免费额度）。
2. 前往 [访问管理 (CAM) → API 密钥管理](https://console.cloud.tencent.com/cam/capi) 获取 **`SecretId`** 与 **`SecretKey`**（安全建议：可创建仅授权 `QcloudTMTFullAccess` 的子账号密钥）。
3. 打开 Noctis → **设置 → 翻译引擎** → 找到 **腾讯云机器翻译 TMT** 卡片，填入 `SecretId`、`SecretKey` 及地域（如 `ap-beijing`、`ap-shanghai`、`ap-guangzhou`），测试并保存即可。

> 注：腾讯云已公告传统 TMT 接口计划于 2030 年底退市，长期推荐搭配 Azure 官方无痕或本地大模型。

---

## 五、本地纯离线 Ollama 翻译模型（零联网 · 随开随启）

如果你有独立显卡（建议 8G 及以上显存），强烈推荐本地 Ollama——**100% 断网运行、翻译速度约 0.1 秒/段**。

### 第 1 步：将 Ollama 安装到非 C 盘（避免占用 C 盘空间）
1. 从 [Ollama 官网](https://ollama.com/download/windows) 下载 `OllamaSetup.exe`。
2. 直接双击默认会装进 C 盘；如需装到其他盘（例如 `D:\Ollama`），在 PowerShell 中执行：
   ```powershell
   Start-Process ".\OllamaSetup.exe" -ArgumentList '/DIR="D:\Ollama"'
   ```
3. 将模型下载目录也指向非 C 盘（以 `D:\Ollama\models` 为例）：
   ```powershell
   [Environment]::SetEnvironmentVariable("OLLAMA_MODELS", "D:\Ollama\models", "User")
   ```
   设置后重新打开一个终端窗口使其生效。

### 第 2 步：下载推荐翻译模型
- **主力推荐（支持术语表干预，中英学术质量极佳，约 4.6 GB）**：
  ```powershell
  ollama pull demonbyron/HY-MT1.5-7B
  ```
- **轻量备选（Google 官方翻译模型，显存占用仅 ~3 GB）**：
  ```powershell
  ollama pull translategemma:4b
  ```

### 第 3 步：在 Noctis 中添加并启用
1. 打开 Noctis → **设置 → 翻译引擎** → 下拉到底部点击 **`+ 本地 Ollama`**。
2. 按实际模型填写（API Key **留空**）：
   - **显示名称**：`腾讯混元 7B (纯离线)`
   - **API 地址 (Base URL)**：`http://localhost:11434/v1`
   - **模型名称 (Model)**：`demonbyron/HY-MT1.5-7B`（或 `translategemma:4b`）
3. 点击 **测试连接 → 保存并启用**。

### 省心技巧：关闭 Ollama 开机自启
- Noctis 已内置 **Ollama 随开随启、随退随关** 托管机制：打开 Noctis 时会自动在后台静默启动 `ollama serve`（无黑框、无弹窗），右键托盘彻底退出 Noctis 时自动关闭进程并释放显存。
- 如果不想让 Ollama 每次开机常驻后台，只需删除 `%APPDATA%\Microsoft\Windows\Start Menu\Programs\Startup\Ollama.lnk` 快捷方式即可。

---

## 六、本地纯 CPU 离线朗读 MeloTTS（0 显存占用）

如果不想配 Azure Speech，又希望在**完全断网且不占显存**的情况下拥有流畅的中英混读音质，可外挂本地 MeloTTS 模型（约 180 MB）：

1. 前往 [sherpa-onnx tts-models Releases](https://github.com/k2-fsa/sherpa-onnx/releases/tag/tts-models) 下载 **`vits-melo-tts-zh_en.tar.bz2`**。
2. 解压到任意磁盘（例如 `D:\NoctisTTS\vits-melo-tts-zh_en`，确保文件夹内直接包含 `model.onnx`、`tokens.txt`、`lexicon.txt`）。
3. 打开 Noctis → **设置 → 朗读语音** → 切到 **`MeloTTS`** → 点击 **浏览** 选中该文件夹（若目录名就是 `<盘符>:\NoctisTTS\vits-melo-tts-zh_en`，Noctis 会自动发现，无需手动选）。
4. 勾选 **朗读时跳过括号内容**，按 `Alt + S` 即可体验纯离线中英混读 + 逐句高亮跟随。

---

## 七、自定义大模型、领域术语库与 AI 自动整理入库

适用于科研/工程文献中大量容易被通用机翻误译的专业术语（例如暖通领域的 `building envelope → 围护结构`、`psychrometric chart → 焓湿图`、`plenum → 静压箱`）。

### 1. 开启学科领域锚定与术语表
1. 打开 Noctis → **设置 → 领域术语**。
2. 选择 **学科领域锚定**（如 `暖通与建筑环境 (HVAC)`、`能源动力 / 传热 / CFD` 或 `自定义学科`），并保持 **启用术语表自动干预** 为开启状态。
3. 可点击 **`+ 导入暖通(HVAC)预置词库`** 一键加载预置术语，也支持按 `英文 = 中文` 格式批量粘贴或单条添加。

### 2. 配置 AI 术语整理 API（自动提取并入库）
1. 在同一页面找到 **AI 术语整理 API** 卡片，点击顶部快捷预设（支持 **DeepSeek / OpenAI / Gemini / 硅基流动 / 本地 Ollama**），填入你的 API Key 并点击 **测试连接 → 保存接口**。
   - **DeepSeek**：[platform.deepseek.com](https://platform.deepseek.com)（`https://api.deepseek.com/v1`，模型 `deepseek-chat`）
   - **硅基流动（SiliconFlow）**：[cloud.siliconflow.cn](https://cloud.siliconflow.cn)（`https://api.siliconflow.cn/v1`，模型 `Qwen/Qwen2.5-7B-Instruct`）
   - **Google Gemini**：[aistudio.google.com](https://aistudio.google.com)（`https://generativelanguage.googleapis.com/v1beta/openai`，模型 `gemini-2.5-flash`）
2. **两种自动入库玩法**：
   - **批量整理**：在设置里粘贴论文摘要或输入研究方向关键词（如「暖通空调 变风量系统 地源热泵」），点 **`AI 自动整理并入库`**；
   - **看论文随手攒词**：在主界面译文下方直接点 **`提术语`**，AI 自动从当前段落提取专业名词写入词库，并立即用新词库帮你重译一次。

---

## 八、常见报错速查

- **Azure 翻译报 `401`**：检查密钥是否为 **Translator（翻译工具）** 资源的 KEY 1，且「位置/区域」与 Azure 门户一致（选全局就填 `global`，选东亚填 `eastasia`）。
- **Azure 语音报 `401` 或提示不能用 `global`**：Azure Speech 必须单独创建 **语音 (Speech)** 资源，且区域必须填具体英文代码（如 `eastasia`、`southeastasia`、`eastus`）。
- **本地 Ollama 提示找不到模型 / 404**：在终端运行 `ollama list` 核对精确模型名，粘贴到 Noctis 设置的「模型名称」中。
- **开启隐私锁后无法翻译**：隐私锁开启时会屏蔽 B 站 / Bing / Google 免费接口，请在底部引擎胶囊切换到已配置好的 Azure、腾讯云、本地 Ollama 或自定义大模型。
- **全局快捷键 `Alt + S` 提示冲突**：说明其他软件占用了该热键，在 **设置 → 朗读语音 → 朗读译文快捷键** 中点击按键框重新录制一个顺手的组合键（或单按 `F8` 等功能键）即可。
