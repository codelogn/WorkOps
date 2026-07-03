import { useState, KeyboardEvent } from 'react';
import type { ChecklistItem } from '../bridge';

interface ChecklistWidgetProps {
  items: ChecklistItem[];
  onChange: (items: ChecklistItem[]) => void;
  onClose: () => void;
}

export function ChecklistWidget({ items, onChange, onClose }: ChecklistWidgetProps) {
  const [newText, setNewText] = useState('');

  const toggle = (index: number) => {
    const updated = items.map((item, i) => i === index ? { ...item, done: !item.done } : item);
    onChange(updated);
  };

  const remove = (index: number) => {
    onChange(items.filter((_, i) => i !== index));
  };

  const add = () => {
    if (!newText.trim()) return;
    onChange([...items, { text: newText.trim(), done: false }]);
    setNewText('');
  };

  const handleKeyDown = (e: KeyboardEvent<HTMLInputElement>) => {
    if (e.key === 'Enter') add();
  };

  return (
    <div className="wb-panel wb-checklist">
      <button className="wb-panel-close" onClick={onClose}>✕</button>
      <h3>☑ Action Items</h3>
      {items.map((item, i) => (
        <div key={i} className="wb-checklist-item">
          <input type="checkbox" checked={item.done} onChange={() => toggle(i)} />
          <span className={item.done ? 'done' : ''}>{item.text}</span>
          <button style={{ background: 'transparent', border: 'none', color: 'rgba(255,255,255,0.4)', cursor: 'pointer', fontSize: '14px' }} onClick={() => remove(i)}>✕</button>
        </div>
      ))}
      <div className="wb-checklist-input">
        <input
          placeholder="Add item…"
          value={newText}
          onChange={(e) => setNewText(e.target.value)}
          onKeyDown={handleKeyDown}
        />
        <button onClick={add}>Add</button>
      </div>
    </div>
  );
}
