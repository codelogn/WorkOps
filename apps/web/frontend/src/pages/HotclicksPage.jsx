import { useState, useEffect } from 'react';
import { useNavigate } from 'react-router-dom';
import { linksAPI } from '../api/client';
import { Zap, StarOff, ExternalLink, Link2, Plus, Search } from 'lucide-react';
import AppDataBanner from '../components/AppDataBanner';

const LINK_TYPE_LABELS = {
  0: 'Folder', 1: 'Web URL', 2: 'File', 3: 'App',
  4: 'Folder Path', 5: 'Store App', 6: 'System',
  7: 'Notes', 8: 'Terminal', 9: 'Time', 10: 'ToDo',
  11: 'WebView', 12: 'Slideshow', 13: 'Sticky Note',
  14: 'Event Auto', 15: 'Web Service', 16: 'Terminals',
  17: 'Server', 18: 'Whiteboard', 19: 'Spreadsheet',
};

const TYPE_ICONS = {
  1: '🌐', 2: '📄', 3: '⚙️', 4: '📁', 8: '💻', 9: '⏰', 10: '✅',
};

export default function HotclicksPage() {
  const navigate = useNavigate();
  const [items, setItems] = useState([]);
  const [loading, setLoading] = useState(true);
  const [searchQ, setSearchQ] = useState('');
  const [searchResults, setSearchResults] = useState([]);
  const [showSearch, setShowSearch] = useState(false);

  const fetch = () => {
    setLoading(true);
    linksAPI.list({ is_hotclick: true }).then(r => {
      const data = r.data;
      setItems(Array.isArray(data) ? data : data.links || []);
    }).catch(console.error).finally(() => setLoading(false));
  };

  useEffect(fetch, []);

  useEffect(() => {
    if (!searchQ.trim()) { setSearchResults([]); return; }
    const t = setTimeout(async () => {
      try {
        const r = await linksAPI.search(searchQ);
        const all = Array.isArray(r.data) ? r.data : r.data.links || [];
        setSearchResults(all.filter(l => !l.is_hotclick).slice(0, 8));
      } catch { setSearchResults([]); }
    }, 300);
    return () => clearTimeout(t);
  }, [searchQ]);

  const addHotclick = async (link) => {
    try {
      await linksAPI.update(link.id, { is_hotclick: true });
      setSearchQ('');
      setSearchResults([]);
      setShowSearch(false);
      fetch();
    } catch { alert('Update failed'); }
  };

  const removeHotclick = async (link) => {
    if (!confirm(`Remove "${link.name}" from Hotclicks?`)) return;
    try {
      await linksAPI.update(link.id, { is_hotclick: false });
      fetch();
    } catch { alert('Update failed'); }
  };

  const openLink = (link) => {
    if (link.type === 18) {
      navigate(`/whiteboards/${link.id}`);
      return;
    }
    if (link.type === 19) {
      navigate(`/spreadsheets/${link.id}`);
      return;
    }
    if (link.url) window.open(link.url, '_blank', 'noopener');
  };

  return (
    <>
      <div className="page-header flex justify-between items-center">
        <div>
          <h1>Hotclicks</h1>
          <p>{items.length} quick-launch shortcuts</p>
        </div>
        <button className="btn btn-primary" onClick={() => setShowSearch(s => !s)}><Plus size={16} /> Add Link</button>
      </div>

      {showSearch && (
        <div className="card" style={{ marginBottom: 16, padding: 16 }}>
          <div style={{ position: 'relative' }}>
            <Search size={14} style={{ position: 'absolute', left: 10, top: '50%', transform: 'translateY(-50%)', color: '#71717a' }} />
            <input className="form-input" style={{ paddingLeft: 32 }} placeholder="Search links to add as hotclick…"
              value={searchQ} onChange={e => setSearchQ(e.target.value)} autoFocus />
          </div>
          {searchResults.length > 0 && (
            <div style={{ marginTop: 8, border: '1px solid #3f3f46', borderRadius: 6, overflow: 'hidden' }}>
              {searchResults.map(l => (
                <div key={l.id} style={{ padding: '8px 12px', cursor: 'pointer', borderBottom: '1px solid #27272a', display: 'flex', justifyContent: 'space-between', alignItems: 'center' }}
                  onClick={() => addHotclick(l)}>
                  <span>{l.name}</span>
                  <span className="badge gray" style={{ fontSize: 10 }}>{LINK_TYPE_LABELS[l.type] || `Type ${l.type}`}</span>
                </div>
              ))}
            </div>
          )}
          {searchQ && searchResults.length === 0 && <div className="text-sm text-muted" style={{ marginTop: 8 }}>No non-hotclick links match</div>}
        </div>
      )}

      <AppDataBanner />

      <div style={{
        background: '#1c1c2e', border: '1px solid #3f3f5a',
        borderRadius: 8, padding: '12px 16px', marginBottom: 16,
        display: 'flex', gap: 10, alignItems: 'flex-start', color: '#a1a1aa', fontSize: 13,
      }}>
        <Zap size={16} style={{ color: '#a78bfa', flexShrink: 0, marginTop: 1 }} />
        <span>Hotclicks appear in the WinWork desktop tray menu for one-click access.</span>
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
                  {(item.url || item.type === 18 || item.type === 19) && (
                    <button
                      className="btn btn-ghost btn-sm"
                      title={item.type === 18 ? 'Open whiteboard' : item.type === 19 ? 'Open spreadsheet' : 'Open URL'}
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
