interface ExportMenuProps {
  onExport: (format: 'png' | 'jpeg' | 'svg' | 'pdf') => void;
  onClose: () => void;
}

export function ExportMenu({ onExport, onClose }: ExportMenuProps) {
  return (
    <div className="wb-panel wb-export-menu">
      <button className="wb-panel-close" onClick={onClose}>✕</button>
      <h3 style={{ marginBottom: 8 }}>Export as…</h3>
      {(['png', 'jpeg', 'svg', 'pdf'] as const).map((fmt) => (
        <button key={fmt} onClick={() => onExport(fmt)}>
          {fmt.toUpperCase()}
        </button>
      ))}
    </div>
  );
}
