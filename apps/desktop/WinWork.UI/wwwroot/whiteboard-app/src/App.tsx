import { useCallback, useEffect, useRef, useState, type CSSProperties } from 'react';
import { Excalidraw, exportToBlob, exportToSvg, getSceneVersion } from '@excalidraw/excalidraw';
import './App.css';
import {
  initializeBridge,
  notifyBoardChanged,
  requestSaveSnapshot,
  requestSnapshots,
  requestDeleteSnapshot,
  requestExport,
  requestAiDiagram,
  requestAiSummary,
  requestScreenSnip,
  type ChecklistItem,
  type WhiteboardSnapshot,
  type LinkCard,
} from './bridge';
import { Minimap } from './components/Minimap';
import { ChecklistWidget } from './components/ChecklistWidget';
import { SnapshotPanel } from './components/SnapshotPanel';
import { AiPromptBar } from './components/AiPromptBar';
import { AiSummaryPanel } from './components/AiSummaryPanel';
import { ExportMenu } from './components/ExportMenu';
import { BackgroundPicker } from './components/BackgroundPicker';
import { ScreenshotMenu } from './components/ScreenshotMenu';
import {
  buildAppStatePatch,
  patternCssClass,
  parseBoardBackground,
  resolveLoadedBackground,
  type BoardBackground,
} from './background';
import { blobToBase64, exportBoardToBlob, getExportableElements, invalidateExportCacheOnSceneChange, type ExportScope } from './exportBoard';

// Use any for Excalidraw's imperative API
// eslint-disable-next-line @typescript-eslint/no-explicit-any
type ExcalidrawAPI = any;

const AUTOSAVE_DEBOUNCE_MS = 3000;

export default function App() {
  const [excalidrawAPI, setExcalidrawAPI] = useState<ExcalidrawAPI | null>(null);
  const [checklistItems, setChecklistItems] = useState<ChecklistItem[]>([]);
  const [saveStatus, setSaveStatus] = useState<'saved' | 'saving' | 'unsaved'>('saved');
  const [showSnapshotPanel, setShowSnapshotPanel] = useState(false);
  const [showAiPrompt, setShowAiPrompt] = useState(false);
  const [showAiSummary, setShowAiSummary] = useState(false);
  const [aiSummaryText, setAiSummaryText] = useState('');
  const [showChecklist, setShowChecklist] = useState(false);
  const [showExportMenu, setShowExportMenu] = useState(false);
  const [showBackgroundPicker, setShowBackgroundPicker] = useState(false);
  const [showScreenshotMenu, setShowScreenshotMenu] = useState(false);
  const [boardBackground, setBoardBackground] = useState<BoardBackground>({ pattern: 'grid', color: '#f8f9fa' });
  const [isPresentationMode, setIsPresentationMode] = useState(false);
  const [presentationFrameIndex, setPresentationFrameIndex] = useState(0);
  // eslint-disable-next-line @typescript-eslint/no-explicit-any
  const [presentationFrames, setPresentationFrames] = useState<any[]>([]);
  const [snapshots, setSnapshots] = useState<WhiteboardSnapshot[]>([]);
  const [showTemplateOverlay, setShowTemplateOverlay] = useState(false);
  const [pendingTemplate, setPendingTemplate] = useState<string>('blank');

  const autoSaveTimer = useRef<ReturnType<typeof setTimeout> | null>(null);
  const lastSavedVersion = useRef<number>(0);
  const checklistRef = useRef(checklistItems);
  checklistRef.current = checklistItems;

  const getSceneJson = useCallback(() => {
    if (!excalidrawAPI) return '{}';
    const elements = excalidrawAPI.getSceneElements();
    const appState = excalidrawAPI.getAppState();
    const files = excalidrawAPI.getFiles();
    return JSON.stringify({ elements, appState, files });
  }, [excalidrawAPI]);

  const doAutoSave = useCallback(() => {
    const sceneJson = getSceneJson();
    notifyBoardChanged(sceneJson, checklistRef.current, boardBackground);
    setSaveStatus('saving');
  }, [getSceneJson, boardBackground]);

  const scheduleAutoSave = useCallback(() => {
    setSaveStatus('unsaved');
    if (autoSaveTimer.current) clearTimeout(autoSaveTimer.current);
    autoSaveTimer.current = setTimeout(doAutoSave, AUTOSAVE_DEBOUNCE_MS);
  }, [doAutoSave]);

  const handleForceSave = useCallback(() => {
    if (autoSaveTimer.current) clearTimeout(autoSaveTimer.current);
    doAutoSave();
  }, [doAutoSave]);

  const handleChange = useCallback(
    // eslint-disable-next-line @typescript-eslint/no-explicit-any
    (elements: readonly any[], appState: any) => {
      invalidateExportCacheOnSceneChange(elements, appState);
      const version = getSceneVersion(elements as any[]);
      if (version !== lastSavedVersion.current) {
        lastSavedVersion.current = version;
        scheduleAutoSave();
      }
    },
    [scheduleAutoSave]
  );

  const handleAddStickyNote = useCallback(() => {
    if (!excalidrawAPI) return;
    const colors = ['#fff3bf', '#d3f9d8', '#fce4ec', '#e3f2fd'];
    const color = colors[Math.floor(Math.random() * colors.length)];
    const appState = excalidrawAPI.getAppState();
    const cx = (appState.scrollX ? -appState.scrollX : 0) + window.innerWidth / 2 / appState.zoom.value;
    const cy = (appState.scrollY ? -appState.scrollY : 0) + window.innerHeight / 2 / appState.zoom.value;
    const newEl = {
      id: `sticky-${Date.now()}`,
      type: 'rectangle',
      x: cx - 100,
      y: cy - 75,
      width: 200,
      height: 150,
      angle: 0,
      strokeColor: '#c9a227',
      backgroundColor: color,
      fillStyle: 'solid',
      strokeWidth: 1,
      strokeStyle: 'solid',
      roughness: 0,
      opacity: 100,
      groupIds: [],
      frameId: null,
      roundness: { type: 3, value: 4 },
      seed: Math.floor(Math.random() * 100000),
      version: 1,
      versionNonce: 0,
      isDeleted: false,
      boundElements: null,
      updated: Date.now(),
      link: null,
      locked: false,
    };
    excalidrawAPI.updateScene({ elements: [...excalidrawAPI.getSceneElements(), newEl] });
  }, [excalidrawAPI]);

  const handleStartPresentation = useCallback(() => {
    if (!excalidrawAPI) return;
    // eslint-disable-next-line @typescript-eslint/no-explicit-any
    const frames = excalidrawAPI.getSceneElements().filter((el: any) => el.type === 'frame');
    if (frames.length === 0) {
      alert('Add named Frames to the canvas first (use the Frame tool in the toolbar).');
      return;
    }
    setPresentationFrames(frames);
    setPresentationFrameIndex(0);
    setIsPresentationMode(true);
    excalidrawAPI.scrollToContent(frames[0], { animate: true, fitToContent: true });
  }, [excalidrawAPI]);

  const handlePresentationNext = useCallback(() => {
    const next = presentationFrameIndex + 1;
    if (next < presentationFrames.length && excalidrawAPI) {
      setPresentationFrameIndex(next);
      excalidrawAPI.scrollToContent(presentationFrames[next], { animate: true, fitToContent: true });
    }
  }, [presentationFrameIndex, presentationFrames, excalidrawAPI]);

  const handlePresentationPrev = useCallback(() => {
    const prev = presentationFrameIndex - 1;
    if (prev >= 0 && excalidrawAPI) {
      setPresentationFrameIndex(prev);
      excalidrawAPI.scrollToContent(presentationFrames[prev], { animate: true, fitToContent: true });
    }
  }, [presentationFrameIndex, presentationFrames, excalidrawAPI]);

  const handleExport = useCallback(
    async (format: 'png' | 'jpeg' | 'svg' | 'pdf') => {
      if (!excalidrawAPI) return;
      setShowExportMenu(false);
      try {
        const elements = excalidrawAPI.getSceneElements();
        const appState = excalidrawAPI.getAppState();
        const files = excalidrawAPI.getFiles();

        if (format === 'svg') {
          const svg = await exportToSvg({ elements, appState, files });
          const svgString = new XMLSerializer().serializeToString(svg);
          requestExport('svg', btoa(unescape(encodeURIComponent(svgString))));
        } else {
          const mimeType = format === 'jpeg' ? 'image/jpeg' : 'image/png';
          const blob = await exportToBlob({ elements, appState, files, mimeType });
          const arrayBuffer = await blob.arrayBuffer();
          const bytes = new Uint8Array(arrayBuffer);
          let binary = '';
          bytes.forEach((b) => (binary += String.fromCharCode(b)));
          requestExport(format === 'pdf' ? 'pdf' : format, btoa(binary));
        }
      } catch (err) {
        console.error('Export failed:', err);
      }
    },
    [excalidrawAPI]
  );

  const applyBoardBackground = useCallback(
    (background: BoardBackground) => {
      if (!excalidrawAPI) return;
      setBoardBackground(background);
      excalidrawAPI.updateScene({ appState: buildAppStatePatch(background) });
      invalidateExportCacheOnSceneChange(excalidrawAPI.getSceneElements(), excalidrawAPI.getAppState());
      scheduleAutoSave();
    },
    [excalidrawAPI, scheduleAutoSave]
  );

  const exportBoardPng = useCallback(
    async (scope: ExportScope) => exportBoardToBlob(excalidrawAPI, scope),
    [excalidrawAPI]
  );

  const handleSaveBoardPng = useCallback(
    async (scope: ExportScope) => {
      try {
        const blob = await exportBoardPng(scope);
        if (!blob) {
          alert(scope === 'selection' ? 'Select one or more items on the board first.' : 'Nothing to export.');
          return;
        }
        requestExport('png', await blobToBase64(blob));
      } catch (err) {
        console.error('Board PNG export failed:', err);
      }
    },
    [exportBoardPng]
  );

  const handleCopyBoardPng = useCallback(
    async (scope: ExportScope) => {
      try {
        const blob = await exportBoardPng(scope);
        if (!blob) {
          alert(scope === 'selection' ? 'Select one or more items on the board first.' : 'Nothing to copy.');
          return;
        }
        await navigator.clipboard.write([new ClipboardItem({ 'image/png': blob })]);
      } catch (err) {
        console.error('Copy board failed:', err);
        alert('Could not copy board to clipboard.');
      }
    },
    [exportBoardPng]
  );

  const hasSelection = excalidrawAPI
    ? getExportableElements(excalidrawAPI, 'selection').length > 0
    : false;

  const handleAddLinkCard = useCallback(
    (card: LinkCard) => {
      if (!excalidrawAPI) return;
      const appState = excalidrawAPI.getAppState();
      const cx = (appState.scrollX ? -appState.scrollX : 0) + window.innerWidth / 2 / appState.zoom.value;
      const cy = (appState.scrollY ? -appState.scrollY : 0) + window.innerHeight / 2 / appState.zoom.value;
      const ts = Date.now();
      const rect = {
        id: `link-card-${card.id}-${ts}`,
        type: 'rectangle',
        x: cx - 120, y: cy - 40, width: 240, height: 80, angle: 0,
        strokeColor: '#1971c2', backgroundColor: '#e7f5ff', fillStyle: 'solid',
        strokeWidth: 2, strokeStyle: 'solid', roughness: 0, opacity: 100,
        groupIds: [], frameId: null, roundness: { type: 3, value: 6 },
        seed: Math.floor(Math.random() * 100000), version: 1, versionNonce: 0,
        isDeleted: false, boundElements: null, updated: ts, link: `winwork://link/${card.id}`, locked: false,
      };
      const label = {
        id: `link-label-${card.id}-${ts}`,
        type: 'text',
        x: cx - 110, y: cy - 12, width: 220, height: 24, angle: 0,
        strokeColor: '#1971c2', backgroundColor: 'transparent', fillStyle: 'solid',
        strokeWidth: 1, strokeStyle: 'solid', roughness: 0, opacity: 100,
        groupIds: [], frameId: null, roundness: null,
        seed: Math.floor(Math.random() * 100000), version: 1, versionNonce: 0,
        isDeleted: false, boundElements: null, updated: ts, link: null, locked: false,
        text: `${card.icon} ${card.name}`, fontSize: 16, fontFamily: 1,
        textAlign: 'center', verticalAlign: 'middle', containerId: null,
        originalText: `${card.icon} ${card.name}`, autoResize: true, lineHeight: 1.25,
      };
      excalidrawAPI.updateScene({ elements: [...excalidrawAPI.getSceneElements(), rect, label] });
    },
    [excalidrawAPI]
  );

  const handleAiSummarize = useCallback(() => {
    if (!excalidrawAPI) return;
    const texts = excalidrawAPI
      .getSceneElements()
      // eslint-disable-next-line @typescript-eslint/no-explicit-any
      .filter((el: any) => el.type === 'text')
      // eslint-disable-next-line @typescript-eslint/no-explicit-any
      .map((el: any) => el.text as string)
      .filter(Boolean);
    if (texts.length === 0) { alert('No text found on the board to summarize.'); return; }
    requestAiSummary(texts);
  }, [excalidrawAPI]);

  const loadTemplate = useCallback(
    async (templateKey: string) => {
      if (!excalidrawAPI || templateKey === 'blank') { setShowTemplateOverlay(false); return; }
      try {
        const resp = await fetch(`${import.meta.env.BASE_URL}templates/${templateKey}.json`);
        if (resp.ok) {
          const data = await resp.json();
          excalidrawAPI.updateScene({ elements: data.elements ?? [], appState: data.appState });
        }
      } catch { /* start blank */ }
      setShowTemplateOverlay(false);
    },
    [excalidrawAPI]
  );

  const handleSaveSnapshot = useCallback(
    (name: string) => { requestSaveSnapshot(name, getSceneJson()); },
    [getSceneJson]
  );

  const handleRestoreSnapshot = useCallback(
    (sceneJson: string) => {
      if (!excalidrawAPI) return;
      try {
        const data = JSON.parse(sceneJson);
        excalidrawAPI.updateScene({ elements: data.elements ?? [], appState: data.appState });
      } catch { /* ignore */ }
    },
    [excalidrawAPI]
  );

  // Initialize bridge once API is available
  useEffect(() => {
    initializeBridge({
      onLoadBoard: (excalidrawData, items, template, configBackground) => {
        setChecklistItems(items);
        if (!excalidrawAPI) return;
        if (!excalidrawData || excalidrawData === '{}') {
          const initialBackground = parseBoardBackground(configBackground) ?? { pattern: 'grid', color: '#f8f9fa' };
          setBoardBackground(initialBackground);
          excalidrawAPI.updateScene({ appState: buildAppStatePatch(initialBackground) });
          if (template !== 'blank') { setPendingTemplate(template); setShowTemplateOverlay(true); }
          return;
        }
        try {
          const data = JSON.parse(excalidrawData);
          const loadedBackground = resolveLoadedBackground(configBackground, data);
          const appState = { ...data.appState, ...buildAppStatePatch(loadedBackground) };
          excalidrawAPI.updateScene({ elements: data.elements ?? [], appState });
          setBoardBackground(loadedBackground);
          if (data.files) excalidrawAPI.addFiles(Object.values(data.files));
        } catch { /* bad JSON */ }
      },
      onLoadSnapshot: handleRestoreSnapshot,
      onSnapshotSaved: (snap) => setSnapshots((prev) => [snap, ...prev]),
      onSnapshotsLoaded: setSnapshots,
      onAddLinkCard: handleAddLinkCard,
      onAiDiagramResult: (elementsJson) => {
        if (!excalidrawAPI) return;
        try {
          const newEls = JSON.parse(elementsJson);
          excalidrawAPI.updateScene({ elements: [...excalidrawAPI.getSceneElements(), ...newEls] });
        } catch { /* ignore */ }
      },
      onAiSummaryResult: (markdown) => { setAiSummaryText(markdown); setShowAiSummary(true); },
      onSaveStatusUpdate: setSaveStatus,
    });
  }, [excalidrawAPI, handleAddLinkCard, handleRestoreSnapshot]);

  // Expose synchronous board-state getter for the WPF Save button.
  // C# calls window.getBoardData() via ExecuteScriptAsync and persists the returned JSON directly.
  useEffect(() => {
    // eslint-disable-next-line @typescript-eslint/no-explicit-any
    (window as any).getBoardData = () =>
      JSON.stringify({
        excalidrawData: getSceneJson(),
        checklistItems: checklistRef.current,
        background: boardBackground,
      });
  }, [getSceneJson, boardBackground]);

  // Screen snip: C# sends a captured region as a data URL; place it as an image element
  useEffect(() => {
    // eslint-disable-next-line @typescript-eslint/no-explicit-any
    (window as any).addImageFromCapture = (payload: { dataUrl: string; width: number; height: number }) => {
      if (!excalidrawAPI) return;
      const fileId = `snip-${Date.now()}`;
      excalidrawAPI.addFiles([{
        id: fileId,
        dataURL: payload.dataUrl,
        mimeType: 'image/png',
        created: Date.now(),
      }]);

      // Scale down large captures so they fit nicely in the viewport
      const maxDim = 800;
      let w = payload.width;
      let h = payload.height;
      if (w > maxDim || h > maxDim) {
        const scale = maxDim / Math.max(w, h);
        w = Math.round(w * scale);
        h = Math.round(h * scale);
      }

      const appState = excalidrawAPI.getAppState();
      const cx = (appState.scrollX ? -appState.scrollX : 0) + window.innerWidth / 2 / appState.zoom.value;
      const cy = (appState.scrollY ? -appState.scrollY : 0) + window.innerHeight / 2 / appState.zoom.value;
      const imgEl = {
        id: `img-${Date.now()}`,
        type: 'image',
        x: cx - w / 2,
        y: cy - h / 2,
        width: w,
        height: h,
        angle: 0,
        strokeColor: 'transparent',
        backgroundColor: 'transparent',
        fillStyle: 'solid',
        strokeWidth: 1,
        strokeStyle: 'solid',
        roughness: 0,
        opacity: 100,
        groupIds: [],
        frameId: null,
        roundness: null,
        seed: Math.floor(Math.random() * 100000),
        version: 1,
        versionNonce: 0,
        isDeleted: false,
        boundElements: null,
        updated: Date.now(),
        link: null,
        locked: false,
        fileId,
        status: 'saved',
        scale: [1, 1],
      };
      excalidrawAPI.updateScene({ elements: [...excalidrawAPI.getSceneElements(), imgEl] });
    };
  }, [excalidrawAPI]);

  useEffect(() => {
    const handler = (e: KeyboardEvent) => {
      if ((e.ctrlKey || e.metaKey) && e.key === 's') { e.preventDefault(); handleForceSave(); }
      if ((e.ctrlKey || e.metaKey) && e.shiftKey && (e.key === 'S' || e.key === 's')) {
        e.preventDefault();
        requestScreenSnip();
      }
      if (e.key === 'Escape' && isPresentationMode) setIsPresentationMode(false);
      if (e.key === 'ArrowRight' && isPresentationMode) handlePresentationNext();
      if (e.key === 'ArrowLeft' && isPresentationMode) handlePresentationPrev();
    };
    window.addEventListener('keydown', handler);
    return () => window.removeEventListener('keydown', handler);
  }, [handleForceSave, isPresentationMode, handlePresentationNext, handlePresentationPrev]);

  return (
    <div
      className={`wb-root ${patternCssClass(boardBackground.pattern)}`}
      style={{
        width: '100%',
        height: '100%',
        position: 'relative',
        ...(boardBackground.pattern === 'dots'
          ? ({ '--wb-dot-bg': boardBackground.color } as CSSProperties)
          : {}),
      }}
    >
      <Excalidraw
        excalidrawAPI={(api) => {
          setExcalidrawAPI(api);
        }}
        onChange={handleChange}
        initialData={{ appState: buildAppStatePatch({ pattern: 'grid', color: '#f8f9fa' }) }}
        renderTopRightUI={() => (
          <div className="wb-toolbar">
            <button className="wb-btn" title="Canvas background" onClick={() => { setShowBackgroundPicker((v) => !v); setShowScreenshotMenu(false); setShowExportMenu(false); }}>🎨</button>
            <button className="wb-btn" title="Screen snip" onClick={requestScreenSnip}>✂</button>
            <button className="wb-btn" title="Screenshot tools" onClick={() => { setShowScreenshotMenu((v) => !v); setShowBackgroundPicker(false); setShowExportMenu(false); }}>📷</button>
            <button className="wb-btn" title="Sticky note" onClick={handleAddStickyNote}>📌</button>
            <button className="wb-btn" title="Present frames" onClick={handleStartPresentation}>▶</button>
            <button className="wb-btn" title="Export" onClick={() => { setShowExportMenu((v) => !v); setShowBackgroundPicker(false); setShowScreenshotMenu(false); }}>⬇</button>
            <button className="wb-btn" title="Checklist" onClick={() => setShowChecklist((v) => !v)}>☑</button>
            <button className="wb-btn" title="Version history" onClick={() => { requestSnapshots(); setShowSnapshotPanel((v) => !v); }}>🕐</button>
            <button className="wb-btn" title="AI diagram" onClick={() => setShowAiPrompt((v) => !v)}>✨</button>
            <button className="wb-btn" title="AI summarize" onClick={handleAiSummarize}>📋</button>
            <span className="wb-save-status">
              {saveStatus === 'saving' ? 'Saving…' : saveStatus === 'saved' ? '✓ Saved' : '● Unsaved'}
            </span>
          </div>
        )}
      />

      {excalidrawAPI && <Minimap excalidrawAPI={excalidrawAPI} />}

      {showBackgroundPicker && (
        <BackgroundPicker
          current={boardBackground}
          onApply={applyBoardBackground}
          onClose={() => setShowBackgroundPicker(false)}
        />
      )}

      {showScreenshotMenu && (
        <ScreenshotMenu
          hasSelection={hasSelection}
          onScreenSnip={requestScreenSnip}
          onSaveBoardPng={handleSaveBoardPng}
          onCopyBoardPng={handleCopyBoardPng}
          onClose={() => setShowScreenshotMenu(false)}
        />
      )}

      {showExportMenu && <ExportMenu onExport={handleExport} onClose={() => setShowExportMenu(false)} />}

      {showChecklist && (
        <ChecklistWidget
          items={checklistItems}
          onChange={(items) => { setChecklistItems(items); scheduleAutoSave(); }}
          onClose={() => setShowChecklist(false)}
        />
      )}

      {showSnapshotPanel && (
        <SnapshotPanel
          snapshots={snapshots}
          onSave={handleSaveSnapshot}
          onRestore={handleRestoreSnapshot}
          onDelete={(id) => { requestDeleteSnapshot(id); setSnapshots((prev) => prev.filter((s) => s.id !== id)); }}
          onClose={() => setShowSnapshotPanel(false)}
        />
      )}

      {showAiPrompt && (
        <AiPromptBar onSubmit={(prompt) => { requestAiDiagram(prompt); setShowAiPrompt(false); }} onClose={() => setShowAiPrompt(false)} />
      )}

      {showAiSummary && <AiSummaryPanel markdown={aiSummaryText} onClose={() => setShowAiSummary(false)} />}

      {showTemplateOverlay && (
        <div className="wb-template-overlay">
          <div className="wb-template-dialog">
            <h2>Choose a template</h2>
            {['blank', 'mindmap', 'retrospective', 'kanban', 'meeting'].map((t) => (
              <button key={t} className="wb-template-btn" onClick={() => loadTemplate(t === 'blank' ? 'blank' : pendingTemplate === t ? t : t)}>
                {t.charAt(0).toUpperCase() + t.slice(1)}
              </button>
            ))}
          </div>
        </div>
      )}

      {isPresentationMode && (
        <div className="wb-presentation-overlay">
          <button onClick={handlePresentationPrev} disabled={presentationFrameIndex === 0}>‹</button>
          <span>{presentationFrameIndex + 1} / {presentationFrames.length}</span>
          <button onClick={handlePresentationNext} disabled={presentationFrameIndex === presentationFrames.length - 1}>›</button>
          <button onClick={() => setIsPresentationMode(false)}>✕ Exit</button>
        </div>
      )}
    </div>
  );
}
