import { useCallback, useEffect, useRef, useState } from 'react';
import { Link, useParams } from 'react-router-dom';
import { ArrowLeft } from 'lucide-react';
import { linksAPI } from '../api/client';

const AUTOSAVE_ACK = 'saved';

/** Extract searchable text from WhiteboardConfigJson (mirrors C# WhiteboardConfig.GetSearchText). */
function deriveSearchText(config) {
  const parts = [];
  try {
    const scene = JSON.parse(config.excalidrawData || '{}');
    if (Array.isArray(scene.elements)) {
      for (const el of scene.elements) {
        if (el?.isDeleted) continue;
        if (typeof el.text === 'string' && el.text.trim()) parts.push(el.text.trim());
      }
    }
  } catch { /* ignore */ }
  for (const item of config.checklistItems || []) {
    if (item?.text?.trim()) parts.push(item.text.trim());
  }
  return parts.length ? parts.join('\n') : null;
}

function buildConfigJson(excalidrawData, checklistItems, background) {
  return JSON.stringify({
    excalidrawData: excalidrawData || '{}',
    checklistItems: checklistItems || [],
    selectedTemplate: 'blank',
    backgroundPattern: background?.pattern || 'grid',
    backgroundColor: background?.color || '#f8f9fa',
  });
}

export default function WhiteboardPage() {
  const { linkId } = useParams();
  const iframeRef = useRef(null);
  const linkRef = useRef(null);
  const [link, setLink] = useState(null);
  const [error, setError] = useState('');
  const [loading, setLoading] = useState(true);
  const [saveStatus, setSaveStatus] = useState('saved');
  const readyRef = useRef(false);

  const pushBoardToIframe = useCallback((lnk) => {
    const win = iframeRef.current?.contentWindow;
    if (!win || !lnk) return;
    let config = {};
    try {
      config = lnk.whiteboard_config_json ? JSON.parse(lnk.whiteboard_config_json) : {};
    } catch {
      config = {};
    }
    const background = {
      pattern: config.backgroundPattern || 'grid',
      color: config.backgroundColor || '#f8f9fa',
    };
    win.postMessage({
      type: 'loadBoard',
      data: {
        excalidrawData: config.excalidrawData || '{}',
        checklistItems: config.checklistItems || [],
        template: config.selectedTemplate || 'blank',
        background,
      },
    }, '*');
  }, []);

  useEffect(() => {
    let cancelled = false;
    (async () => {
      setLoading(true);
      setError('');
      try {
        const res = await linksAPI.get(linkId);
        const lnk = res.data.link;
        if (cancelled) return;
        if (lnk.type !== 18) {
          setError('This link is not a Whiteboard.');
          setLoading(false);
          return;
        }
        linkRef.current = lnk;
        setLink(lnk);
      } catch (err) {
        if (!cancelled) setError(err.response?.data?.error || 'Failed to load whiteboard');
      } finally {
        if (!cancelled) setLoading(false);
      }
    })();
    return () => { cancelled = true; };
  }, [linkId]);

  useEffect(() => {
    const onMessage = async (event) => {
      const msg = event.data;
      if (!msg?.type) return;

      if (msg.type === 'whiteboardReady') {
        readyRef.current = true;
        if (linkRef.current) pushBoardToIframe(linkRef.current);
        return;
      }

      if (msg.type === 'boardChanged') {
        const { excalidrawData, checklistItems, background } = msg.data || {};
        const configJson = buildConfigJson(excalidrawData, checklistItems, background);
        const searchText = deriveSearchText({
          excalidrawData,
          checklistItems,
        });
        setSaveStatus('saving');
        try {
          const res = await linksAPI.update(linkId, {
            whiteboard_config_json: configJson,
            whiteboard_search_text: searchText,
          });
          linkRef.current = res.data.link;
          setLink(res.data.link);
          setSaveStatus(AUTOSAVE_ACK);
          iframeRef.current?.contentWindow?.setSaveStatus?.(AUTOSAVE_ACK);
        } catch (err) {
          console.error('Whiteboard save failed', err);
          setSaveStatus('unsaved');
          iframeRef.current?.contentWindow?.setSaveStatus?.('unsaved');
        }
        return;
      }

      // v1 stubs: snapshots / AI / screen snip are desktop-only
      if (['saveSnapshot', 'getSnapshots', 'deleteSnapshot', 'aiGenerateDiagram', 'aiSummarize', 'screenSnip', 'openLink'].includes(msg.type)) {
        return;
      }

      // Browser-side export: download data URL if provided
      if (msg.type === 'export' && msg.data?.data) {
        const { format, data } = msg.data;
        const a = document.createElement('a');
        a.href = data.startsWith('data:') ? data : `data:application/octet-stream;base64,${data}`;
        a.download = `whiteboard.${format || 'png'}`;
        a.click();
      }
    };

    window.addEventListener('message', onMessage);
    return () => window.removeEventListener('message', onMessage);
  }, [linkId, pushBoardToIframe]);

  const onIframeLoad = () => {
    // Ask child to announce ready (also fires whiteboardReady from child on init)
    iframeRef.current?.contentWindow?.postMessage({ type: 'ping' }, '*');
    if (linkRef.current && readyRef.current) {
      pushBoardToIframe(linkRef.current);
    }
  };

  if (loading) {
    return <div className="loading-page"><div className="spinner" /><span>Loading whiteboard…</span></div>;
  }

  if (error) {
    return (
      <div className="loading-page" style={{ flexDirection: 'column', gap: 12 }}>
        <div className="login-error">{error}</div>
        <Link to="/links" className="btn btn-ghost"><ArrowLeft size={14} /> Back to Links</Link>
      </div>
    );
  }

  return (
    <div style={{ display: 'flex', flexDirection: 'column', height: '100vh', background: '#0f0f12' }}>
      <div style={{
        display: 'flex', alignItems: 'center', gap: 12, padding: '8px 12px',
        borderBottom: '1px solid #27272a', background: '#18181b', flexShrink: 0,
      }}>
        <Link to="/links" className="btn btn-ghost btn-sm"><ArrowLeft size={14} /> Links</Link>
        <strong style={{ color: '#fafafa', fontSize: 14 }}>{link?.name || 'Whiteboard'}</strong>
        <span style={{ marginLeft: 'auto', fontSize: 12, color: '#a1a1aa' }}>
          {saveStatus === 'saving' ? 'Saving…' : saveStatus === 'saved' ? '✓ Saved' : '● Unsaved'}
        </span>
      </div>
      <iframe
        ref={iframeRef}
        title="Whiteboard"
        src="/whiteboard/index.html"
        onLoad={onIframeLoad}
        style={{ flex: 1, border: 'none', width: '100%', background: '#fff' }}
        allow="clipboard-read; clipboard-write"
      />
    </div>
  );
}
