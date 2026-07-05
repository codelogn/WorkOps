import { exportToBlob, getSceneVersion } from '@excalidraw/excalidraw';

export type ExportScope = 'full' | 'selection';

// eslint-disable-next-line @typescript-eslint/no-explicit-any
type ExcalidrawAPI = any;

const EXPORT_CACHE_TTL_MS = 5000;
let exportCache: { key: string; blob: Blob; at: number } | null = null;
let lastSceneFingerprint = '';

export function invalidateExportCache(): void {
  exportCache = null;
}

/** Drop cached PNG exports when scene elements or selection change. */
export function invalidateExportCacheOnSceneChange(
  // eslint-disable-next-line @typescript-eslint/no-explicit-any
  elements: readonly any[],
  appState?: { selectedElementIds?: Record<string, boolean> }
): void {
  const version = getSceneVersion(elements as Parameters<typeof getSceneVersion>[0]);
  const selected = Object.keys(appState?.selectedElementIds ?? {})
    .sort()
    .join(',');
  const fingerprint = `${version}:${selected}`;
  if (fingerprint !== lastSceneFingerprint) {
    lastSceneFingerprint = fingerprint;
    invalidateExportCache();
  }
}

export function getExportableElements(api: ExcalidrawAPI, scope: ExportScope) {
  const allElements = api.getSceneElements();
  if (scope === 'full') {
    return allElements.filter((el: { isDeleted?: boolean }) => !el.isDeleted);
  }

  const selectedIds = api.getAppState()?.selectedElementIds ?? {};
  return allElements.filter(
    (el: { id: string; isDeleted?: boolean }) => selectedIds[el.id] && !el.isDeleted
  );
}

function exportCacheKey(api: ExcalidrawAPI, scope: ExportScope): string {
  const elements = getExportableElements(api, scope);
  const ids = elements.map((el: { id: string }) => el.id).sort().join(',');
  const version = elements.reduce((sum: number, el: { version?: number }) => sum + (el.version ?? 0), 0);
  const selected = Object.keys(api.getAppState()?.selectedElementIds ?? {})
    .sort()
    .join(',');
  return `${scope}:${ids}:${version}:${selected}`;
}

export async function exportBoardToBlob(
  api: ExcalidrawAPI | null,
  scope: ExportScope
): Promise<Blob | null> {
  if (!api) return null;

  const elements = getExportableElements(api, scope);
  if (elements.length === 0) return null;

  const key = exportCacheKey(api, scope);
  if (exportCache && exportCache.key === key && Date.now() - exportCache.at < EXPORT_CACHE_TTL_MS) {
    return exportCache.blob;
  }

  const appState = api.getAppState();
  const files = api.getFiles();
  const blob = await exportToBlob({ elements, appState, files, mimeType: 'image/png' });
  exportCache = { key, blob, at: Date.now() };
  return blob;
}

export async function blobToBase64(blob: Blob): Promise<string> {
  const arrayBuffer = await blob.arrayBuffer();
  const bytes = new Uint8Array(arrayBuffer);
  let binary = '';
  bytes.forEach((b) => (binary += String.fromCharCode(b)));
  return btoa(binary);
}
