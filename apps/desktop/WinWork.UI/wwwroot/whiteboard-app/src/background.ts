export type BackgroundPattern = 'grid' | 'dots' | 'none' | 'transparent';

export interface BoardBackground {
  pattern: BackgroundPattern;
  color: string;
}

export const BACKGROUND_PRESETS: { id: string; label: string; swatch: string; background: BoardBackground }[] = [
  { id: 'grid-light', label: 'Grid', swatch: '▦', background: { pattern: 'grid', color: '#f8f9fa' } },
  { id: 'dots-light', label: 'Dots', swatch: '⋅⋅', background: { pattern: 'dots', color: '#f8f9fa' } },
  { id: 'solid-white', label: 'White', swatch: '#ffffff', background: { pattern: 'none', color: '#ffffff' } },
  { id: 'solid-gray', label: 'Gray', swatch: '#e9ecef', background: { pattern: 'none', color: '#e9ecef' } },
  { id: 'solid-cream', label: 'Cream', swatch: '#fff3bf', background: { pattern: 'none', color: '#fff3bf' } },
  { id: 'solid-dark', label: 'Dark', swatch: '#212529', background: { pattern: 'none', color: '#212529' } },
  { id: 'transparent', label: 'Transparent', swatch: '◫', background: { pattern: 'transparent', color: 'transparent' } },
];

// eslint-disable-next-line @typescript-eslint/no-explicit-any
export function readBackgroundFromAppState(appState: any): BoardBackground {
  const color = appState?.viewBackgroundColor ?? '#f8f9fa';
  const gridSize = appState?.gridSize ?? 0;
  const gridEnabled = appState?.gridModeEnabled ?? (gridSize != null && gridSize > 0);

  if (color === 'transparent' || color === null) {
    return { pattern: 'transparent', color: 'transparent' };
  }
  if (gridEnabled && gridSize > 0) {
    return { pattern: 'grid', color: typeof color === 'string' ? color : '#f8f9fa' };
  }
  return { pattern: 'none', color: typeof color === 'string' ? color : '#ffffff' };
}

export function patternCssClass(pattern: BackgroundPattern): string {
  return `wb-bg-${pattern}`;
}

const VALID_PATTERNS: BackgroundPattern[] = ['grid', 'dots', 'none', 'transparent'];

export function parseBoardBackground(raw: unknown): BoardBackground | null {
  if (!raw || typeof raw !== 'object') return null;
  const obj = raw as { pattern?: unknown; color?: unknown };
  if (typeof obj.pattern !== 'string' || !VALID_PATTERNS.includes(obj.pattern as BackgroundPattern)) {
    return null;
  }
  return {
    pattern: obj.pattern as BackgroundPattern,
    color: typeof obj.color === 'string' ? obj.color : '#f8f9fa',
  };
}

export function resolveLoadedBackground(
  configBackground: unknown,
  // eslint-disable-next-line @typescript-eslint/no-explicit-any
  sceneData: any
): BoardBackground {
  return (
    parseBoardBackground(configBackground) ??
    parseBoardBackground(sceneData?.winworkBackground) ??
    readBackgroundFromAppState(sceneData?.appState)
  );
}

// eslint-disable-next-line @typescript-eslint/no-explicit-any
export function buildAppStatePatch(background: BoardBackground): Record<string, any> {
  switch (background.pattern) {
    case 'grid':
      return {
        viewBackgroundColor: background.color,
        gridSize: 20,
        gridModeEnabled: true,
      };
    case 'dots':
      return {
        viewBackgroundColor: 'transparent',
        gridSize: null,
        gridModeEnabled: false,
      };
    case 'transparent':
      return {
        viewBackgroundColor: 'transparent',
        gridSize: null,
        gridModeEnabled: false,
      };
    case 'none':
    default:
      return {
        viewBackgroundColor: background.color,
        gridSize: null,
        gridModeEnabled: false,
      };
  }
}
