(() => {
  'use strict';

  const hasHost = Boolean(window.chrome && window.chrome.webview);

  function postHost(payload) {
    if (hasHost) {
      window.chrome.webview.postMessage(payload);
    }
  }

  const DEFAULT_FONT_STACK = '"Segoe UI Variable Text", "Segoe UI", "Microsoft YaHei UI", system-ui, -apple-system, sans-serif';
  const EN_UNICODE_RANGE = 'U+0000-024F, U+1E00-1EFF, U+2000-206F, U+2100-22FF';
  const ZH_UNICODE_RANGE = 'U+2E80-9FFF, U+F900-FAFF, U+FE30-FE4F, U+FF00-FFEF, U+3000-303F';

  const LLM_PRESETS = {
    ollama: {
      name: '本地 Ollama (离线)',
      baseUrl: 'http://localhost:11434/v1',
      model: 'qwen2.5:7b',
      promptPreset: 'academic',
      temperature: 0.2
    },
    deepseek: {
      name: 'DeepSeek',
      baseUrl: 'https://api.deepseek.com/v1',
      model: 'deepseek-chat',
      promptPreset: 'academic',
      temperature: 0.2
    },
    openai: {
      name: 'OpenAI',
      baseUrl: 'https://api.openai.com/v1',
      model: 'gpt-4o-mini',
      promptPreset: 'academic',
      temperature: 0.2
    },
    gemini: {
      name: 'Gemini',
      baseUrl: 'https://generativelanguage.googleapis.com/v1beta/openai',
      model: 'gemini-2.5-flash',
      promptPreset: 'academic',
      temperature: 0.2
    },
    custom: {
      name: '自定义 AI 模型',
      baseUrl: 'https://api.example.com/v1',
      model: 'gpt-4o-mini',
      promptPreset: 'academic',
      temperature: 0.2
    }
  };

  const state = {
    settings: {
      windowMode: 'panel',
      alwaysOnTop: true,
      dockSide: 'right',
      autoSelectEnabled: true,
      clipboardWatchEnabled: true,
      pdfCleanEnabled: true,
      privacyLockEnabled: false,
      sourceCollapsed: false,
      minimizeToTrayOnClose: true,
      fontSize: 15,
      chineseFontFamily: '',
      englishFontFamily: '',
      theme: 'dark',
      sourceLanguage: 'auto',
      targetLanguage: 'auto',
      activeEngineId: 'bilibili',
      ttsEngine: 'melo',
      ttsModelPath: '',
      ttsSpeed: 1.0,
      ttsSkipBrackets: true,
      autoSpeakEnabled: false,
      speakHotkey: 'Alt+S',
      glossaryEnabled: true,
      translationDomain: 'general',
      customDomainDescription: '',
      glossary: [],
      terminologyAi: { mode: 'custom', providerId: '', baseUrl: 'https://api.deepseek.com/v1', apiKey: '', model: 'deepseek-chat' },
      azure: { apiKey: '', region: 'global' },
      azureSpeech: { apiKey: '', region: 'eastasia', voice: 'zh-CN-XiaoxiaoMultilingualNeural', style: 'default' },
      tencent: { secretId: '', secretKey: '', region: 'ap-beijing' },
      llmProviders: []
    },
    engines: [
      { id: 'bilibili', name: 'B站 AI 翻译', kind: 'free', badge: '免费 AI · 流式', supportsStreaming: true, isConfigured: true },
      { id: 'bing', name: 'Bing 翻译', kind: 'free', badge: '免费 · 直连', supportsStreaming: false, isConfigured: true },
      { id: 'google', name: 'Google 翻译', kind: 'free', badge: '免费', supportsStreaming: false, isConfigured: true }
    ],
    languages: [
      { code: 'auto', displayName: '自动' },
      { code: 'zh-Hans', displayName: '简体中文' },
      { code: 'en', displayName: 'English' },
      { code: 'ja', displayName: '日本語' },
      { code: 'ko', displayName: '한국어' },
      { code: 'fr', displayName: 'Français' },
      { code: 'de', displayName: 'Deutsch' }
    ],
    systemFonts: [],
    activeFontTab: 'zh', // 'zh' | 'en'
    activeSettingsTab: 'appearance', // 'appearance' | 'engines' | 'glossary' | 'speech' | 'shortcuts'
    fontSearchQuery: '',
    rawCapturedText: '',
    cleanedCapturedText: '',
    currentSourceText: '',
    wasPdfCleaned: false,
    showingRawText: false,
    pdfStats: { lineBreaks: 0, hyphens: 0, ligatures: 0 },
    currentRequestId: 0,
    currentTranslation: '',
    isLoading: false,
    draftProviders: [],
    ttsStatus: {
      available: false,
      resolvedModelPath: '',
      modelLabel: '检测中…',
      message: '未检测到本地 MeloTTS 模型目录（vits-melo-tts-zh_en），将自动使用系统自带离线语音。'
    },
    speakHotkeyStatus: { registered: true, error: '' },
    recordingSpeakHotkey: false,
    glossarySearchQuery: '',
    extractingTerms: false,
    tts: {
      requestId: 0,
      target: '',
      status: 'idle', // 'idle' | 'loading' | 'playing'
      synthesisDone: false,
      audioCtx: null,
      nextStartTime: 0,
      activeSources: [],
      highlightTimers: [],
      activeHighlightTarget: '',
      pendingDecodes: 0,
      decodeChain: Promise.resolve(),
      notifiedFallback: false
    },
    toastTimer: null,
    copyTimer: null
  };

  const $ = (id) => document.getElementById(id);
  const el = {
    dynamicBodyFontStyle: $('dynamicBodyFontStyle'),
    panelDragArea: $('panelDragArea'),
    miniDragArea: $('miniDragArea'),
    liveIndicator: $('liveIndicator'),
    liveStatusText: $('liveStatusText'),
    privacyBadge: $('privacyBadge'),
    privacyBadgeText: $('privacyBadgeText'),
    miniLiveDot: $('miniLiveDot'),
    btnDock: $('btnDock'),
    btnToggleMode: $('btnToggleMode'),
    btnPin: $('btnPin'),
    btnMaximize: $('btnMaximize'),
    btnSettings: $('btnSettings'),
    btnClose: $('btnClose'),

    btnMiniEngine: $('btnMiniEngine'),
    miniEngineLabel: $('miniEngineLabel'),
    miniEngineMenu: $('miniEngineMenu'),
    btnMiniAutoSelect: $('btnMiniAutoSelect'),
    btnMiniClipboard: $('btnMiniClipboard'),
    btnMiniSpeak: $('btnMiniSpeak'),
    btnMiniCopy: $('btnMiniCopy'),
    btnMiniExpand: $('btnMiniExpand'),
    btnMiniPin: $('btnMiniPin'),
    btnMiniClose: $('btnMiniClose'),

    btnEnginePicker: $('btnEnginePicker'),
    engineDot: $('engineDot'),
    engineLabel: $('engineLabel'),
    engineMenu: $('engineMenu'),

    btnLangPicker: $('btnLangPicker'),
    langLabel: $('langLabel'),
    langMenu: $('langMenu'),

    toggleAutoSelect: $('toggleAutoSelect'),
    toggleClipboard: $('toggleClipboard'),
    togglePdfClean: $('togglePdfClean'),
    toggleAutoSpeak: $('toggleAutoSpeak'),
    btnSendTranslate: $('btnSendTranslate'),

    sourceInput: $('sourceInput'),
    sourceBubble: $('sourceBubble'),
    sourceBubbleText: $('sourceBubbleText'),
    triggerChip: $('triggerChip'),
    pdfCleanedChip: $('pdfCleanedChip'),
    pdfChipText: $('pdfChipText'),
    btnSpeakSource: $('btnSpeakSource'),
    btnEditSource: $('btnEditSource'),
    btnCollapseSource: $('btnCollapseSource'),
    btnClearSource: $('btnClearSource'),

    resultCard: $('resultCard'),
    emptyState: $('emptyState'),
    resultScroll: $('resultScroll'),
    resultText: $('resultText'),
    streamCaret: $('streamCaret'),
    errorBox: $('errorBox'),
    errorMsg: $('errorMsg'),
    btnRetry: $('btnRetry'),
    btnSwitchBing: $('btnSwitchBing'),

    metaEngine: $('metaEngine'),
    metaSep1: $('metaSep1'),
    metaLang: $('metaLang'),
    metaSep2: $('metaSep2'),
    metaTime: $('metaTime'),
    metaGlossary: $('metaGlossary'),
    btnFontDown: $('btnFontDown'),
    btnFontUp: $('btnFontUp'),
    btnRetranslate: $('btnRetranslate'),
    btnCopyResult: $('btnCopyResult'),
    copyBtnText: $('copyBtnText'),
    btnSpeakResult: $('btnSpeakResult'),
    speakBtnText: $('speakBtnText'),
    btnExtractTerms: $('btnExtractTerms'),
    extractBtnText: $('extractBtnText'),

    settingsBackdrop: $('settingsBackdrop'),
    settingsNav: $('settingsNav'),
    settingsPaneTitle: $('settingsPaneTitle'),
    settingsPaneSubtitle: $('settingsPaneSubtitle'),
    drawerBody: $('drawerBody'),
    btnCloseSettings: $('btnCloseSettings'),
    themeSegmented: $('themeSegmented'),
    currentZhFontLabel: $('currentZhFontLabel'),
    currentEnFontLabel: $('currentEnFontLabel'),
    btnResetFont: $('btnResetFont'),
    fontTabBar: $('fontTabBar'),
    fontSearchInput: $('fontSearchInput'),
    fontList: $('fontList'),
    chkPrivacyLock: $('chkPrivacyLock'),

    azureApiKeyInput: $('azureApiKeyInput'),
    azureRegionInput: $('azureRegionInput'),
    azureTestMsg: $('azureTestMsg'),
    btnTestAzure: $('btnTestAzure'),
    btnSaveUseAzure: $('btnSaveUseAzure'),
    btnClearAzure: $('btnClearAzure'),

    tencentSecretIdInput: $('tencentSecretIdInput'),
    tencentSecretKeyInput: $('tencentSecretKeyInput'),
    tencentRegionInput: $('tencentRegionInput'),
    tencentTestMsg: $('tencentTestMsg'),
    btnTestTencent: $('btnTestTencent'),
    btnSaveUseTencent: $('btnSaveUseTencent'),
    btnClearTencent: $('btnClearTencent'),

    providerList: $('providerList'),
    dockSegmented: $('dockSegmented'),
    fontSizeSlider: $('fontSizeSlider'),
    fontSizeValue: $('fontSizeValue'),
    chkMinimizeTray: $('chkMinimizeTray'),
    ttsEngineSegmented: $('ttsEngineSegmented'),
    ttsSpeedSlider: $('ttsSpeedSlider'),
    ttsSpeedValue: $('ttsSpeedValue'),
    chkTtsSkipBrackets: $('chkTtsSkipBrackets'),
    chkAutoSpeak: $('chkAutoSpeak'),
    speakHotkeyDesc: $('speakHotkeyDesc'),
    btnRecordSpeakHotkey: $('btnRecordSpeakHotkey'),
    speakHotkeyKeys: $('speakHotkeyKeys'),
    btnClearSpeakHotkey: $('btnClearSpeakHotkey'),
    overviewSpeakHotkeyKeys: $('overviewSpeakHotkeyKeys'),
    azureSpeechCard: $('azureSpeechCard'),
    azureSpeechVoiceSelect: $('azureSpeechVoiceSelect'),
    azureSpeechKeyInput: $('azureSpeechKeyInput'),
    azureSpeechRegionInput: $('azureSpeechRegionInput'),
    azureSpeechTestMsg: $('azureSpeechTestMsg'),
    btnTestAzureSpeech: $('btnTestAzureSpeech'),
    btnTestAzureSpeak: $('btnTestAzureSpeak'),
    btnSaveUseAzureSpeech: $('btnSaveUseAzureSpeech'),
    btnClearAzureSpeech: $('btnClearAzureSpeech'),
    meloModelCard: $('meloModelCard'),
    ttsStatusTag: $('ttsStatusTag'),
    ttsStatusDesc: $('ttsStatusDesc'),
    ttsModelPathInput: $('ttsModelPathInput'),
    btnBrowseTtsModel: $('btnBrowseTtsModel'),
    btnTestTts: $('btnTestTts'),
    btnSaveTtsPath: $('btnSaveTtsPath'),
    btnResetTtsPath: $('btnResetTtsPath'),
    translationDomainSelect: $('translationDomainSelect'),
    customDomainWrap: $('customDomainWrap'),
    customDomainInput: $('customDomainInput'),
    chkGlossaryEnabled: $('chkGlossaryEnabled'),
    termAiModelInput: $('termAiModelInput'),
    termAiKeyInput: $('termAiKeyInput'),
    termAiUrlInput: $('termAiUrlInput'),
    termAiTestMsg: $('termAiTestMsg'),
    btnTestTermAi: $('btnTestTermAi'),
    btnSaveTermAi: $('btnSaveTermAi'),
    termExtractInput: $('termExtractInput'),
    termExtractMsg: $('termExtractMsg'),
    btnRunAiExtract: $('btnRunAiExtract'),
    btnUseCurrentTextForExtract: $('btnUseCurrentTextForExtract'),
    glossaryCountTag: $('glossaryCountTag'),
    btnImportHvac: $('btnImportHvac'),
    btnToggleBulkGlossary: $('btnToggleBulkGlossary'),
    btnClearGlossary: $('btnClearGlossary'),
    bulkGlossaryBox: $('bulkGlossaryBox'),
    bulkGlossaryInput: $('bulkGlossaryInput'),
    btnApplyBulkGlossary: $('btnApplyBulkGlossary'),
    btnCancelBulkGlossary: $('btnCancelBulkGlossary'),
    newTermSourceInput: $('newTermSourceInput'),
    newTermTargetInput: $('newTermTargetInput'),
    btnAddSingleTerm: $('btnAddSingleTerm'),
    glossarySearchInput: $('glossarySearchInput'),
    glossaryList: $('glossaryList'),
    btnExitApp: $('btnExitApp'),
    toast: $('toast')
  };

  // =========================================================================
  // Separate Chinese & English Body Fonts (UI stays strictly native default!)
  // =========================================================================

  function extractLocalNames(cssFamily) {
    if (!cssFamily) return [];
    const matched = state.systemFonts.find((f) => f.cssFamily === cssFamily);
    if (matched && Array.isArray(matched.localNames) && matched.localNames.length > 0) {
      return matched.localNames;
    }
    return cssFamily
      .split(',')
      .map((s) => s.trim().replace(/^["']|["']$/g, ''))
      .filter(Boolean);
  }

  function buildLocalSrc(names) {
    const expanded = [];
    const seen = new Set();
    for (const n of names) {
      const safe = n.replace(/["\\]/g, '');
      if (!safe) continue;
      for (const candidate of [safe, `${safe} Regular`]) {
        if (!seen.has(candidate)) {
          seen.add(candidate);
          expanded.push(`local("${candidate}")`);
        }
      }
    }
    return expanded.join(', ');
  }

  function formatFontDisplayLabel(cssFamily) {
    if (!cssFamily) return '系统默认';
    const matched = state.systemFonts.find((f) => f.cssFamily === cssFamily);
    if (matched) return matched.displayName;
    return cssFamily.replace(/["']/g, '').split(',')[0].trim() || '系统默认';
  }

  function applyTypography() {
    const s = state.settings;
    const root = document.documentElement;
    root.style.setProperty('--result-font-size', `${s.fontSize || 15}px`);

    // UI chrome ALWAYS uses native system default font
    root.style.setProperty('--font-ui', DEFAULT_FONT_STACK);

    const enCss = (s.englishFontFamily || '').trim();
    const zhCss = (s.chineseFontFamily || '').trim();

    let faceRules = '';
    const stackParts = [];

    if (enCss) {
      const enLocals = buildLocalSrc(extractLocalNames(enCss));
      if (enLocals) {
        faceRules += `@font-face { font-family: "NoctisEnBody"; src: ${enLocals}; font-weight: 100 900; unicode-range: ${EN_UNICODE_RANGE}; }\n`;
        stackParts.push('"NoctisEnBody"');
      }
    }

    if (zhCss) {
      const zhLocals = buildLocalSrc(extractLocalNames(zhCss));
      if (zhLocals) {
        faceRules += `@font-face { font-family: "NoctisZhBody"; src: ${zhLocals}; font-weight: 100 900; unicode-range: ${ZH_UNICODE_RANGE}; }\n`;
        stackParts.push('"NoctisZhBody"');
      }
    }

    el.dynamicBodyFontStyle.textContent = faceRules;

    // Fallback order: Unicode-range isolated faces first, then raw CSS families if needed
    if (enCss && !zhCss) {
      stackParts.push(enCss);
    } else if (!enCss && zhCss) {
      stackParts.push('"Segoe UI Variable Text"', '"Segoe UI"', zhCss);
    } else if (enCss && zhCss) {
      stackParts.push(enCss, zhCss);
    }

    stackParts.push(DEFAULT_FONT_STACK);
    root.style.setProperty('--font-reading', stackParts.join(', '));

    el.currentZhFontLabel.textContent = formatFontDisplayLabel(zhCss);
    el.currentEnFontLabel.textContent = formatFontDisplayLabel(enCss);
  }

  function renderFontList() {
    const isZhTab = state.activeFontTab === 'zh';
    const query = (state.fontSearchQuery || '').trim().toLowerCase();
    const current = isZhTab
      ? (state.settings.chineseFontFamily || '').trim()
      : (state.settings.englishFontFamily || '').trim();

    // Sort CJK fonts first on Chinese tab, Latin/English fonts first on English tab
    let fonts = [...state.systemFonts].sort((a, b) => {
      if (isZhTab) {
        if (a.isCjk !== b.isCjk) return a.isCjk ? -1 : 1;
      } else {
        if (a.isCjk !== b.isCjk) return a.isCjk ? 1 : -1;
      }
      return a.displayName.localeCompare(b.displayName, 'zh-CN');
    });

    if (query) {
      fonts = fonts.filter(
        (f) => f.displayName.toLowerCase().includes(query) || f.cssFamily.toLowerCase().includes(query)
      );
    }

    const sampleText = isZhTab ? '学术译文' : 'Transformer';

    let html = '';
    if (!query) {
      html += `<button class="font-option ${current === '' ? 'selected' : ''}" data-font-css="" type="button">
        <span class="font-option-name">系统默认${isZhTab ? '中文字体' : '英文字体'}</span>
        <span class="font-option-sample">默认</span>
      </button>`;
    }

    if (fonts.length === 0 && query) {
      html += `<div class="font-empty">未找到匹配字体，按 Enter 可直接尝试「${escapeHtml(state.fontSearchQuery)}」</div>`;
    } else {
      const visible = fonts.slice(0, 140);
      for (const f of visible) {
        const isSel = current === f.cssFamily;
        html += `<button class="font-option ${isSel ? 'selected' : ''}" data-font-css="${escapeAttr(f.cssFamily)}" type="button">
          <span class="font-option-name" style="font-family: ${escapeAttr(f.cssFamily)}, sans-serif">${escapeHtml(f.displayName)}</span>
          <span class="font-option-sample" style="font-family: ${escapeAttr(f.cssFamily)}, sans-serif">${sampleText}</span>
        </button>`;
      }
    }

    el.fontList.innerHTML = html;
    el.fontList.querySelectorAll('[data-font-css]').forEach((btn) => {
      btn.addEventListener('click', () => {
        const css = btn.getAttribute('data-font-css') || '';
        const patch = isZhTab ? { chineseFontFamily: css } : { englishFontFamily: css };
        updateSettings(patch);
        renderFontList();
      });
    });
  }

  // =========================================================================
  // Main Render
  // =========================================================================

  function renderAll() {
    const s = state.settings;
    document.body.dataset.mode = s.windowMode || 'panel';
    document.body.dataset.theme = s.theme === 'light' ? 'light' : 'dark';
    applyTypography();

    const anyWatch = Boolean(s.autoSelectEnabled || s.clipboardWatchEnabled);
    el.liveIndicator.classList.toggle('active', anyWatch);
    el.miniLiveDot.classList.toggle('active', anyWatch);
    if (s.autoSelectEnabled && s.clipboardWatchEnabled) {
      el.liveStatusText.textContent = '划词 · 剪贴板';
    } else if (s.autoSelectEnabled) {
      el.liveStatusText.textContent = '划词监听';
    } else if (s.clipboardWatchEnabled) {
      el.liveStatusText.textContent = '剪贴板监听';
    } else {
      el.liveStatusText.textContent = '已暂停';
    }

    el.btnPin.classList.toggle('active', Boolean(s.alwaysOnTop));
    el.btnMiniPin.classList.toggle('active', Boolean(s.alwaysOnTop));

    const docked = s.dockSide === 'right' || s.dockSide === 'left';
    el.btnDock.classList.toggle('active', docked);
    el.btnDock.setAttribute('data-tip', docked ? '取消贴边悬浮' : '贴靠屏幕右侧');

    el.toggleAutoSelect.classList.toggle('active', Boolean(s.autoSelectEnabled));
    el.toggleClipboard.classList.toggle('active', Boolean(s.clipboardWatchEnabled));
    el.togglePdfClean.classList.toggle('active', Boolean(s.pdfCleanEnabled));
    el.toggleAutoSpeak.classList.toggle('active', Boolean(s.autoSpeakEnabled));
    el.btnMiniAutoSelect.classList.toggle('active', Boolean(s.autoSelectEnabled));
    el.btnMiniClipboard.classList.toggle('active', Boolean(s.clipboardWatchEnabled));

    el.sourceBubble.classList.toggle('collapsed', Boolean(s.sourceCollapsed));
    el.btnCollapseSource.textContent = s.sourceCollapsed ? '展开' : '收起';

    renderEngineSelectors();
    renderLanguageSelector();
    renderSettingsControls();
    renderPrivacyBadge();
    renderTtsControls();
  }

  function renderPrivacyBadge() {
    const active = getActiveEngine();
    const locked = Boolean(state.settings.privacyLockEnabled);
    const isSafeEngine = active && (active.kind === 'official' || active.kind === 'local');

    if (locked || isSafeEngine) {
      el.privacyBadge.classList.remove('hidden');
      if (active && active.kind === 'local') {
        el.privacyBadgeText.textContent = locked ? '纯离线 · 锁定' : '纯离线';
      } else if (active && active.id === 'azure') {
        el.privacyBadgeText.textContent = locked ? 'No-Trace · 锁定' : 'No-Trace';
      } else if (active && active.id === 'tencent') {
        el.privacyBadgeText.textContent = locked ? '官方 API · 锁定' : '官方 API';
      } else {
        el.privacyBadgeText.textContent = '隐私锁';
      }
    } else {
      el.privacyBadge.classList.add('hidden');
    }
  }

  function getActiveEngine() {
    if (!state.engines || state.engines.length === 0) {
      return { id: '', name: '未配置安全引擎', kind: 'official', badge: '', supportsStreaming: false, isConfigured: false };
    }
    return state.engines.find((e) => e.id === state.settings.activeEngineId) || state.engines[0];
  }

  function renderEngineSelectors() {
    const active = getActiveEngine();
    if (!active) return;

    el.engineLabel.textContent = active.name;
    el.engineDot.className = `engine-dot ${active.kind}`;
    el.miniEngineLabel.textContent = active.name;
    const miniDot = el.btnMiniEngine.querySelector('.engine-dot');
    if (miniDot) miniDot.className = `engine-dot ${active.kind}`;
    el.metaEngine.textContent = active.name;

    const html = buildEngineMenuHtml(active.id);
    el.engineMenu.innerHTML = html;
    el.miniEngineMenu.innerHTML = html;

    [el.engineMenu, el.miniEngineMenu].forEach((menu) => {
      menu.querySelectorAll('[data-engine-id]').forEach((btn) => {
        btn.addEventListener('click', () => {
          const id = btn.getAttribute('data-engine-id');
          closePopovers();
          if (id === '__open_settings__') {
            openSettings('engines');
            return;
          }
          if (id && id !== state.settings.activeEngineId) {
            updateSettings({ activeEngineId: id });
            retranslateCurrent(id);
          }
        });
      });
    });
  }

  function buildEngineMenuHtml(activeId) {
    const safeEngines = state.engines.filter((e) => e.kind === 'official' || e.kind === 'local' || e.kind === 'llm');
    const freeEngines = state.engines.filter((e) => e.kind === 'free');

    let out = '';
    if (safeEngines.length > 0) {
      out += '<div class="menu-section-label">官方 / 隐私安全引擎</div>';
      for (const e of safeEngines) out += renderEngineMenuItem(e, e.id === activeId);
    }

    if (freeEngines.length > 0) {
      if (out) out += '<div class="menu-divider"></div>';
      out += '<div class="menu-section-label">公共免费（仅适合已发表文献）</div>';
      for (const e of freeEngines) out += renderEngineMenuItem(e, e.id === activeId);
    } else if (state.settings.privacyLockEnabled) {
      if (out) out += '<div class="menu-divider"></div>';
      out += '<div class="menu-privacy-note">已开启隐私保护锁 · 公共接口已屏蔽</div>';
    }

    out += `<div class="menu-divider"></div>
      <button class="menu-item menu-action" data-engine-id="__open_settings__" type="button">
        <span class="menu-item-main">+ 配置 Azure / 腾讯云 / AI 模型</span>
      </button>`;
    return out;
  }

  function renderEngineMenuItem(e, selected) {
    const sub = e.kind === 'llm' && !e.isConfigured ? '未填 Key' : e.badge;
    return `<button class="menu-item ${selected ? 'selected' : ''}" data-engine-id="${escapeAttr(e.id)}" type="button">
      <span class="menu-item-main">
        <span class="engine-dot ${e.kind}"></span>
        <span class="menu-item-name">${escapeHtml(e.name)}</span>
      </span>
      <span class="menu-item-sub">${escapeHtml(sub)}</span>
    </button>`;
  }

  function renderLanguageSelector() {
    const t = state.settings.targetLanguage || 'auto';
    const targetObj = state.languages.find((l) => l.code === t);
    el.langLabel.textContent = t === 'auto' ? '中/英' : (targetObj ? targetObj.displayName : t);

    let html = '<div class="menu-section-label">目标语言</div>';
    html += `<button class="menu-item ${t === 'auto' ? 'selected' : ''}" data-target-lang="auto" type="button">
      <span class="menu-item-name">智能中英互译</span>
      <span class="menu-item-sub">推荐</span>
    </button><div class="menu-divider"></div>`;

    for (const lang of state.languages) {
      if (lang.code === 'auto') continue;
      html += `<button class="menu-item ${t === lang.code ? 'selected' : ''}" data-target-lang="${escapeAttr(lang.code)}" type="button">
        <span class="menu-item-name">${escapeHtml(lang.displayName)}</span>
        <span class="menu-item-sub">${escapeHtml(lang.code)}</span>
      </button>`;
    }

    el.langMenu.innerHTML = html;
    el.langMenu.querySelectorAll('[data-target-lang]').forEach((btn) => {
      btn.addEventListener('click', () => {
        const code = btn.getAttribute('data-target-lang');
        closePopovers();
        if (code && code !== state.settings.targetLanguage) {
          updateSettings({ targetLanguage: code });
          retranslateCurrent();
        }
      });
    });
  }

  function renderSettingsControls() {
    const s = state.settings;
    el.fontSizeSlider.value = String(s.fontSize || 15);
    el.fontSizeValue.textContent = String(s.fontSize || 15);
    el.chkPrivacyLock.checked = Boolean(s.privacyLockEnabled);
    el.chkMinimizeTray.checked = Boolean(s.minimizeToTrayOnClose);

    el.dockSegmented.querySelectorAll('button').forEach((btn) => {
      btn.classList.toggle('active', btn.getAttribute('data-dock') === s.dockSide);
    });
    el.themeSegmented.querySelectorAll('button').forEach((btn) => {
      btn.classList.toggle('active', btn.getAttribute('data-theme') === (s.theme || 'dark'));
    });
    el.fontTabBar.querySelectorAll('[data-font-tab]').forEach((btn) => {
      btn.classList.toggle('active', btn.getAttribute('data-font-tab') === state.activeFontTab);
    });

    const ttsEngine = (s.ttsEngine === 'azure' || s.ttsEngine === 'system') ? s.ttsEngine : 'melo';
    el.ttsEngineSegmented.querySelectorAll('button').forEach((btn) => {
      btn.classList.toggle('active', btn.getAttribute('data-tts-engine') === ttsEngine);
    });
    el.azureSpeechCard.classList.toggle('hidden', ttsEngine !== 'azure');
    el.meloModelCard.classList.toggle('hidden', ttsEngine !== 'melo');

    const speed = Number(s.ttsSpeed || 1.0);
    el.ttsSpeedSlider.value = String(speed);
    el.ttsSpeedValue.textContent = speed.toFixed(2);
    el.chkTtsSkipBrackets.checked = s.ttsSkipBrackets !== false;
    el.chkAutoSpeak.checked = Boolean(s.autoSpeakEnabled);

    const ts = state.ttsStatus || {};
    if (ts.available) {
      el.ttsStatusTag.textContent = '已就绪 · 纯离线';
      el.ttsStatusTag.classList.remove('warn');
      el.ttsStatusDesc.textContent = ts.message || 'MeloTTS 纯 CPU 推理已就绪（0 显存占用）。';
    } else {
      el.ttsStatusTag.textContent = '未安装模型';
      el.ttsStatusTag.classList.add('warn');
      el.ttsStatusDesc.textContent = ts.message || '未检测到本地 MeloTTS 模型，将自动回退系统离线语音。';
    }

    renderSpeakHotkey();
    renderGlossarySettings();
  }

  function renderGlossarySettings() {
    const s = state.settings;
    const domain = s.translationDomain || 'general';
    el.translationDomainSelect.value = domain;
    el.customDomainWrap.classList.toggle('hidden', domain !== 'custom');
    el.chkGlossaryEnabled.checked = s.glossaryEnabled !== false;

    const list = Array.isArray(s.glossary) ? s.glossary : [];
    const enabledCount = list.filter((x) => x && x.enabled !== false).length;
    el.glossaryCountTag.textContent = `${enabledCount} / ${list.length} 条`;

    renderGlossaryList();
  }

  function renderGlossaryList() {
    const list = Array.isArray(state.settings.glossary) ? state.settings.glossary : [];
    const q = (state.glossarySearchQuery || '').trim().toLowerCase();

    const indexed = list.map((item, idx) => ({ item, idx }));
    const filtered = q
      ? indexed.filter(({ item }) =>
          (item.source || '').toLowerCase().includes(q)
          || (item.target || '').toLowerCase().includes(q)
          || (item.note || '').toLowerCase().includes(q))
      : indexed;

    if (filtered.length === 0) {
      el.glossaryList.innerHTML = `<div class="font-empty">${list.length === 0
        ? '术语库为空：可点上方「导入暖通(HVAC)预置词库」，或用 AI 自动整理入库'
        : '未搜索到匹配的术语'}</div>`;
      return;
    }

    el.glossaryList.innerHTML = filtered.slice(0, 180).map(({ item, idx }) => `
      <div class="glossary-item ${item.enabled === false ? 'disabled' : ''}">
        <label class="glossary-item-left">
          <input type="checkbox" data-gl-toggle="${idx}" ${item.enabled !== false ? 'checked' : ''} />
          <span class="glossary-pair">
            <span class="glossary-src">${escapeHtml(item.source)}</span>
            <span class="glossary-arrow">→</span>
            <span class="glossary-tgt">${escapeHtml(item.target)}</span>
            ${item.note ? `<span class="glossary-note">${escapeHtml(item.note)}</span>` : ''}
          </span>
        </label>
        <button class="glossary-del-btn" data-gl-del="${idx}" type="button" title="删除">×</button>
      </div>
    `).join('');

    el.glossaryList.querySelectorAll('[data-gl-toggle]').forEach((chk) => {
      chk.addEventListener('change', () => {
        const idx = Number(chk.getAttribute('data-gl-toggle'));
        if (!state.settings.glossary[idx]) return;
        state.settings.glossary[idx].enabled = chk.checked;
        postHost({ type: 'saveGlossary', entries: state.settings.glossary });
        renderGlossarySettings();
      });
    });

    el.glossaryList.querySelectorAll('[data-gl-del]').forEach((btn) => {
      btn.addEventListener('click', () => {
        const idx = Number(btn.getAttribute('data-gl-del'));
        state.settings.glossary.splice(idx, 1);
        postHost({ type: 'saveGlossary', entries: state.settings.glossary });
        renderGlossarySettings();
      });
    });
  }

  function formatHotkeyTokensHtml(hotkeyStr) {
    const raw = (hotkeyStr || '').trim();
    if (!raw) return '<span style="color:var(--muted-foreground)">未设置</span>';
    return raw.split('+').filter(Boolean).map((t) => `<kbd>${escapeHtml(t)}</kbd>`).join('');
  }

  function renderSpeakHotkey() {
    const hk = (state.settings.speakHotkey || '').trim();
    const st = state.speakHotkeyStatus || {};

    el.btnRecordSpeakHotkey.classList.toggle('recording', state.recordingSpeakHotkey);
    el.btnRecordSpeakHotkey.classList.toggle('conflict', !state.recordingSpeakHotkey && Boolean(st.error));

    if (state.recordingSpeakHotkey) {
      el.speakHotkeyKeys.textContent = '请按下快捷键…';
      el.speakHotkeyDesc.textContent = '直接按组合键（如 Alt+S、Ctrl+Shift+R 或 F8），按 Esc 取消';
      el.speakHotkeyDesc.classList.remove('err-text');
    } else {
      el.speakHotkeyKeys.innerHTML = formatHotkeyTokensHtml(hk);
      if (st.error) {
        el.speakHotkeyDesc.textContent = st.error;
        el.speakHotkeyDesc.classList.add('err-text');
      } else {
        el.speakHotkeyDesc.textContent = '按一次播放，再按停止（在 PDF / 浏览器中同样生效）';
        el.speakHotkeyDesc.classList.remove('err-text');
      }
    }

    el.btnClearSpeakHotkey.classList.toggle('hidden', !hk && !state.recordingSpeakHotkey);
    el.overviewSpeakHotkeyKeys.innerHTML = formatHotkeyTokensHtml(hk);
    el.btnSpeakResult.setAttribute(
      'data-tip',
      hk ? `纯离线朗读译文 (${hk})` : '纯离线朗读译文（支持中英混读）'
    );
  }

  function startRecordingSpeakHotkey() {
    state.recordingSpeakHotkey = true;
    postHost({ type: 'setRecordingHotkey', active: true });
    renderSpeakHotkey();
  }

  function stopRecordingSpeakHotkey() {
    if (!state.recordingSpeakHotkey) return;
    state.recordingSpeakHotkey = false;
    postHost({ type: 'setRecordingHotkey', active: false });
    renderSpeakHotkey();
  }

  function mapEventCodeToKeyToken(e) {
    const code = e.code || '';
    if (/^Key[A-Z]$/.test(code)) return code.slice(3);
    if (/^Digit[0-9]$/.test(code)) return code.slice(5);
    if (/^F([1-9]|1[0-2])$/.test(code)) return code;

    const codeMap = {
      Space: 'Space',
      Enter: 'Enter',
      Tab: 'Tab',
      Backspace: 'Backspace',
      Insert: 'Insert',
      Delete: 'Delete',
      Home: 'Home',
      End: 'End',
      PageUp: 'PageUp',
      PageDown: 'PageDown',
      ArrowUp: 'Up',
      ArrowDown: 'Down',
      ArrowLeft: 'Left',
      ArrowRight: 'Right',
      Backquote: '`',
      Minus: '-',
      Equal: '=',
      BracketLeft: '[',
      BracketRight: ']',
      Backslash: '\\',
      Semicolon: ';',
      Quote: "'",
      Comma: ',',
      Period: '.',
      Slash: '/'
    };
    return codeMap[code] || '';
  }

  function handleHotkeySpeakTrigger() {
    if (state.tts.status !== 'idle') {
      stopSpeak(true);
      return;
    }
    if (state.currentTranslation && state.currentTranslation.trim()) {
      startSpeak('result', state.currentTranslation);
    } else if (state.currentSourceText && state.currentSourceText.trim()) {
      startSpeak('source', state.currentSourceText);
    } else {
      showToast('当前还没有可朗读的译文', 'info');
    }
  }

  // =========================================================================
  // Pure-Offline Speech Synthesis & Gapless Web Audio Streaming Queue
  // =========================================================================

  function renderTtsControls() {
    const active = state.tts.status !== 'idle';
    const tgt = state.tts.target;

    const isResult = active && tgt === 'result';
    el.btnSpeakResult.classList.toggle('speaking', isResult);
    el.speakBtnText.textContent = isResult
      ? (state.tts.status === 'loading' ? '准备中…' : '停止')
      : '朗读';

    const isSource = active && tgt === 'source';
    el.btnSpeakSource.classList.toggle('speaking', isSource);
    el.btnSpeakSource.textContent = isSource
      ? (state.tts.status === 'loading' ? '准备中…' : '停止')
      : '朗读';

    el.btnMiniSpeak.classList.toggle('speaking', isResult);

    const isTest = active && tgt === 'test';
    el.btnTestTts.classList.toggle('speaking', isTest);
    el.btnTestTts.textContent = isTest
      ? (state.tts.status === 'loading' ? '合成中…' : '停止试听')
      : '中英混读试听';

    el.btnTestAzureSpeak.classList.toggle('speaking', isTest);
    el.btnTestAzureSpeak.textContent = isTest
      ? (state.tts.status === 'loading' ? '合成中…' : '停止试听')
      : '试听晓晓';
  }

  function ensureAudioContext() {
    if (!state.tts.audioCtx) {
      const Ctx = window.AudioContext || window.webkitAudioContext;
      state.tts.audioCtx = new Ctx();
    }
    if (state.tts.audioCtx.state === 'suspended') {
      state.tts.audioCtx.resume().catch(() => {});
    }
    return state.tts.audioCtx;
  }

  function base64ToArrayBuffer(b64) {
    const bin = atob(b64);
    const bytes = new Uint8Array(bin.length);
    for (let i = 0; i < bin.length; i++) bytes[i] = bin.charCodeAt(i);
    return bytes.buffer;
  }

  function clearHighlightTimers() {
    for (const id of state.tts.highlightTimers) {
      clearTimeout(id);
    }
    state.tts.highlightTimers = [];
  }

  function clearSpokenHighlight() {
    const prev = state.tts.activeHighlightTarget;
    state.tts.activeHighlightTarget = '';
    if (prev === 'result' && el.resultText) {
      el.resultText.textContent = state.currentTranslation || '';
    } else if (prev === 'source' && el.sourceBubbleText) {
      el.sourceBubbleText.textContent = state.currentSourceText || '';
    }
  }

  function highlightSpokenSpan(target, start, length) {
    if (target !== 'result' && target !== 'source') return;

    const container = target === 'result' ? el.resultText : el.sourceBubbleText;
    const fullText = target === 'result' ? (state.currentTranslation || '') : (state.currentSourceText || '');
    if (!container || !fullText) return;

    // If switching highlighted target, restore the previous container first
    if (state.tts.activeHighlightTarget && state.tts.activeHighlightTarget !== target) {
      clearSpokenHighlight();
    }

    const s = Math.max(0, Math.min(fullText.length, Number(start) || 0));
    const e = Math.max(s, Math.min(fullText.length, s + (Number(length) || 0)));
    if (e <= s) return;

    const frag = document.createDocumentFragment();
    if (s > 0) frag.appendChild(document.createTextNode(fullText.slice(0, s)));

    const mark = document.createElement('mark');
    mark.className = 'tts-highlight';
    mark.textContent = fullText.slice(s, e);
    frag.appendChild(mark);

    if (e < fullText.length) frag.appendChild(document.createTextNode(fullText.slice(e)));

    container.textContent = '';
    container.appendChild(frag);
    state.tts.activeHighlightTarget = target;

    // Smoothly keep the actively spoken sentence in view without jittering short text
    if (target === 'result' || !state.settings.sourceCollapsed) {
      try {
        mark.scrollIntoView({ behavior: 'smooth', block: 'nearest', inline: 'nearest' });
      } catch {}
    }
  }

  function maybeFinishTts(reqId) {
    if (reqId !== state.tts.requestId) return;
    if (state.tts.synthesisDone && state.tts.pendingDecodes === 0 && state.tts.activeSources.length === 0) {
      clearHighlightTimers();
      clearSpokenHighlight();
      state.tts.status = 'idle';
      state.tts.target = '';
      state.tts.nextStartTime = 0;
      renderTtsControls();
    }
  }

  function stopSpeak(notifyHost = true) {
    state.tts.requestId++;
    clearHighlightTimers();
    clearSpokenHighlight();
    state.tts.status = 'idle';
    state.tts.target = '';
    state.tts.synthesisDone = false;
    state.tts.nextStartTime = 0;
    state.tts.pendingDecodes = 0;

    for (const src of state.tts.activeSources) {
      try {
        src.onended = null;
        src.stop();
        src.disconnect();
      } catch {}
    }
    state.tts.activeSources = [];

    if (window.speechSynthesis) {
      try { window.speechSynthesis.cancel(); } catch {}
    }

    if (notifyHost && hasHost) {
      postHost({ type: 'stopSpeak' });
    }
    renderTtsControls();
  }

  function startSpeak(target, rawText) {
    const text = rawText || '';
    if (!text.trim()) return;

    // Clicking the active speaker button again stops playback
    if (state.tts.status !== 'idle' && state.tts.target === target) {
      stopSpeak(true);
      return;
    }

    stopSpeak(true);
    const reqId = state.tts.requestId;
    state.tts.target = target;
    state.tts.status = 'loading';
    state.tts.synthesisDone = false;
    state.tts.nextStartTime = 0;
    renderTtsControls();

    if (hasHost && state.settings.ttsEngine !== 'system') {
      ensureAudioContext();
      postHost({ type: 'speak', requestId: reqId, target, text });
    } else if (hasHost) {
      postHost({ type: 'speak', requestId: reqId, target, text });
    } else {
      speakWithSystemFallback(reqId, target, text, 'configured', null);
    }
  }

  function handleTtsChunk(msg) {
    if (msg.requestId !== state.tts.requestId) return;
    state.tts.pendingDecodes++;
    const reqId = msg.requestId;
    const target = msg.target;
    const spanStart = msg.start;
    const spanLength = msg.length;
    const b64 = msg.wavBase64;

    state.tts.decodeChain = state.tts.decodeChain.then(async () => {
      if (reqId !== state.tts.requestId) {
        state.tts.pendingDecodes = Math.max(0, state.tts.pendingDecodes - 1);
        return;
      }
      try {
        const ctx = ensureAudioContext();
        const audioBuffer = await ctx.decodeAudioData(base64ToArrayBuffer(b64));
        if (reqId !== state.tts.requestId) return;

        const source = ctx.createBufferSource();
        source.buffer = audioBuffer;
        source.connect(ctx.destination);

        const now = ctx.currentTime;
        const startAt = Math.max(now + 0.02, state.tts.nextStartTime || 0);
        state.tts.nextStartTime = startAt + audioBuffer.duration;
        state.tts.status = 'playing';
        state.tts.activeSources.push(source);
        renderTtsControls();

        // Schedule sentence highlight right when this chunk actually begins playing out loud
        if (typeof spanStart === 'number' && typeof spanLength === 'number' && spanLength > 0) {
          const delayMs = Math.max(0, Math.round((startAt - ctx.currentTime) * 1000));
          if (delayMs <= 25) {
            highlightSpokenSpan(target, spanStart, spanLength);
          } else {
            const timerId = setTimeout(() => {
              if (reqId === state.tts.requestId) {
                highlightSpokenSpan(target, spanStart, spanLength);
              }
            }, delayMs);
            state.tts.highlightTimers.push(timerId);
          }
        }

        source.onended = () => {
          state.tts.activeSources = state.tts.activeSources.filter((s) => s !== source);
          maybeFinishTts(reqId);
        };
        source.start(startAt);
      } catch (err) {
        if (reqId === state.tts.requestId) {
          stopSpeak(true);
          showToast('音频播放失败：' + (err && err.message ? err.message : '未知错误'), 'error');
        }
      } finally {
        state.tts.pendingDecodes = Math.max(0, state.tts.pendingDecodes - 1);
        maybeFinishTts(reqId);
      }
    });
  }

  function speakWithSystemFallback(reqId, target, text, reason, serverChunks) {
    if (reqId !== state.tts.requestId) return;
    if (!window.speechSynthesis) {
      stopSpeak(false);
      showToast('当前环境不支持系统语音朗读', 'error');
      return;
    }

    if (reason === 'missingModel' && !state.tts.notifiedFallback) {
      state.tts.notifiedFallback = true;
      showToast('未检测到 MeloTTS 模型，已自动切换系统离线语音', 'info');
    }

    const queue = Array.isArray(serverChunks) && serverChunks.length > 0
      ? serverChunks
      : [{ text: text.trim(), start: 0, length: text.length }];

    try {
      window.speechSynthesis.cancel();
      const voices = window.speechSynthesis.getVoices() || [];
      const rate = Math.min(1.5, Math.max(0.7, Number(state.settings.ttsSpeed || 1.0)));

      const playIndex = (idx) => {
        if (reqId !== state.tts.requestId) return;
        if (idx >= queue.length) {
          clearSpokenHighlight();
          state.tts.status = 'idle';
          state.tts.target = '';
          renderTtsControls();
          return;
        }

        const item = queue[idx];
        const utter = new SpeechSynthesisUtterance(item.text || '');
        const hasCjk = /[\u4e00-\u9fff]/.test(item.text || '');
        utter.lang = hasCjk ? 'zh-CN' : 'en-US';
        utter.rate = rate;

        const prefix = hasCjk ? 'zh' : 'en';
        const localMatch = voices.find((v) => v.localService && v.lang && v.lang.toLowerCase().startsWith(prefix))
          || voices.find((v) => v.lang && v.lang.toLowerCase().startsWith(prefix));
        if (localMatch) utter.voice = localMatch;

        utter.onstart = () => {
          if (reqId !== state.tts.requestId) return;
          state.tts.status = 'playing';
          renderTtsControls();
          if (typeof item.start === 'number' && typeof item.length === 'number' && item.length > 0) {
            highlightSpokenSpan(target, item.start, item.length);
          }
        };
        utter.onend = () => {
          if (reqId !== state.tts.requestId) return;
          playIndex(idx + 1);
        };
        utter.onerror = () => {
          if (reqId !== state.tts.requestId) return;
          clearSpokenHighlight();
          state.tts.status = 'idle';
          state.tts.target = '';
          renderTtsControls();
        };

        state.tts.status = 'playing';
        renderTtsControls();
        window.speechSynthesis.speak(utter);
      };

      playIndex(0);
    } catch {
      stopSpeak(false);
    }
  }

  function renderProviderList() {
    if (!state.draftProviders.length) {
      el.providerList.innerHTML = `<div class="provider-empty">
        如需接入本地 Ollama 或 DeepSeek / OpenAI 等自定义大模型，点击上方快捷按钮添加即可。
      </div>`;
      return;
    }

    el.providerList.innerHTML = state.draftProviders.map((p, idx) => `
      <div class="provider-card" data-idx="${idx}">
        <div class="provider-card-head">
          <div class="provider-card-title">
            <span class="engine-dot llm"></span>
            <span>${escapeHtml(p.name || '未命名模型')}</span>
          </div>
          <button class="text-btn" data-action="delete" data-idx="${idx}" type="button">删除</button>
        </div>
        <div class="field-grid">
          <div class="field-row-2">
            <div class="field">
              <label>显示名称</label>
              <input type="text" data-field="name" data-idx="${idx}" value="${escapeAttr(p.name || '')}" placeholder="如 DeepSeek" />
            </div>
            <div class="field">
              <label>模型名称 (Model)</label>
              <input type="text" data-field="model" data-idx="${idx}" value="${escapeAttr(p.model || '')}" placeholder="deepseek-chat" />
            </div>
          </div>
          <div class="field">
            <label>API 地址 (Base URL)</label>
            <input type="text" data-field="baseUrl" data-idx="${idx}" value="${escapeAttr(p.baseUrl || '')}" placeholder="https://api.deepseek.com/v1" />
          </div>
          <div class="field">
            <label>API Key（本地 Ollama 可留空）</label>
            <input type="password" data-field="apiKey" data-idx="${idx}" value="${escapeAttr(p.apiKey || '')}" placeholder="sk-..." />
          </div>
          <div class="field">
            <label>翻译风格 Prompt</label>
            <select data-field="promptPreset" data-idx="${idx}">
              <option value="academic" ${p.promptPreset === 'academic' ? 'selected' : ''}>学术论文翻译（保留公式、术语与引用）</option>
              <option value="natural" ${p.promptPreset === 'natural' ? 'selected' : ''}>自然通用翻译</option>
              <option value="custom" ${p.promptPreset === 'custom' ? 'selected' : ''}>自定义 Prompt</option>
            </select>
          </div>
          ${p.promptPreset === 'custom' ? `
            <div class="field">
              <label>自定义系统提示词（可用 {target} 占位目标语言）</label>
              <textarea data-field="customPrompt" data-idx="${idx}" placeholder="Translate into {target}...">${escapeHtml(p.customPrompt || '')}</textarea>
            </div>
          ` : ''}
        </div>
        <div class="provider-test-msg hidden" id="testMsg_${escapeAttr(p.id)}"></div>
        <div class="provider-actions">
          <div class="provider-actions-left">
            <button class="capsule-btn capsule-btn-sm" data-action="test" data-idx="${idx}" type="button">测试连接</button>
            <button class="capsule-btn capsule-btn-sm capsule-btn-primary" data-action="saveUse" data-idx="${idx}" type="button">保存并启用</button>
          </div>
          <button class="text-btn" data-action="save" data-idx="${idx}" type="button">仅保存</button>
        </div>
      </div>
    `).join('');

    el.providerList.querySelectorAll('[data-field]').forEach((input) => {
      const handler = () => {
        const idx = Number(input.getAttribute('data-idx'));
        const field = input.getAttribute('data-field');
        if (!state.draftProviders[idx]) return;
        state.draftProviders[idx][field] = input.value;
        if (field === 'promptPreset') renderProviderList();
      };
      input.addEventListener('input', handler);
      input.addEventListener('change', handler);
    });

    el.providerList.querySelectorAll('[data-action]').forEach((btn) => {
      btn.addEventListener('click', () => {
        const idx = Number(btn.getAttribute('data-idx'));
        const action = btn.getAttribute('data-action');
        const provider = state.draftProviders[idx];
        if (!provider) return;

        if (action === 'delete') {
          state.draftProviders.splice(idx, 1);
          postHost({ type: 'saveLlmProviders', providers: state.draftProviders });
          renderProviderList();
        } else if (action === 'save') {
          postHost({ type: 'saveLlmProviders', providers: state.draftProviders });
        } else if (action === 'saveUse') {
          postHost({
            type: 'saveLlmProviders',
            providers: state.draftProviders,
            selectEngineId: provider.id
          });
          closeSettings();
          retranslateCurrent(provider.id);
        } else if (action === 'test') {
          const msgEl = document.getElementById(`testMsg_${provider.id}`);
          if (msgEl) {
            msgEl.className = 'provider-test-msg';
            msgEl.textContent = '正在测试连接…';
          }
          postHost({ type: 'testLlmProvider', testId: provider.id, provider });
        }
      });
    });
  }

  // =========================================================================
  // Translation Flow
  // =========================================================================

  function updateSettings(patch) {
    Object.assign(state.settings, patch);
    renderAll();
    postHost({ type: 'updateSettings', patch });
  }

  function submitComposerText() {
    const text = el.sourceInput.value.trim();
    if (!text) return;

    state.currentSourceText = text;
    state.rawCapturedText = text;
    state.cleanedCapturedText = text;
    state.wasPdfCleaned = false;
    state.showingRawText = false;

    el.sourceBubbleText.textContent = text;
    el.sourceBubble.classList.remove('hidden');
    el.triggerChip.textContent = '手动输入';
    el.triggerChip.classList.remove('hidden');
    el.pdfCleanedChip.classList.add('hidden');
    el.sourceInput.value = '';
    autoSizeComposer();

    postHost({
      type: 'translate',
      text,
      engineId: state.settings.activeEngineId,
      sourceLang: state.settings.sourceLanguage,
      targetLang: state.settings.targetLanguage
    });
  }

  function retranslateCurrent(overrideEngineId) {
    const text = (state.currentSourceText || el.sourceInput.value || '').trim();
    if (!text) return;
    postHost({
      type: 'translate',
      text,
      engineId: overrideEngineId || state.settings.activeEngineId,
      sourceLang: state.settings.sourceLanguage,
      targetLang: state.settings.targetLanguage
    });
  }

  function showResultLoading(msg) {
    if (state.tts.target === 'result') stopSpeak(true);
    state.currentRequestId = msg.requestId;
    state.currentTranslation = '';
    state.isLoading = true;

    el.resultCard.classList.add('loading');
    el.emptyState.classList.add('hidden');
    el.errorBox.classList.add('hidden');
    el.resultScroll.classList.remove('hidden');
    el.resultText.textContent = msg.supportsStreaming ? '' : '正在翻译…';
    el.streamCaret.classList.toggle('hidden', !msg.supportsStreaming);
    el.metaEngine.textContent = msg.engineName || getActiveEngine().name;
    el.metaSep1.classList.add('hidden');
    el.metaLang.classList.add('hidden');
    el.metaSep2.classList.add('hidden');
    el.metaTime.classList.add('hidden');
    el.metaGlossary.classList.add('hidden');
  }

  function appendDelta(msg) {
    if (msg.requestId !== state.currentRequestId) return;
    state.currentTranslation += msg.delta;
    el.resultText.textContent = state.currentTranslation;
    el.resultScroll.scrollTop = el.resultScroll.scrollHeight;
    scheduleMiniResize();
  }

  function showResultComplete(msg) {
    if (msg.requestId !== state.currentRequestId) return;
    state.isLoading = false;
    state.currentTranslation = msg.translatedText || '';

    el.resultCard.classList.remove('loading');
    el.streamCaret.classList.add('hidden');
    el.errorBox.classList.add('hidden');
    el.emptyState.classList.add('hidden');
    el.resultScroll.classList.remove('hidden');
    el.resultText.textContent = state.currentTranslation;

    el.metaEngine.textContent = msg.engineName || getActiveEngine().name;
    const srcTag = formatLangTag(msg.detectedSource);
    const tgtTag = formatLangTag(msg.resolvedTarget);
    el.metaLang.textContent = `${srcTag} → ${tgtTag}`;
    el.metaSep1.classList.remove('hidden');
    el.metaLang.classList.remove('hidden');

    if (typeof msg.elapsedMs === 'number' && msg.elapsedMs > 0) {
      el.metaTime.textContent = `${(msg.elapsedMs / 1000).toFixed(2)}s`;
      el.metaSep2.classList.remove('hidden');
      el.metaTime.classList.remove('hidden');
    }

    const hits = Array.isArray(msg.matchedTerms) ? msg.matchedTerms : [];
    if (hits.length > 0) {
      el.metaGlossary.textContent = `命中 ${hits.length} 条术语`;
      el.metaGlossary.setAttribute('data-tip', hits.map((h) => `${h.source} → ${h.target}`).join(' · '));
      el.metaGlossary.classList.remove('hidden');
    } else {
      el.metaGlossary.classList.add('hidden');
    }

    scheduleMiniResize();

    if (state.settings.autoSpeakEnabled && state.currentTranslation.trim() && msg.requestId > 0) {
      startSpeak('result', state.currentTranslation);
    }
  }

  function showResultError(msg) {
    if (msg.requestId !== state.currentRequestId) return;
    state.isLoading = false;

    el.resultCard.classList.remove('loading');
    el.streamCaret.classList.add('hidden');
    el.emptyState.classList.add('hidden');
    el.resultScroll.classList.add('hidden');
    el.errorBox.classList.remove('hidden');
    el.errorMsg.textContent = msg.message || '未知错误';

    const alt = state.engines.find((e) => e.id !== state.settings.activeEngineId);
    if (alt) {
      el.btnSwitchBing.dataset.fallbackId = alt.id;
      el.btnSwitchBing.textContent = `切至 ${alt.name}`;
      el.btnSwitchBing.classList.remove('hidden');
    } else {
      el.btnSwitchBing.classList.add('hidden');
    }
    scheduleMiniResize();
  }

  function clearResult() {
    stopSpeak(true);
    state.isLoading = false;
    state.currentTranslation = '';
    state.currentSourceText = '';
    el.resultCard.classList.remove('loading');
    el.streamCaret.classList.add('hidden');
    el.errorBox.classList.add('hidden');
    el.resultScroll.classList.add('hidden');
    el.sourceBubble.classList.add('hidden');
    el.emptyState.classList.remove('hidden');
    scheduleMiniResize();
  }

  function handleCapturedText(msg) {
    state.rawCapturedText = msg.rawText || '';
    state.cleanedCapturedText = msg.cleanedText || '';
    state.currentSourceText = state.cleanedCapturedText;
    state.wasPdfCleaned = Boolean(msg.wasCleaned);
    state.showingRawText = false;
    state.pdfStats = {
      lineBreaks: msg.fixedLineBreaks || 0,
      hyphens: msg.fixedHyphens || 0,
      ligatures: msg.fixedLigatures || 0
    };

    el.sourceBubbleText.textContent = state.cleanedCapturedText;
    el.sourceBubble.classList.remove('hidden');

    const triggerLabels = { selection: '划词', clipboard: '剪贴板', hotkey: 'Alt+Q' };
    el.triggerChip.textContent = triggerLabels[msg.trigger] || '捕获';
    el.triggerChip.classList.remove('hidden');

    if (state.wasPdfCleaned) {
      const parts = [];
      if (state.pdfStats.lineBreaks > 0) parts.push(`${state.pdfStats.lineBreaks} 断行`);
      if (state.pdfStats.hyphens > 0) parts.push(`${state.pdfStats.hyphens} 连字符`);
      if (state.pdfStats.ligatures > 0) parts.push(`${state.pdfStats.ligatures} 连字`);
      el.pdfChipText.textContent = parts.length ? `PDF 修复 (${parts.join(' · ')})` : 'PDF 已优化';
      el.pdfCleanedChip.classList.remove('hidden', 'raw-mode');
    } else {
      el.pdfCleanedChip.classList.add('hidden');
    }
  }

  let miniResizeFrame = null;
  function scheduleMiniResize() {
    if (state.settings.windowMode !== 'mini') return;
    if (miniResizeFrame) cancelAnimationFrame(miniResizeFrame);
    miniResizeFrame = requestAnimationFrame(() => {
      const contentH = el.resultScroll.classList.contains('hidden')
        ? 56
        : Math.max(54, el.resultText.getBoundingClientRect().height + 28);
      const totalH = Math.min(260, Math.max(112, Math.ceil(36 + 14 + contentH)));
      postHost({ type: 'resizeMini', height: totalH });
    });
  }

  function autoSizeComposer() {
    el.sourceInput.style.height = 'auto';
    el.sourceInput.style.height = Math.min(120, Math.max(36, el.sourceInput.scrollHeight)) + 'px';
  }

  // =========================================================================
  // UI Helpers & Event Bindings
  // =========================================================================

  function closePopovers() {
    el.engineMenu.classList.remove('open');
    el.langMenu.classList.remove('open');
    el.miniEngineMenu.classList.remove('open');
  }

  const SETTINGS_TAB_META = {
    appearance: {
      title: '外观与字体',
      subtitle: '界面保持系统原生字体，正文支持中英独立选字与主题切换'
    },
    engines: {
      title: '翻译引擎与隐私',
      subtitle: '隐私保护锁、Azure / 腾讯云官方 API 及本地 Ollama / 大模型'
    },
    glossary: {
      title: '领域与专业术语库',
      subtitle: '学科锚定、暖通/工程术语表干预及 AI 自动提取入库'
    },
    speech: {
      title: '朗读语音与热键',
      subtitle: 'Azure 晓晓神经语音、纯离线 CPU MeloTTS 及全局朗读快捷键'
    },
    shortcuts: {
      title: '快捷键一览',
      subtitle: '随时使用全局热键划词翻译、朗读译文或切换迷你条'
    }
  };

  function switchSettingsTab(tab) {
    const valid = SETTINGS_TAB_META[tab] ? tab : 'appearance';
    if (valid !== 'speech') stopRecordingSpeakHotkey();
    state.activeSettingsTab = valid;

    el.settingsNav.querySelectorAll('[data-settings-tab]').forEach((btn) => {
      btn.classList.toggle('active', btn.getAttribute('data-settings-tab') === valid);
    });
    document.querySelectorAll('[data-settings-pane]').forEach((pane) => {
      pane.classList.toggle('hidden', pane.getAttribute('data-settings-pane') !== valid);
    });

    const meta = SETTINGS_TAB_META[valid];
    el.settingsPaneTitle.textContent = meta.title;
    el.settingsPaneSubtitle.textContent = meta.subtitle;
    if (el.drawerBody) el.drawerBody.scrollTop = 0;
  }

  function openSettings(tab) {
    closePopovers();
    state.draftProviders = JSON.parse(JSON.stringify(state.settings.llmProviders || []));
    state.fontSearchQuery = '';
    el.fontSearchInput.value = '';

    el.azureApiKeyInput.value = (state.settings.azure && state.settings.azure.apiKey) || '';
    el.azureRegionInput.value = (state.settings.azure && state.settings.azure.region) || 'global';
    el.azureTestMsg.classList.add('hidden');

    el.tencentSecretIdInput.value = (state.settings.tencent && state.settings.tencent.secretId) || '';
    el.tencentSecretKeyInput.value = (state.settings.tencent && state.settings.tencent.secretKey) || '';
    el.tencentRegionInput.value = (state.settings.tencent && state.settings.tencent.region) || 'ap-beijing';
    el.tencentTestMsg.classList.add('hidden');

    el.ttsModelPathInput.value = state.settings.ttsModelPath || (state.ttsStatus && state.ttsStatus.resolvedModelPath) || '';

    const sp = state.settings.azureSpeech || {};
    el.azureSpeechKeyInput.value = sp.apiKey || '';
    el.azureSpeechRegionInput.value = sp.region || 'eastasia';
    const voiceCombo = `${sp.voice || 'zh-CN-XiaoxiaoMultilingualNeural'}|${sp.style || 'default'}`;
    if (Array.from(el.azureSpeechVoiceSelect.options).some((o) => o.value === voiceCombo)) {
      el.azureSpeechVoiceSelect.value = voiceCombo;
    } else {
      el.azureSpeechVoiceSelect.value = 'zh-CN-XiaoxiaoMultilingualNeural|default';
    }
    el.azureSpeechTestMsg.classList.add('hidden');

    el.customDomainInput.value = state.settings.customDomainDescription || '';
    const tai = state.settings.terminologyAi || {};
    el.termAiUrlInput.value = tai.baseUrl || 'https://api.deepseek.com/v1';
    el.termAiKeyInput.value = tai.apiKey || '';
    el.termAiModelInput.value = tai.model || 'deepseek-chat';
    el.termAiTestMsg.classList.add('hidden');
    el.termExtractMsg.classList.add('hidden');
    el.glossarySearchInput.value = '';
    state.glossarySearchQuery = '';

    renderFontList();
    renderProviderList();
    renderSettingsControls();
    switchSettingsTab(tab || state.activeSettingsTab || 'appearance');
    el.settingsBackdrop.classList.remove('hidden');
  }

  function closeSettings() {
    stopRecordingSpeakHotkey();
    el.settingsBackdrop.classList.add('hidden');
  }

  function showToast(message, kind = 'info') {
    el.toast.textContent = message;
    el.toast.className = `toast ${kind}`;
    clearTimeout(state.toastTimer);
    state.toastTimer = setTimeout(() => el.toast.classList.add('hidden'), 2200);
  }

  function copyCurrentTranslation() {
    if (!state.currentTranslation) return;
    postHost({ type: 'copyText', text: state.currentTranslation });
    if (!hasHost && navigator.clipboard) {
      navigator.clipboard.writeText(state.currentTranslation).catch(() => {});
    }
    el.btnCopyResult.classList.add('copied');
    el.copyBtnText.textContent = '已复制';
    clearTimeout(state.copyTimer);
    state.copyTimer = setTimeout(() => {
      el.btnCopyResult.classList.remove('copied');
      el.copyBtnText.textContent = '复制译文';
    }, 1500);
    if (state.settings.windowMode === 'mini') showToast('已复制译文', 'success');
  }

  function formatLangTag(code) {
    if (!code || code === 'auto') return 'AUTO';
    if (code.toLowerCase().startsWith('zh')) return 'ZH';
    return code.slice(0, 2).toUpperCase();
  }

  function escapeHtml(str) {
    return String(str).replace(/[&<>"']/g, (m) => ({
      '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;'
    }[m]));
  }
  function escapeAttr(str) { return escapeHtml(str); }

  // 8-Direction Window Edge & Corner Resize Handles
  document.querySelectorAll('[data-resize]').forEach((handle) => {
    handle.addEventListener('mousedown', (e) => {
      if (e.button !== 0) return;
      e.preventDefault();
      e.stopPropagation();
      postHost({ type: 'resizeStart', edge: handle.getAttribute('data-resize') });
    });
  });

  // Native Window Dragging & Double-Click Maximize
  [el.panelDragArea, el.miniDragArea].forEach((area) => {
    area.addEventListener('mousedown', (e) => {
      if (e.button !== 0 || e.target.closest('button')) return;
      postHost({ type: 'dragStart' });
    });
    area.addEventListener('dblclick', (e) => {
      if (e.target.closest('button')) return;
      postHost({ type: 'toggleMaximize' });
    });
  });

  // Topbar & Mini Controls
  el.btnDock.addEventListener('click', () => {
    const nextSide = state.settings.dockSide === 'right' ? 'none' : 'right';
    postHost({ type: 'dockWindow', side: nextSide });
  });
  el.btnToggleMode.addEventListener('click', () => postHost({ type: 'toggleMode' }));
  el.btnMiniExpand.addEventListener('click', () => postHost({ type: 'toggleMode' }));
  el.btnMaximize.addEventListener('click', () => postHost({ type: 'toggleMaximize' }));

  const togglePin = () => updateSettings({ alwaysOnTop: !state.settings.alwaysOnTop });
  el.btnPin.addEventListener('click', togglePin);
  el.btnMiniPin.addEventListener('click', togglePin);

  el.btnSettings.addEventListener('click', () => openSettings());
  el.btnCloseSettings.addEventListener('click', closeSettings);
  el.settingsNav.querySelectorAll('[data-settings-tab]').forEach((btn) => {
    btn.addEventListener('click', () => {
      switchSettingsTab(btn.getAttribute('data-settings-tab'));
    });
  });
  el.settingsBackdrop.addEventListener('click', (e) => {
    if (e.target === el.settingsBackdrop) closeSettings();
  });

  const handleClose = () => postHost({ type: 'windowAction', action: 'close' });
  el.btnClose.addEventListener('click', handleClose);
  el.btnMiniClose.addEventListener('click', handleClose);

  // Capture Toggles
  const toggleAuto = () => updateSettings({ autoSelectEnabled: !state.settings.autoSelectEnabled });
  const toggleClip = () => updateSettings({ clipboardWatchEnabled: !state.settings.clipboardWatchEnabled });
  const togglePdf = () => updateSettings({ pdfCleanEnabled: !state.settings.pdfCleanEnabled });
  const toggleAutoSpeak = () => {
    const next = !state.settings.autoSpeakEnabled;
    updateSettings({ autoSpeakEnabled: next });
    showToast(next ? '已开启翻译后自动朗读' : '已关闭翻译后自动朗读', 'info');
  };

  el.toggleAutoSelect.addEventListener('click', toggleAuto);
  el.btnMiniAutoSelect.addEventListener('click', toggleAuto);
  el.toggleClipboard.addEventListener('click', toggleClip);
  el.btnMiniClipboard.addEventListener('click', toggleClip);
  el.togglePdfClean.addEventListener('click', togglePdf);
  el.toggleAutoSpeak.addEventListener('click', toggleAutoSpeak);

  // Popovers
  el.btnEnginePicker.addEventListener('click', (e) => {
    e.stopPropagation();
    const open = !el.engineMenu.classList.contains('open');
    closePopovers();
    if (open) el.engineMenu.classList.add('open');
  });

  el.btnMiniEngine.addEventListener('click', (e) => {
    e.stopPropagation();
    const open = !el.miniEngineMenu.classList.contains('open');
    closePopovers();
    if (open) el.miniEngineMenu.classList.add('open');
  });

  el.btnLangPicker.addEventListener('click', (e) => {
    e.stopPropagation();
    const open = !el.langMenu.classList.contains('open');
    closePopovers();
    if (open) el.langMenu.classList.add('open');
  });

  document.addEventListener('click', () => closePopovers());

  // Composer Input
  el.sourceInput.addEventListener('input', autoSizeComposer);
  el.sourceInput.addEventListener('keydown', (e) => {
    if (e.key === 'Enter' && !e.shiftKey) {
      e.preventDefault();
      submitComposerText();
    }
  });
  el.btnSendTranslate.addEventListener('click', submitComposerText);

  // Source Bubble Controls
  el.btnEditSource.addEventListener('click', () => {
    el.sourceInput.value = state.currentSourceText;
    autoSizeComposer();
    el.sourceInput.focus();
  });

  el.btnCollapseSource.addEventListener('click', () => {
    updateSettings({ sourceCollapsed: !state.settings.sourceCollapsed });
  });

  el.pdfCleanedChip.addEventListener('click', () => {
    if (!state.wasPdfCleaned) return;
    state.showingRawText = !state.showingRawText;
    const text = state.showingRawText ? state.rawCapturedText : state.cleanedCapturedText;
    state.currentSourceText = text;
    el.sourceBubbleText.textContent = text;
    el.pdfCleanedChip.classList.toggle('raw-mode', state.showingRawText);
    el.pdfChipText.textContent = state.showingRawText ? '查看原始文本' : 'PDF 已优化';
    retranslateCurrent();
  });

  // Response Action Controls
  el.btnSpeakSource.addEventListener('click', () => startSpeak('source', state.currentSourceText));
  el.btnSpeakResult.addEventListener('click', () => startSpeak('result', state.currentTranslation));
  el.btnMiniSpeak.addEventListener('click', () => startSpeak('result', state.currentTranslation));
  el.btnExtractTerms.addEventListener('click', () => {
    if (state.extractingTerms) return;
    const text = (state.currentSourceText || '').trim();
    if (!text) {
      showToast('当前没有可提取术语的原文', 'info');
      return;
    }
    state.extractingTerms = true;
    el.btnExtractTerms.classList.add('speaking');
    el.extractBtnText.textContent = '整理中…';
    postHost({ type: 'extractTermsAi', text, origin: 'stream', retranslateAfter: true });
  });
  el.btnClearSource.addEventListener('click', clearResult);
  el.btnFontDown.addEventListener('click', () => updateSettings({ fontSize: Math.max(12, state.settings.fontSize - 1) }));
  el.btnFontUp.addEventListener('click', () => updateSettings({ fontSize: Math.min(24, state.settings.fontSize + 1) }));
  el.btnRetranslate.addEventListener('click', () => retranslateCurrent());
  el.btnCopyResult.addEventListener('click', copyCurrentTranslation);
  el.btnMiniCopy.addEventListener('click', copyCurrentTranslation);
  el.btnRetry.addEventListener('click', () => retranslateCurrent());
  el.btnSwitchBing.addEventListener('click', () => {
    const targetId = el.btnSwitchBing.dataset.fallbackId;
    if (!targetId) return;
    updateSettings({ activeEngineId: targetId });
    retranslateCurrent(targetId);
  });

  // Settings — Separate ZH / EN Body Font Tabs
  el.fontTabBar.querySelectorAll('[data-font-tab]').forEach((btn) => {
    btn.addEventListener('click', () => {
      state.activeFontTab = btn.getAttribute('data-font-tab') || 'zh';
      state.fontSearchQuery = '';
      el.fontSearchInput.value = '';
      renderSettingsControls();
      renderFontList();
    });
  });

  el.btnResetFont.addEventListener('click', () => {
    const isZh = state.activeFontTab === 'zh';
    updateSettings(isZh ? { chineseFontFamily: '' } : { englishFontFamily: '' });
    renderFontList();
    showToast(isZh ? '已恢复默认中文字体' : '已恢复默认英文字体', 'success');
  });

  el.fontSearchInput.addEventListener('input', () => {
    state.fontSearchQuery = el.fontSearchInput.value;
    renderFontList();
  });

  el.fontSearchInput.addEventListener('keydown', (e) => {
    if (e.key === 'Enter' && el.fontSearchInput.value.trim()) {
      const raw = el.fontSearchInput.value.trim();
      const css = raw.includes('"') || raw.includes(',') ? raw : `"${raw}"`;
      const patch = state.activeFontTab === 'zh'
        ? { chineseFontFamily: css }
        : { englishFontFamily: css };
      updateSettings(patch);
      renderFontList();
      showToast(`已设置${state.activeFontTab === 'zh' ? '中文' : '英文'}正文字体：${raw}`, 'success');
    }
  });

  // Settings — Theme, Font Size, Dock, Privacy
  el.themeSegmented.querySelectorAll('button').forEach((btn) => {
    btn.addEventListener('click', () => {
      updateSettings({ theme: btn.getAttribute('data-theme') || 'dark' });
    });
  });

  el.fontSizeSlider.addEventListener('input', () => {
    const size = Number(el.fontSizeSlider.value);
    el.fontSizeValue.textContent = String(size);
    updateSettings({ fontSize: size });
  });

  el.dockSegmented.querySelectorAll('button').forEach((btn) => {
    btn.addEventListener('click', () => {
      postHost({ type: 'dockWindow', side: btn.getAttribute('data-dock') });
    });
  });

  el.chkMinimizeTray.addEventListener('change', () => {
    updateSettings({ minimizeToTrayOnClose: el.chkMinimizeTray.checked });
  });

  el.chkPrivacyLock.addEventListener('change', () => {
    updateSettings({ privacyLockEnabled: el.chkPrivacyLock.checked });
  });

  // Settings — Pure-Offline TTS Controls
  el.ttsEngineSegmented.querySelectorAll('button').forEach((btn) => {
    btn.addEventListener('click', () => {
      const engine = btn.getAttribute('data-tts-engine') || 'melo';
      state.tts.notifiedFallback = false;
      updateSettings({ ttsEngine: engine });
    });
  });

  el.ttsSpeedSlider.addEventListener('input', () => {
    const speed = Number(el.ttsSpeedSlider.value);
    el.ttsSpeedValue.textContent = speed.toFixed(2);
    updateSettings({ ttsSpeed: speed });
  });

  el.chkTtsSkipBrackets.addEventListener('change', () => {
    updateSettings({ ttsSkipBrackets: el.chkTtsSkipBrackets.checked });
  });

  el.chkAutoSpeak.addEventListener('change', () => {
    updateSettings({ autoSpeakEnabled: el.chkAutoSpeak.checked });
  });

  el.btnBrowseTtsModel.addEventListener('click', () => {
    postHost({ type: 'browseTtsModel' });
  });

  el.btnSaveTtsPath.addEventListener('click', () => {
    const path = el.ttsModelPathInput.value.trim();
    state.tts.notifiedFallback = false;
    updateSettings({ ttsModelPath: path });
    showToast('已更新本地语音模型路径', 'success');
  });

  el.btnResetTtsPath.addEventListener('click', () => {
    el.ttsModelPathInput.value = '';
    state.tts.notifiedFallback = false;
    updateSettings({ ttsModelPath: '' });
    showToast('已恢复自动查找本地语音模型', 'info');
  });

  el.btnTestTts.addEventListener('click', () => {
    startSpeak('test', '我们提出了一种全新的 Transformer 架构，能够在长程科学基准测试中显著提升建模精度。');
  });

  function readAzureSpeechForm() {
    const [voice, style] = (el.azureSpeechVoiceSelect.value || 'zh-CN-XiaoxiaoMultilingualNeural|default').split('|');
    return {
      apiKey: el.azureSpeechKeyInput.value.trim(),
      region: el.azureSpeechRegionInput.value.trim() || 'eastasia',
      voice: voice || 'zh-CN-XiaoxiaoMultilingualNeural',
      style: style || 'default'
    };
  }

  el.azureSpeechVoiceSelect.addEventListener('change', () => {
    const form = readAzureSpeechForm();
    if (form.apiKey) {
      postHost({ type: 'saveAzureSpeech', ...form, selectEngine: state.settings.ttsEngine === 'azure' });
    }
  });

  el.btnTestAzureSpeech.addEventListener('click', () => {
    const form = readAzureSpeechForm();
    if (!form.apiKey) {
      el.azureSpeechTestMsg.className = 'provider-test-msg err';
      el.azureSpeechTestMsg.textContent = '请先粘贴 Azure 语音资源 (Speech) 的密钥 KEY 1';
      return;
    }
    el.azureSpeechTestMsg.className = 'provider-test-msg';
    el.azureSpeechTestMsg.textContent = '正在测试 Azure Speech 晓晓连接…';
    postHost({ type: 'testAzureSpeech', ...form });
  });

  el.btnSaveUseAzureSpeech.addEventListener('click', () => {
    const form = readAzureSpeechForm();
    if (!form.apiKey) {
      el.azureSpeechTestMsg.className = 'provider-test-msg err';
      el.azureSpeechTestMsg.textContent = '请先粘贴 Azure 语音资源 (Speech) 的密钥 KEY 1';
      return;
    }
    postHost({ type: 'saveAzureSpeech', ...form, selectEngine: true });
  });

  el.btnTestAzureSpeak.addEventListener('click', () => {
    if (state.tts.status !== 'idle' && state.tts.target === 'test') {
      stopSpeak(true);
      return;
    }
    const form = readAzureSpeechForm();
    if (!form.apiKey) {
      el.azureSpeechTestMsg.className = 'provider-test-msg err';
      el.azureSpeechTestMsg.textContent = '请先填写密钥 KEY 1 再试听晓晓';
      return;
    }
    postHost({ type: 'saveAzureSpeech', ...form, selectEngine: true });
    state.settings.ttsEngine = 'azure';
    startSpeak('test', '支持 iPhone 与 iPad 免费下载；我们提出了一种全新的 Transformer 架构，显著提升了长程建模精度。');
  });

  el.btnClearAzureSpeech.addEventListener('click', () => {
    el.azureSpeechKeyInput.value = '';
    el.azureSpeechRegionInput.value = 'eastasia';
    el.azureSpeechTestMsg.classList.add('hidden');
    postHost({ type: 'saveAzureSpeech', apiKey: '', region: 'eastasia', voice: 'zh-CN-XiaoxiaoMultilingualNeural', style: 'default', selectEngine: false });
  });

  // Settings — Domain & AI Terminology Glossary
  el.translationDomainSelect.addEventListener('change', () => {
    updateSettings({ translationDomain: el.translationDomainSelect.value });
  });

  el.customDomainInput.addEventListener('change', () => {
    updateSettings({ customDomainDescription: el.customDomainInput.value.trim() });
  });

  el.chkGlossaryEnabled.addEventListener('change', () => {
    updateSettings({ glossaryEnabled: el.chkGlossaryEnabled.checked });
  });

  const TERM_AI_PRESETS = {
    deepseek: { baseUrl: 'https://api.deepseek.com/v1', model: 'deepseek-chat' },
    openai: { baseUrl: 'https://api.openai.com/v1', model: 'gpt-4o-mini' },
    gemini: { baseUrl: 'https://generativelanguage.googleapis.com/v1beta/openai', model: 'gemini-2.5-flash' },
    siliconflow: { baseUrl: 'https://api.siliconflow.cn/v1', model: 'Qwen/Qwen2.5-7B-Instruct' },
    ollama: { baseUrl: 'http://localhost:11434/v1', model: 'demonbyron/HY-MT1.5-7B' }
  };

  document.querySelectorAll('[data-term-preset]').forEach((chip) => {
    chip.addEventListener('click', () => {
      const p = TERM_AI_PRESETS[chip.getAttribute('data-term-preset')];
      if (!p) return;
      el.termAiUrlInput.value = p.baseUrl;
      el.termAiModelInput.value = p.model;
      el.termAiTestMsg.classList.add('hidden');
    });
  });

  function readTermAiForm() {
    return {
      mode: 'custom',
      providerId: '',
      baseUrl: el.termAiUrlInput.value.trim(),
      apiKey: el.termAiKeyInput.value.trim(),
      model: el.termAiModelInput.value.trim()
    };
  }

  el.btnSaveTermAi.addEventListener('click', () => {
    const form = readTermAiForm();
    if (!form.baseUrl || !form.model) {
      el.termAiTestMsg.className = 'provider-test-msg err';
      el.termAiTestMsg.textContent = '请填写 Base URL 和模型名称';
      return;
    }
    postHost({ type: 'saveTerminologyAi', ...form });
  });

  el.btnTestTermAi.addEventListener('click', () => {
    const form = readTermAiForm();
    if (!form.baseUrl || !form.model) {
      el.termAiTestMsg.className = 'provider-test-msg err';
      el.termAiTestMsg.textContent = '请先填写 Base URL 和模型名称';
      return;
    }
    el.termAiTestMsg.className = 'provider-test-msg';
    el.termAiTestMsg.textContent = '正在测试 AI 术语提取接口…';
    postHost({ type: 'testTerminologyAi', ...form });
  });

  el.btnUseCurrentTextForExtract.addEventListener('click', () => {
    if (!state.currentSourceText) {
      showToast('当前还没有翻译原文', 'info');
      return;
    }
    el.termExtractInput.value = state.currentSourceText;
  });

  el.btnRunAiExtract.addEventListener('click', () => {
    if (state.extractingTerms) return;
    const text = el.termExtractInput.value.trim();
    if (!text) {
      el.termExtractMsg.className = 'provider-test-msg err';
      el.termExtractMsg.textContent = '请先粘贴论文段落，或输入你想整理术语的研究主题';
      return;
    }
    const form = readTermAiForm();
    state.extractingTerms = true;
    el.btnRunAiExtract.textContent = 'AI 整理中…';
    el.termExtractMsg.className = 'provider-test-msg';
    el.termExtractMsg.textContent = '正在调用 AI 提取权威术语并准备写入术语库…';
    postHost({ type: 'extractTermsAi', text, origin: 'settings', retranslateAfter: false, ...form });
  });

  el.btnImportHvac.addEventListener('click', () => {
    postHost({ type: 'importHvacPreset' });
  });

  el.btnToggleBulkGlossary.addEventListener('click', () => {
    el.bulkGlossaryBox.classList.toggle('hidden');
  });

  el.btnCancelBulkGlossary.addEventListener('click', () => {
    el.bulkGlossaryBox.classList.add('hidden');
  });

  el.btnApplyBulkGlossary.addEventListener('click', () => {
    const rawText = el.bulkGlossaryInput.value.trim();
    if (!rawText) return;
    postHost({ type: 'importBulkGlossary', rawText });
    el.bulkGlossaryInput.value = '';
    el.bulkGlossaryBox.classList.add('hidden');
  });

  el.btnClearGlossary.addEventListener('click', () => {
    if (!state.settings.glossary || state.settings.glossary.length === 0) return;
    state.settings.glossary = [];
    postHost({ type: 'saveGlossary', entries: [] });
    renderGlossarySettings();
    showToast('已清空术语库', 'info');
  });

  const addSingleTerm = () => {
    const src = el.newTermSourceInput.value.trim();
    const tgt = el.newTermTargetInput.value.trim();
    if (!src || !tgt) {
      showToast('请同时填写英文术语与中文标准译法', 'error');
      return;
    }
    if (!Array.isArray(state.settings.glossary)) state.settings.glossary = [];
    const existing = state.settings.glossary.find((g) => g.source.toLowerCase() === src.toLowerCase());
    if (existing) {
      existing.target = tgt;
      existing.enabled = true;
    } else {
      state.settings.glossary.unshift({ source: src, target: tgt, note: '自定义', enabled: true });
    }
    el.newTermSourceInput.value = '';
    el.newTermTargetInput.value = '';
    postHost({ type: 'saveGlossary', entries: state.settings.glossary });
    renderGlossarySettings();
    showToast(`已保存术语：${src} → ${tgt}`, 'success');
  };

  el.btnAddSingleTerm.addEventListener('click', addSingleTerm);
  el.newTermTargetInput.addEventListener('keydown', (e) => {
    if (e.key === 'Enter') {
      e.preventDefault();
      addSingleTerm();
    }
  });

  el.glossarySearchInput.addEventListener('input', () => {
    state.glossarySearchQuery = el.glossarySearchInput.value;
    renderGlossaryList();
  });

  el.btnRecordSpeakHotkey.addEventListener('click', (e) => {
    e.stopPropagation();
    if (state.recordingSpeakHotkey) stopRecordingSpeakHotkey();
    else startRecordingSpeakHotkey();
  });

  el.btnClearSpeakHotkey.addEventListener('click', () => {
    state.recordingSpeakHotkey = false;
    state.settings.speakHotkey = '';
    postHost({ type: 'setSpeakHotkey', hotkey: '' });
    renderSpeakHotkey();
  });

  // Azure Official Actions
  el.btnTestAzure.addEventListener('click', () => {
    const apiKey = el.azureApiKeyInput.value.trim();
    const region = el.azureRegionInput.value.trim() || 'global';
    if (!apiKey) {
      el.azureTestMsg.className = 'provider-test-msg err';
      el.azureTestMsg.textContent = '请先粘贴 Azure 的密钥 (KEY 1)';
      return;
    }
    el.azureTestMsg.className = 'provider-test-msg';
    el.azureTestMsg.textContent = '正在测试 Azure 官方无痕连接…';
    postHost({ type: 'testAzure', apiKey, region });
  });

  el.btnSaveUseAzure.addEventListener('click', () => {
    const apiKey = el.azureApiKeyInput.value.trim();
    const region = el.azureRegionInput.value.trim() || 'global';
    if (!apiKey) {
      el.azureTestMsg.className = 'provider-test-msg err';
      el.azureTestMsg.textContent = '请先粘贴 Azure 的密钥 (KEY 1)';
      return;
    }
    postHost({ type: 'saveAzure', apiKey, region, selectEngine: true });
    closeSettings();
    retranslateCurrent('azure');
  });

  el.btnClearAzure.addEventListener('click', () => {
    el.azureApiKeyInput.value = '';
    el.azureRegionInput.value = 'global';
    el.azureTestMsg.classList.add('hidden');
    postHost({ type: 'saveAzure', apiKey: '', region: 'global', selectEngine: false });
  });

  // Tencent Cloud TMT Official Actions
  el.btnTestTencent.addEventListener('click', () => {
    const secretId = el.tencentSecretIdInput.value.trim();
    const secretKey = el.tencentSecretKeyInput.value.trim();
    const region = el.tencentRegionInput.value.trim() || 'ap-beijing';
    if (!secretId || !secretKey) {
      el.tencentTestMsg.className = 'provider-test-msg err';
      el.tencentTestMsg.textContent = '请先填写腾讯云的 SecretId 和 SecretKey';
      return;
    }
    el.tencentTestMsg.className = 'provider-test-msg';
    el.tencentTestMsg.textContent = '正在测试腾讯云 TMT 连接…';
    postHost({ type: 'testTencent', secretId, secretKey, region });
  });

  el.btnSaveUseTencent.addEventListener('click', () => {
    const secretId = el.tencentSecretIdInput.value.trim();
    const secretKey = el.tencentSecretKeyInput.value.trim();
    const region = el.tencentRegionInput.value.trim() || 'ap-beijing';
    if (!secretId || !secretKey) {
      el.tencentTestMsg.className = 'provider-test-msg err';
      el.tencentTestMsg.textContent = '请先填写腾讯云的 SecretId 和 SecretKey';
      return;
    }
    postHost({ type: 'saveTencent', secretId, secretKey, region, selectEngine: true });
    closeSettings();
    retranslateCurrent('tencent');
  });

  el.btnClearTencent.addEventListener('click', () => {
    el.tencentSecretIdInput.value = '';
    el.tencentSecretKeyInput.value = '';
    el.tencentRegionInput.value = 'ap-beijing';
    el.tencentTestMsg.classList.add('hidden');
    postHost({ type: 'saveTencent', secretId: '', secretKey: '', region: 'ap-beijing', selectEngine: false });
  });

  document.querySelectorAll('.preset-chip').forEach((chip) => {
    chip.addEventListener('click', () => {
      const key = chip.getAttribute('data-preset');
      const preset = LLM_PRESETS[key] || LLM_PRESETS.custom;
      state.draftProviders.push({
        id: 'llm_' + Math.random().toString(36).slice(2, 8),
        name: preset.name,
        baseUrl: preset.baseUrl,
        apiKey: '',
        model: preset.model,
        promptPreset: preset.promptPreset,
        customPrompt: '',
        temperature: preset.temperature
      });
      renderProviderList();
    });
  });

  el.btnExitApp.addEventListener('click', () => {
    postHost({ type: 'windowAction', action: 'exit' });
  });

  document.addEventListener('keydown', (e) => {
    if (state.recordingSpeakHotkey) {
      e.preventDefault();
      e.stopPropagation();

      if (e.key === 'Escape') {
        stopRecordingSpeakHotkey();
        return;
      }

      if (e.key === 'Control' || e.key === 'Alt' || e.key === 'Shift' || e.key === 'Meta') {
        return;
      }

      const keyToken = mapEventCodeToKeyToken(e);
      if (!keyToken) {
        showToast('不支持该按键，请使用字母、数字或 F1–F12', 'error');
        return;
      }

      const isFuncKey = /^F([1-9]|1[0-2])$/.test(keyToken);
      const parts = [];
      if (e.ctrlKey) parts.push('Ctrl');
      if (e.altKey) parts.push('Alt');
      if (e.shiftKey) parts.push('Shift');
      if (e.metaKey) parts.push('Win');

      if (parts.length === 0 && !isFuncKey) {
        showToast('全局快捷键需搭配 Alt / Ctrl / Shift，或直接按 F1–F12', 'error');
        return;
      }

      parts.push(keyToken);
      const combo = parts.join('+');
      state.recordingSpeakHotkey = false;
      state.settings.speakHotkey = combo;
      if (hasHost) {
        postHost({ type: 'setSpeakHotkey', hotkey: combo });
      } else {
        showToast(`朗读快捷键已设为 ${combo}`, 'success');
      }
      renderSpeakHotkey();
      return;
    }

    if (e.key === 'Escape') {
      if (!el.settingsBackdrop.classList.contains('hidden')) closeSettings();
      else closePopovers();
    } else if (e.ctrlKey && e.shiftKey && (e.key === 'C' || e.key === 'c')) {
      e.preventDefault();
      copyCurrentTranslation();
    }
  });

  // =========================================================================
  // Host Bridge
  // =========================================================================

  if (hasHost) {
    window.chrome.webview.addEventListener('message', (event) => {
      const msg = event.data;
      if (!msg || typeof msg !== 'object') return;

      switch (msg.type) {
        case 'initState':
          if (msg.settings) state.settings = msg.settings;
          if (msg.engines) state.engines = msg.engines;
          if (msg.languages) state.languages = msg.languages;
          if (Array.isArray(msg.systemFonts)) state.systemFonts = msg.systemFonts;
          if (msg.ttsStatus) state.ttsStatus = msg.ttsStatus;
          if (msg.speakHotkeyStatus) state.speakHotkeyStatus = msg.speakHotkeyStatus;
          renderAll();
          break;

        case 'settingsUpdated':
          if (msg.settings) state.settings = msg.settings;
          if (msg.engines) state.engines = msg.engines;
          if (msg.ttsStatus) {
            state.ttsStatus = msg.ttsStatus;
            if (!el.settingsBackdrop.classList.contains('hidden')) {
              el.ttsModelPathInput.value = state.settings.ttsModelPath || state.ttsStatus.resolvedModelPath || '';
            }
          }
          if (msg.speakHotkeyStatus) state.speakHotkeyStatus = msg.speakHotkeyStatus;
          renderAll();
          break;

        case 'hotkeySpeak':
          handleHotkeySpeakTrigger();
          break;

        case 'ttsChunk':
          handleTtsChunk(msg);
          break;

        case 'ttsSynthesisComplete':
          if (msg.requestId === state.tts.requestId) {
            state.tts.synthesisDone = true;
            maybeFinishTts(msg.requestId);
          }
          break;

        case 'ttsFallbackSystem':
          speakWithSystemFallback(msg.requestId, msg.target, msg.text, msg.reason, msg.chunks);
          break;

        case 'ttsError':
          if (msg.requestId === state.tts.requestId) {
            stopSpeak(false);
            showToast(msg.message || '朗读失败', 'error');
          }
          break;

        case 'windowStateChanged':
          document.body.classList.toggle('maximized', Boolean(msg.isMaximized));
          el.btnMaximize.classList.toggle('active', Boolean(msg.isMaximized));
          break;

        case 'capturedText':
          handleCapturedText(msg);
          break;

        case 'translateStart':
          showResultLoading(msg);
          break;

        case 'translateDelta':
          appendDelta(msg);
          break;

        case 'translateComplete':
          showResultComplete(msg);
          break;

        case 'translateError':
          showResultError(msg);
          break;

        case 'translateClear':
          clearResult();
          break;

        case 'azureTestResult':
          el.azureTestMsg.className = `provider-test-msg ${msg.ok ? 'ok' : 'err'}`;
          el.azureTestMsg.textContent = msg.message;
          break;

        case 'azureSpeechTestResult':
          el.azureSpeechTestMsg.className = `provider-test-msg ${msg.ok ? 'ok' : 'err'}`;
          el.azureSpeechTestMsg.textContent = msg.message;
          break;

        case 'terminologyAiTestResult':
          el.termAiTestMsg.className = `provider-test-msg ${msg.ok ? 'ok' : 'err'}`;
          el.termAiTestMsg.textContent = msg.message;
          break;

        case 'extractTermsResult': {
          state.extractingTerms = false;
          el.btnExtractTerms.classList.remove('speaking');
          el.extractBtnText.textContent = '提术语';
          el.btnRunAiExtract.textContent = 'AI 自动整理并入库';

          if (!msg.ok) {
            if (msg.origin === 'settings') {
              el.termExtractMsg.className = 'provider-test-msg err';
              el.termExtractMsg.textContent = msg.message || 'AI 术语整理失败';
            } else {
              showToast(msg.message || 'AI 术语提取失败（请先在设置中配置 AI 术语接口）', 'error');
            }
            break;
          }

          const sample = (msg.extracted || []).slice(0, 4).map((t) => `${t.source}→${t.target}`).join('、');
          const summary = msg.addedCount > 0
            ? `AI 已自动入库 ${msg.addedCount} 条新术语（库内共 ${msg.totalCount} 条）：${sample}`
            : `AI 识别到 ${(msg.extracted || []).length} 条术语，均已在库中（共 ${msg.totalCount} 条）`;

          if (msg.origin === 'settings') {
            el.termExtractMsg.className = 'provider-test-msg ok';
            el.termExtractMsg.textContent = summary;
          } else {
            showToast(msg.addedCount > 0 ? `已入库 ${msg.addedCount} 条新术语，正在用新词库重译…` : '相关术语已在库中', 'success');
            if (msg.retranslateAfter && msg.addedCount > 0) {
              retranslateCurrent();
            }
          }
          break;
        }

        case 'tencentTestResult':
          el.tencentTestMsg.className = `provider-test-msg ${msg.ok ? 'ok' : 'err'}`;
          el.tencentTestMsg.textContent = msg.message;
          break;

        case 'llmTestResult': {
          const msgEl = document.getElementById(`testMsg_${msg.testId}`);
          if (msgEl) {
            msgEl.className = `provider-test-msg ${msg.ok ? 'ok' : 'err'}`;
            msgEl.textContent = msg.message;
          }
          break;
        }

        case 'toast':
          showToast(msg.message, msg.kind);
          break;
      }
    });

    postHost({ type: 'ready' });
  } else {
    // Standalone browser preview mode
    const params = new URLSearchParams(window.location.search);
    if (params.get('mode') === 'mini') state.settings.windowMode = 'mini';
    if (params.get('theme') === 'light') state.settings.theme = 'light';

    state.systemFonts = [
      { displayName: '楷体', cssFamily: '"楷体", "KaiTi"', localNames: ['楷体', 'KaiTi'], isCjk: true },
      { displayName: '微软雅黑', cssFamily: '"微软雅黑", "Microsoft YaHei"', localNames: ['微软雅黑', 'Microsoft YaHei'], isCjk: true },
      { displayName: '宋体', cssFamily: '"宋体", "SimSun"', localNames: ['宋体', 'SimSun'], isCjk: true },
      { displayName: '仿宋', cssFamily: '"仿宋", "FangSong"', localNames: ['仿宋', 'FangSong'], isCjk: true },
      { displayName: 'Times New Roman', cssFamily: '"Times New Roman"', localNames: ['Times New Roman'], isCjk: false },
      { displayName: 'Georgia', cssFamily: '"Georgia"', localNames: ['Georgia'], isCjk: false },
      { displayName: 'Consolas', cssFamily: '"Consolas"', localNames: ['Consolas'], isCjk: false },
      { displayName: 'Segoe UI', cssFamily: '"Segoe UI"', localNames: ['Segoe UI'], isCjk: false }
    ];

    state.engines.unshift(
      { id: 'azure', name: 'Azure 官方无痕', kind: 'official', badge: 'No-Trace · 安全', supportsStreaming: false, isConfigured: true },
      { id: 'tencent', name: '腾讯云 TMT', kind: 'official', badge: '官方 API · 直连', supportsStreaming: false, isConfigured: true }
    );
    state.settings.activeEngineId = 'azure';
    if (params.get('splitfont') === '1') {
      state.settings.chineseFontFamily = '"楷体", "KaiTi"';
      state.settings.englishFontFamily = '"Times New Roman"';
    }
    renderAll();

    if (params.get('demo') === '1') {
      handleCapturedText({
        rawText: 'We propose a novel trans-\nformer architecture that signiﬁ-\ncantly improves the eﬀectiveness of ﬂow\nmodeling across long-horizon scientific benchmarks.',
        cleanedText: 'We propose a novel transformer architecture that significantly improves the effectiveness of flow modeling across long-horizon scientific benchmarks.',
        wasCleaned: true,
        fixedLineBreaks: 3,
        fixedHyphens: 2,
        fixedLigatures: 3,
        trigger: 'selection'
      });
      showResultComplete({
        requestId: 0,
        translatedText: '我们提出了一种全新的 Transformer 架构，能够在长程科学基准测试中显著提升流建模的有效性 (2026)。\n\n实验表明，该方法在保持线性计算复杂度的同时，于多项跨模态推理任务上均取得了优于现有基线的性能表现。',
        engineId: 'azure',
        engineName: 'Azure 官方无痕',
        detectedSource: 'en',
        resolvedTarget: 'zh-Hans',
        elapsedMs: 290
      });
    }
    if (params.get('settings') === '1') {
      openSettings(params.get('tab') || 'appearance');
    }
  }
})();
