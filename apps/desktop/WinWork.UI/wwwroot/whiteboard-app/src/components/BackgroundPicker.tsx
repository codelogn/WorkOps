import { useEffect, useState } from 'react';
import {
  BACKGROUND_PRESETS,
  type BoardBackground,
  type BackgroundPattern,
} from '../background';

interface BackgroundPickerProps {
  current: BoardBackground;
  onApply: (background: BoardBackground) => void;
  onClose: () => void;
}

export function BackgroundPicker({ current, onApply, onClose }: BackgroundPickerProps) {
  const [pattern, setPattern] = useState<BackgroundPattern>(current.pattern);
  const [color, setColor] = useState(current.color === 'transparent' ? '#f8f9fa' : current.color);

  useEffect(() => {
    setPattern(current.pattern);
    setColor(current.color === 'transparent' ? '#f8f9fa' : current.color);
  }, [current]);

  const apply = (next: BoardBackground) => {
    onApply(next);
    onClose();
  };

  const handlePatternChange = (nextPattern: BackgroundPattern) => {
    setPattern(nextPattern);
    if (nextPattern === 'transparent') {
      apply({ pattern: 'transparent', color: 'transparent' });
      return;
    }
    if (nextPattern === 'dots') {
      apply({ pattern: 'dots', color: color === 'transparent' ? '#f8f9fa' : color });
      return;
    }
    if (nextPattern === 'grid') {
      apply({ pattern: 'grid', color: color === 'transparent' ? '#f8f9fa' : color });
      return;
    }
    apply({ pattern: 'none', color: color === 'transparent' ? '#ffffff' : color });
  };

  return (
    <div className="wb-panel wb-background-picker">
      <button className="wb-panel-close" type="button" onClick={onClose}>✕</button>
      <h3>Canvas background</h3>

      <div className="wb-bg-section">
        <span className="wb-bg-label">Pattern</span>
        <div className="wb-bg-pattern-row">
          {([
            ['grid', '▦ Grid'],
            ['dots', '⋅ Dots'],
            ['none', '▢ Solid'],
            ['transparent', '◫ Clear'],
          ] as const).map(([id, label]) => (
            <button
              key={id}
              type="button"
              className={`wb-bg-pattern-btn${pattern === id ? ' active' : ''}`}
              onClick={() => handlePatternChange(id)}
            >
              {label}
            </button>
          ))}
        </div>
      </div>

      <div className="wb-bg-section">
        <span className="wb-bg-label">Presets</span>
        <div className="wb-bg-swatches">
          {BACKGROUND_PRESETS.filter((p) => p.id !== 'transparent').map((preset) => (
            <button
              key={preset.id}
              type="button"
              className="wb-bg-swatch"
              title={preset.label}
              onClick={() => apply(preset.background)}
            >
              <span
                className="wb-bg-swatch-color"
                style={{
                  background:
                    preset.background.pattern === 'dots'
                      ? `radial-gradient(#adb5bd 1px, ${preset.background.color} 1px)`
                      : preset.background.color,
                  backgroundSize: preset.background.pattern === 'dots' ? '8px 8px' : undefined,
                }}
              />
              <span className="wb-bg-swatch-label">{preset.label}</span>
            </button>
          ))}
        </div>
      </div>

      {pattern !== 'transparent' && (
        <div className="wb-bg-section">
          <span className="wb-bg-label">Custom color</span>
          <div className="wb-bg-custom">
            <input
              type="color"
              value={color.startsWith('#') ? color : '#f8f9fa'}
              onChange={(e) => {
                const nextColor = e.target.value;
                setColor(nextColor);
                apply({ pattern, color: nextColor });
              }}
            />
            <input
              type="text"
              value={color}
              onChange={(e) => setColor(e.target.value)}
              onBlur={() => apply({ pattern, color })}
              onKeyDown={(e) => {
                if (e.key === 'Enter') apply({ pattern, color });
              }}
            />
          </div>
        </div>
      )}
    </div>
  );
}
