import { useState, useEffect } from 'react';
import './PropertiesPanel.css';
import VersionHistoryPanel from './VersionHistoryPanel';

interface PropertiesPanelProps {
  selectedNode: any | null;
  onUpdateNode: (nodeId: string, updates: any) => void;
  onClose: () => void;
  onConvertToIndependent?: (nodeId: string) => void;
}

export default function PropertiesPanel({ 
  selectedNode, 
  onUpdateNode, 
  onClose,
  onConvertToIndependent 
}: PropertiesPanelProps) {
  const [config, setConfig] = useState<any>({});
  const [label, setLabel] = useState('');
  const [hasChanges, setHasChanges] = useState(false);
  const [showVersionHistory, setShowVersionHistory] = useState(false);

  useEffect(() => {
    if (selectedNode) {
      console.log('PropertiesPanel - selectedNode:', selectedNode);
      console.log('PropertiesPanel - configSchema:', selectedNode.data.configSchema);
      setLabel(selectedNode.data.label || '');
      try {
        const parsedConfig = selectedNode.data.configuration 
          ? JSON.parse(selectedNode.data.configuration)
          : {};
        setConfig(parsedConfig);
      } catch {
        setConfig({});
      }
      setHasChanges(false);
    }
  }, [selectedNode]);

  if (!selectedNode) {
    return (
      <div className="properties-panel empty">
        <div className="empty-state">
          <div className="empty-icon">🎯</div>
          <h3>No component selected</h3>
          <p>Click on a component to view and edit its properties</p>
        </div>
      </div>
    );
  }

  const handleSave = () => {
    onUpdateNode(selectedNode.id, {
      data: {
        ...selectedNode.data,
        label,
        configuration: JSON.stringify(config, null, 2),
      }
    });
    setHasChanges(false);
  };

  const handleConfigChange = (key: string, value: any) => {
    setConfig((prev: any) => ({
      ...prev,
      [key]: value,
    }));
    setHasChanges(true);
  };

  const renderConfigFields = () => {
    const schema = selectedNode.data.configSchema;
    
    if (!schema || !schema.settings || schema.settings.length === 0) {
      return (
        <div className="config-section">
          <label>Configuration (JSON)</label>
          <textarea
            value={JSON.stringify(config, null, 2)}
            onChange={(e) => {
              try {
                setConfig(JSON.parse(e.target.value));
                setHasChanges(true);
              } catch {
                // Invalid JSON
              }
            }}
            rows={10}
          />
        </div>
      );
    }

    return schema.settings.map((setting: any) => (
      <div key={setting.name} className="config-field">
        <label>
          {setting.label}
          {setting.required && <span className="required">*</span>}
        </label>
        {setting.description && (
          <div className="field-description">{setting.description}</div>
        )}
        {renderInput(setting, config[setting.name], (value) => handleConfigChange(setting.name, value))}
      </div>
    ));
  };

  const renderInput = (setting: any, value: any, onChange: (value: any) => void) => {
    switch (setting.type) {
      case 'text':
      case 'url':
        return (
          <input
            type="text"
            value={value || ''}
            onChange={(e) => onChange(e.target.value)}
            placeholder={setting.placeholder}
          />
        );
      case 'number':
        return (
          <input
            type="number"
            value={value || ''}
            onChange={(e) => onChange(Number(e.target.value))}
            placeholder={setting.placeholder}
          />
        );
      case 'select':
        return (
          <select value={value || setting.default || ''} onChange={(e) => onChange(e.target.value)}>
            <option value="">Select...</option>
            {setting.options?.map((opt: any) => {
              // Handle both string options and object options {value, label}
              const optValue = typeof opt === 'string' ? opt : opt.value;
              const optLabel = typeof opt === 'string' ? opt : opt.label;
              return (
                <option key={optValue} value={optValue}>
                  {optLabel}
                </option>
              );
            })}
          </select>
        );
      case 'textarea':
        return (
          <textarea
            value={value || ''}
            onChange={(e) => onChange(e.target.value)}
            placeholder={setting.placeholder}
            rows={4}
          />
        );
      case 'checkbox':
      case 'boolean': {
        const resolved = value ?? setting.default ?? false;
        return (
          <div className="checkbox-field">
            <input
              type="checkbox"
              checked={!!resolved}
              onChange={(e) => onChange(e.target.checked)}
            />
            {setting.checkboxLabel && <span className="checkbox-text">{setting.checkboxLabel}</span>}
          </div>
        );
      }
      default:
        return (
          <input
            type="text"
            value={value || ''}
            onChange={(e) => onChange(e.target.value)}
          />
        );
    }
  };

  const isSharedInstance = selectedNode.data.isSharedInstance || false;

  return (
    <div className="properties-panel">
      <div className="panel-header">
        <div className="panel-title">
          <span className="node-icon">{selectedNode.data.icon || '📦'}</span>
          <span>{selectedNode.data.label || selectedNode.data.componentType?.category || 'Component'}{hasChanges && ' *'}</span>
        </div>
        <button className="close-btn" onClick={onClose}>✕</button>
      </div>

      {isSharedInstance && (
        <div className="warning-banner">
          <span className="warning-icon">⚠️</span>
          <div>
            <strong>Shared Instance</strong>
            <p>Changes will affect all workflows using this instance</p>
          </div>
        </div>
      )}

      <div className="panel-content">
        <div className="config-section">
          <label>Name</label>
          <input
            type="text"
            value={label}
            onChange={(e) => {
              setLabel(e.target.value);
              setHasChanges(true);
            }}
            placeholder="Enter component name..."
          />
        </div>

        <div className="section-divider"></div>

        <div className="config-section">
          <h4>Configuration</h4>
          {renderConfigFields()}
        </div>

        {selectedNode.data.configSchema?.inputs && selectedNode.data.configSchema.inputs.length > 0 && (
          <>
            <div className="section-divider"></div>
            <div className="config-section">
              <h4>Inputs</h4>
              <div className="io-list">
                {selectedNode.data.configSchema.inputs.map((input: any) => (
                  <div key={input.name} className="io-item">
                    <span className="io-dot input"></span>
                    <div>
                      <div className="io-name">{input.label}</div>
                      <div className="io-type">{input.type}</div>
                    </div>
                  </div>
                ))}
              </div>
            </div>
          </>
        )}

        {selectedNode.data.configSchema?.outputs && selectedNode.data.configSchema.outputs.length > 0 && (
          <>
            <div className="section-divider"></div>
            <div className="config-section">
              <h4>Outputs</h4>
              <div className="io-list">
                {selectedNode.data.configSchema.outputs.map((output: any) => (
                  <div key={output.name} className="io-item">
                    <span className="io-dot output"></span>
                    <div>
                      <div className="io-name">{output.label}</div>
                      <div className="io-type">{output.type}</div>
                    </div>
                  </div>
                ))}
              </div>
            </div>
          </>
        )}

        {isSharedInstance && onConvertToIndependent && (
          <>
            <div className="section-divider"></div>
            <div className="config-section">
              <h4>Instance Actions</h4>
              <div className="instance-actions">
                <button 
                  className="btn btn-secondary btn-block"
                  onClick={() => setShowVersionHistory(true)}
                >
                  📜 Version History
                </button>
                <button 
                  className="btn btn-secondary btn-block"
                  onClick={() => onConvertToIndependent(selectedNode.id)}
                >
                  🔓 Convert to Independent Copy
                </button>
              </div>
            </div>
          </>
        )}
      </div>

      <div className="panel-footer">
        <button className="btn btn-secondary" onClick={onClose}>Cancel</button>
        <button 
          className="btn btn-primary" 
          onClick={handleSave}
          disabled={!hasChanges}
        >
          Save Changes
        </button>
      </div>

      {showVersionHistory && selectedNode.data.componentInstanceId && (
        <VersionHistoryPanel
          instanceId={selectedNode.data.componentInstanceId}
          instanceName={selectedNode.data.label || 'Component Instance'}
          currentVersion={selectedNode.data.instanceVersion || 1}
          onClose={() => setShowVersionHistory(false)}
        />
      )}
    </div>
  );
}
