import type { ExportScope } from '../exportBoard';

interface ScreenshotMenuProps {
  hasSelection: boolean;
  onScreenSnip: () => void;
  onSaveBoardPng: (scope: ExportScope) => void;
  onCopyBoardPng: (scope: ExportScope) => void;
  onClose: () => void;
}

export function ScreenshotMenu({
  hasSelection,
  onScreenSnip,
  onSaveBoardPng,
  onCopyBoardPng,
  onClose,
}: ScreenshotMenuProps) {
  return (
    <div className="wb-panel wb-screenshot-menu">
      <button className="wb-panel-close" type="button" onClick={onClose}>✕</button>
      <h3>Screenshot</h3>
      <button type="button" onClick={() => { onScreenSnip(); onClose(); }}>
        ✂ Screen snip…
      </button>
      <button type="button" onClick={() => { onSaveBoardPng('full'); onClose(); }}>
        💾 Save full board as PNG
      </button>
      <button type="button" onClick={() => { onCopyBoardPng('full'); onClose(); }}>
        📋 Copy full board to clipboard
      </button>
      <button
        type="button"
        disabled={!hasSelection}
        title={hasSelection ? undefined : 'Select items on the board first'}
        onClick={() => { onSaveBoardPng('selection'); onClose(); }}
      >
        💾 Save selection as PNG
      </button>
      <button
        type="button"
        disabled={!hasSelection}
        title={hasSelection ? undefined : 'Select items on the board first'}
        onClick={() => { onCopyBoardPng('selection'); onClose(); }}
      >
        📋 Copy selection to clipboard
      </button>
    </div>
  );
}
