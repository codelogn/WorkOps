interface AiSummaryPanelProps {
  markdown: string;
  onClose: () => void;
}

export function AiSummaryPanel({ markdown, onClose }: AiSummaryPanelProps) {
  return (
    <div className="wb-panel wb-ai-summary">
      <button className="wb-panel-close" onClick={onClose}>✕</button>
      <h3>📋 Board Summary</h3>
      <pre>{markdown}</pre>
    </div>
  );
}
