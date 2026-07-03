import { useState, useEffect, useRef } from 'react';

interface AiPromptBarProps {
  onSubmit: (prompt: string) => void;
  onClose: () => void;
}

export function AiPromptBar({ onSubmit, onClose }: AiPromptBarProps) {
  const [prompt, setPrompt] = useState('');
  const inputRef = useRef<HTMLInputElement>(null);

  useEffect(() => { inputRef.current?.focus(); }, []);

  const handleSubmit = () => {
    if (!prompt.trim()) return;
    onSubmit(prompt.trim());
  };

  return (
    <div className="wb-panel wb-ai-prompt">
      <input
        ref={inputRef}
        placeholder="Describe a diagram to generate (e.g. 'flowchart for user login')…"
        value={prompt}
        onChange={(e) => setPrompt(e.target.value)}
        onKeyDown={(e) => { if (e.key === 'Enter') handleSubmit(); if (e.key === 'Escape') onClose(); }}
      />
      <button onClick={handleSubmit}>✨ Generate</button>
      <button onClick={onClose} style={{ background: 'transparent', border: '1px solid rgba(255,255,255,0.2)', borderRadius: 8, color: '#fff', cursor: 'pointer', padding: '8px 10px' }}>✕</button>
    </div>
  );
}
