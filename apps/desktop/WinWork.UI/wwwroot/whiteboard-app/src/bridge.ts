// Bridge for communication between WPF (C#) and the Whiteboard React app

import type { BoardBackground } from './background';

export interface WhiteboardSnapshot {
  id: number;
  name: string;
  createdAt: string;
}

export interface LinkCard {
  id: number;
  name: string;
  type: string;
  icon: string;
}

interface MessageHandlers {
  onLoadBoard?: (
    excalidrawData: string,
    checklistItems: ChecklistItem[],
    template: string,
    background: BoardBackground | null
  ) => void;
  onLoadSnapshot?: (sceneJson: string) => void;
  onSnapshotSaved?: (snapshot: WhiteboardSnapshot) => void;
  onSnapshotsLoaded?: (snapshots: WhiteboardSnapshot[]) => void;
  onAddLinkCard?: (card: LinkCard) => void;
  onAiDiagramResult?: (elementsJson: string) => void;
  onAiSummaryResult?: (markdown: string) => void;
  onSaveStatusUpdate?: (status: 'saved' | 'saving' | 'unsaved') => void;
}

export interface ChecklistItem {
  text: string;
  done: boolean;
}

let handlers: MessageHandlers = {};

export function initializeBridge(h: MessageHandlers) {
  handlers = h;

  // C# → JS: load existing board data on window open
  (window as any).loadBoard = (
    excalidrawData: string,
    checklistItemsJson: string,
    template: string,
    backgroundJson?: string
  ) => {
    const items: ChecklistItem[] = (() => {
      try { return JSON.parse(checklistItemsJson || '[]'); } catch { return []; }
    })();
    let background: BoardBackground | null = null;
    if (backgroundJson) {
      try { background = JSON.parse(backgroundJson); } catch { /* ignore */ }
    }
    handlers.onLoadBoard?.(excalidrawData, items, template, background);
  };

  // C# → JS: restore a named snapshot
  (window as any).loadSnapshot = (sceneJson: string) => {
    handlers.onLoadSnapshot?.(sceneJson);
  };

  // C# → JS: confirmation that a snapshot was saved
  (window as any).onSnapshotSaved = (snapshot: WhiteboardSnapshot) => {
    handlers.onSnapshotSaved?.(snapshot);
  };

  // C# → JS: list of snapshots for the history panel
  (window as any).onSnapshotsLoaded = (snapshots: WhiteboardSnapshot[]) => {
    handlers.onSnapshotsLoaded?.(snapshots);
  };

  // C# → JS: insert a WinWork Link card as Excalidraw elements
  (window as any).addLinkCard = (card: LinkCard) => {
    handlers.onAddLinkCard?.(card);
  };

  // C# → JS: AI-generated diagram elements JSON array
  (window as any).onAiDiagramResult = (elementsJson: string) => {
    handlers.onAiDiagramResult?.(elementsJson);
  };

  // C# → JS: AI board summary markdown
  (window as any).onAiSummaryResult = (markdown: string) => {
    handlers.onAiSummaryResult?.(markdown);
  };

  // C# → JS: save-status feedback (e.g. after debounced auto-save completes)
  (window as any).setSaveStatus = (status: 'saved' | 'saving' | 'unsaved') => {
    handlers.onSaveStatusUpdate?.(status);
  };

  // Listen for WebView2 postMessage from C#
  if (typeof window.chrome !== 'undefined' && window.chrome?.webview) {
    window.chrome.webview.addEventListener('message', (event: any) => {
      handleMessage(event.data);
    });
  } else {
    window.addEventListener('message', (event) => {
      if (event.data?.type) handleMessage(event.data);
    });
  }

  // Announce readiness to parent iframe host (WinWork web app)
  if (window.parent && window.parent !== window) {
    window.parent.postMessage({ type: 'whiteboardReady' }, '*');
  }
}

function handleMessage(message: any) {
  switch (message?.type) {
    case 'loadBoard':
      handlers.onLoadBoard?.(
        message.data.excalidrawData,
        message.data.checklistItems,
        message.data.template,
        message.data.background ?? null
      );
      break;
    case 'loadSnapshot':
      handlers.onLoadSnapshot?.(message.data.sceneJson);
      break;
    case 'onSnapshotsLoaded':
      handlers.onSnapshotsLoaded?.(message.data);
      break;
    case 'onAiDiagramResult':
      handlers.onAiDiagramResult?.(message.data);
      break;
    case 'onAiSummaryResult':
      handlers.onAiSummaryResult?.(message.data);
      break;
  }
}

export function sendToWPF(type: string, data: unknown) {
  const message = { type, data };
  if (typeof window.chrome !== 'undefined' && window.chrome?.webview) {
    window.chrome.webview.postMessage(message);
  } else if (window.parent && window.parent !== window) {
    // Embedded in WinWork web app iframe — parent handles JWT save
    window.parent.postMessage(message, '*');
  } else {
    console.log('[DEV] Would send to WPF:', message);
  }
}

// Typed helpers for common messages
export function notifyBoardChanged(
  excalidrawData: string,
  checklistItems: ChecklistItem[],
  background: BoardBackground
) {
  sendToWPF('boardChanged', { excalidrawData, checklistItems, background });
}

export function requestSaveSnapshot(name: string, sceneJson: string) {
  sendToWPF('saveSnapshot', { name, sceneJson });
}

export function requestSnapshots() {
  sendToWPF('getSnapshots', {});
}

export function requestDeleteSnapshot(id: number) {
  sendToWPF('deleteSnapshot', { id });
}

export function requestExport(format: 'png' | 'jpeg' | 'svg' | 'pdf', data: string) {
  sendToWPF('export', { format, data });
}

export function requestAiDiagram(prompt: string) {
  sendToWPF('aiGenerateDiagram', { prompt });
}

export function requestAiSummary(texts: string[]) {
  sendToWPF('aiSummarize', { texts });
}

export function requestScreenSnip() {
  sendToWPF('screenSnip', {});
}

export function openWinWorkLink(linkId: number) {
  sendToWPF('openLink', { linkId });
}

// TypeScript declarations for WebView2 and exposed window functions
declare global {
  interface Window {
    chrome: {
      webview: {
        postMessage: (message: unknown) => void;
        addEventListener: (event: string, callback: (event: any) => void) => void;
      };
    };
    loadBoard: (excalidrawData: string, checklistItemsJson: string, template: string, backgroundJson?: string) => void;
    loadSnapshot: (sceneJson: string) => void;
    onSnapshotSaved: (snapshot: WhiteboardSnapshot) => void;
    onSnapshotsLoaded: (snapshots: WhiteboardSnapshot[]) => void;
    addLinkCard: (card: LinkCard) => void;
    onAiDiagramResult: (elementsJson: string) => void;
    onAiSummaryResult: (markdown: string) => void;
    setSaveStatus: (status: 'saved' | 'saving' | 'unsaved') => void;
  }
}
