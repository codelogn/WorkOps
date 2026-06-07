import { useState, useEffect } from 'react';
import { linksAPI } from '../api/client';
import { Zap, Star, StarOff, ExternalLink, Link2 } from 'lucide-react';
import AppDataBanner from '../components/AppDataBanner';

const LINK_TYPE_LABELS = {
  0: 'Folder', 1: 'Web URL', 2: 'File', 3: 'App',
  4: 'Folder Path', 5: 'Store App', 6: 'System',
  7: 'Notes', 8: 'Terminal', 9: 'Time', 10: 'ToDo',
  11: 'WebView', 12: 'Slideshow', 13: 'Sticky Note',
  14: 'Event Auto', 15: 'Web Service', 16: 'Terminals',
};

const TYPE_ICONS = {
  1: '🌐', 2: '📄', 3: '⚙️', 4: '📁', 8: '💻', 9: '⏰', 10: '✅',
};

export default function HotclicksPage() {
  const [items, setItems] = useState([]);
  const [loading, setLoading] = useState(true);

  const fetch = () => {
    setLoading(true);
    linksAPI.list({ is_hotclick: true }).then(r => {
      const data = r.data;
      setItems(Array.isArray(data) ? data : data.links || []);
    }).catch(console.error).finally(() => setLoading(false));
  };

  useEffect(fetch, []);

  const removeHotclick = async (link) => {
    if (!confirm(`Remove "${link.name}" from Hotclicks?`)) return;
    try {
      await linksAPI.update(link.id, { is_hotclick: false });
      fetch();
    } catch { alert('Update failed'); }
  };

  const openLink = (link) => {
    if (link.url) window.open(link.url, '_blank', 'noopener');
  };

  return (
    <>
      <div className="page-header flex justify-between items-center">
        <div>
          <h1>Hotclicks</h1>
          <p>{items.length} quick-launch shortcuts — manage from the Links page to add more</p>
        </div>
      </div>

      <AppDataBanner />

      {/* Info banner */}
      <div style={{
        background: '#1c1c2e', border: '1px solid #3f3f5a',
        borderRadius: 8, padding: '12px 16px', marginBottom: 16,
        display: 'flex', gap: 10, alignItems: 'flex-start', color: '#a1a1aa', fontSize: 13,
      }}>
        <Zap size={16} style={{ color: '#a78bfa', flexShrink: 0, marginTop: 1 }} />
        <span>
          Hotclicks appear in the WinWork desktop tray menu for one-click access.
          To add a link here, open <strong style={{ color: '#e4e4e7' }}>Links</strong> and
          toggle the <strong style={{ color: '#e4e4e7' }}>Hotclick</strong> flag on any link.
        </span>
      </div>

      <div className="card">
        {loading ? (
          <div className="loading-page"><div className="spinner" /></div>
        ) : items.length === 0 ? (
          <p style={{ textAlign: 'center', color: '#71717a', padding: 40 }}>
            No hotclicks yet. Open <strong>Links</strong> and enable the Hotclick flag on any link.
          </p>
        ) : (
          <div className="data-list">
            {items.map(item => (
              <div key={item.id} className="data-item">
                <div className="data-item-icon" style={{ fontSize: 16 }}>
                  {TYPE_ICONS[item.type] || <Link2 size={18} />}
                </div>
                <div className="data-item-content">
                  <div className="data-item-title">{item.name}</div>
                  <div className="data-item-meta" style={{ display: 'flex', gap: 8, flexWrap: 'wrap' }}>
                    <span className="badge gray">{LINK_TYPE_LABELS[item.type] || `Type ${item.type}`}</span>
                    {item.url && (
                      <span style={{ wordBreak: 'break-all', maxWidth: 340 }}>{item.url}</span>
                    )}
                    {item.description && <span>{item.description}</span>}
                  </div>
                </div>
                <div className="data-item-actions">
                  {item.url && (
                    <button
                      className="btn btn-ghost btn-sm"
                      title="Open URL"
                      onClick={() => openLink(item)}
                    >
                      <ExternalLink size={14} />
                    </button>
                  )}
                  <button
                    className="btn btn-ghost btn-sm"
                    title="Remove from Hotclicks"
                    style={{ color: '#f59e0b' }}
                    onClick={() => removeHotclick(item)}
                  >
                    <StarOff size={14} />
                  </button>
                </div>
              </div>
            ))}
          </div>
        )}
      </div>
    </>
  );
}
