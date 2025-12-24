import { Handle, Position } from '@xyflow/react';
import { memo, useMemo } from 'react';
import './ComponentNode.css';

interface PortDefinition {
  name: string;
  label: string;
  type: string;
  required?: boolean;
}

interface ConfigSchema {
  inputs?: PortDefinition[];
  outputs?: PortDefinition[];
  settings?: any[];
}

interface ComponentNodeProps {
  data: {
    label: string;
    icon: string;
    componentType: {
      name: string;
      category: string;
      description: string;
    };
    configSchema?: ConfigSchema;
    isSharedInstance?: boolean;
    instanceColor?: string;
  };
  selected?: boolean;
}

// Type-based handle colors (Langflow-style)
const getTypeColor = (type: string): string => {
  switch (type?.toLowerCase()) {
    case 'string': return '#3b82f6'; // Blue
    case 'number': return '#10b981'; // Green  
    case 'boolean': return '#f59e0b'; // Orange
    case 'object': return '#8b5cf6'; // Purple
    case 'array': return '#ec4899'; // Pink
    case 'any': return '#6b7280'; // Gray
    default: return '#6b7280';
  }
};

// Category-based header colors
const getCategoryColor = (category: string): string => {
  switch (category) {
    case 'Input/Output': return '#3b82f6';
    case 'Logic & Flow': return '#f59e0b';
    case 'Data Processing': return '#8b5cf6';
    case 'Web & APIs': return '#10b981';
    case 'Variables': return '#ec4899';
    case 'Databases': return '#6366f1';
    case 'Files': return '#f97316';
    case 'Utilities': return '#6b7280';
    // Legacy categories
    case 'DataSource': return '#3b82f6';
    case 'Action': return '#10b981';
    case 'Logic': return '#f59e0b';
    case 'Input': return '#3b82f6';
    default: return '#6b7280';
  }
};

function ComponentNode({ data, selected }: ComponentNodeProps) {
  const color = data.instanceColor || getCategoryColor(data.componentType.category);
  const isShared = data.isSharedInstance || false;

  // Parse configSchema for dynamic handles
  const { inputs, outputs } = useMemo(() => {
    const schema = data.configSchema;
    if (!schema) {
      // Default single input/output if no schema
      return {
        inputs: [{ name: 'input', label: 'Input', type: 'any' }],
        outputs: [{ name: 'output', label: 'Output', type: 'any' }]
      };
    }
    return {
      inputs: schema.inputs || [],
      outputs: schema.outputs || []
    };
  }, [data.configSchema]);

  // Calculate handle positions (evenly distributed vertically)
  const calculateHandlePosition = (index: number, total: number): number => {
    if (total === 1) return 50;
    const padding = 20; // % from top/bottom
    const range = 100 - (padding * 2);
    return padding + (index * range / (total - 1));
  };

  return (
    <div 
      className={`component-node langflow-node ${isShared ? 'shared-instance' : ''} ${selected ? 'selected' : ''}`}
      title={isShared ? 'Shared Instance - edits affect all usages' : ''}
    >
      {/* Node Header */}
      <div className="node-header" style={{ background: color }}>
        <span className="node-icon">{data.icon}</span>
        <span className="node-title">{data.label}</span>
        {isShared && <span className="shared-indicator">🔗</span>}
      </div>

      {/* Node Body with Handles */}
      <div className="node-body">
        {/* Input Handles (Left Side) */}
        <div className="handles-column inputs-column">
          {inputs.map((input, index) => (
            <div key={`input-${input.name}`} className="handle-row">
              <Handle
                type="target"
                position={Position.Left}
                id={input.name}
                className="node-handle input-handle"
                style={{ 
                  background: getTypeColor(input.type),
                  top: `${calculateHandlePosition(index, inputs.length)}%`
                }}
                title={`${input.label} (${input.type}${input.required ? ', required' : ''})`}
              />
              <span className="handle-label input-label" title={`${input.label} (${input.type})`}>
                {input.label}
              </span>
            </div>
          ))}
          {inputs.length === 0 && (
            <div className="no-handles">No inputs</div>
          )}
        </div>

        {/* Output Handles (Right Side) */}
        <div className="handles-column outputs-column">
          {outputs.map((output, index) => (
            <div key={`output-${output.name}`} className="handle-row output-row">
              <span className="handle-label output-label" title={`${output.label} (${output.type})`}>
                {output.label}
              </span>
              <Handle
                type="source"
                position={Position.Right}
                id={output.name}
                className="node-handle output-handle"
                style={{ 
                  background: getTypeColor(output.type),
                  top: `${calculateHandlePosition(index, outputs.length)}%`
                }}
              />
            </div>
          ))}
          {outputs.length === 0 && (
            <div className="no-handles">No outputs</div>
          )}
        </div>
      </div>

      {/* Node Footer */}
      <div className="node-footer">
        <span className="node-type-name">{data.componentType.name || 'unknown'}</span>
        <span className="node-category" style={{ color }}>
          {data.componentType.category}
        </span>
      </div>
    </div>
  );
}

export default memo(ComponentNode);
