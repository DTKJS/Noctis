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
      azure: { apiKey: '', region: 'global' },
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
    btnSendTranslate: $('btnSendTranslate'),

    sourceInput: $('sourceInput'),
    sourceBubble: $('sourceBubble'),
    sourceBubbleText: $('sourceBubbleText'),
    triggerChip: $('triggerChip'),
    pdfCleanedChip: $('pdfCleanedChip'),
    pdfChipText: $('pdfChipText'),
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
    btnFontDown: $('btnFontDown'),
    btnFontUp: $('btnFontUp'),
    btnRetranslate: $('btnRetranslate'),
    btnCopyResult: $('btnCopyResult'),
    copyBtnText: $('copyBtnText'),

    settingsBackdrop: $('settingsBackdrop'),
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
    el.btnMiniAutoSelect.classList.toggle('active', Boolean(s.autoSelectEnabled));
    el.btnMiniClipboard.classList.toggle('active', Boolean(s.clipboardWatchEnabled));

    el.sourceBubble.classList.toggle('collapsed', Boolean(s.sourceCollapsed));
    el.btnCollapseSource.textContent = s.sourceCollapsed ? '展开' : '收起';

    renderEngineSelectors();
    renderLanguageSelector();
    renderSettingsControls();
    renderPrivacyBadge();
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
            openSettings();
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

    scheduleMiniResize();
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

  function openSettings() {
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

    renderFontList();
    renderProviderList();
    renderSettingsControls();
    el.settingsBackdrop.classList.remove('hidden');
  }

  function closeSettings() {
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

  el.btnSettings.addEventListener('click', openSettings);
  el.btnCloseSettings.addEventListener('click', closeSettings);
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

  el.toggleAutoSelect.addEventListener('click', toggleAuto);
  el.btnMiniAutoSelect.addEventListener('click', toggleAuto);
  el.toggleClipboard.addEventListener('click', toggleClip);
  el.btnMiniClipboard.addEventListener('click', toggleClip);
  el.togglePdfClean.addEventListener('click', togglePdf);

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
          renderAll();
          break;

        case 'settingsUpdated':
          if (msg.settings) state.settings = msg.settings;
          if (msg.engines) state.engines = msg.engines;
          renderAll();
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
      openSettings();
    }
  }
})();
