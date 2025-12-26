import { useCallback, useEffect, useMemo, useState, useRef } from 'react';
import {
  ReactFlow,
  Background,
  Controls,
  MiniMap,
  addEdge,
  useNodesState,
  useEdgesState,
  type Connection,
  type Edge,
  type Node,
  type NodeTypes,
} from '@xyflow/react';
import '@xyflow/react/dist/style.css';
import { Menu, Item, useContextMenu } from 'react-contexify';
import 'react-contexify/dist/ReactContexify.css';
import './App.css';
import ComponentNode from './components/ComponentNode';
import Sidebar, { type ComponentType, type ComponentInstance } from './components/Sidebar';
import PropertiesPanel from './components/PropertiesPanel';
import DebugPanel, { type ExecutionLogEntry } from './components/DebugPanel';
import { initializeBridge, sendToWPF } from './bridge';
import { isTypeCompatible, isConnectionAllowed, getCoercionWarning } from './utils/typeValidation';

// Define custom node types
const nodeTypes: NodeTypes = {
  componentNode: ComponentNode,
};

const MENU_ID = 'node-context-menu';

export interface ComponentTypeData {
  id: number;
  name: string;
  displayName: string;
  category: string;
  icon: string;
  description: string;
  configSchema?: any;
}

export interface StepData {
  id: number;
  stepName: string;
  componentType: ComponentTypeData;
  configuration: string;
}

function App() {
  const [nodes, setNodes, onNodesChange] = useNodesState<Node>([]);
  const [edges, setEdges, onEdgesChange] = useEdgesState<Edge>([]);
  const [componentTypes, setComponentTypes] = useState<ComponentType[]>([]);
  const [componentInstances, setComponentInstances] = useState<ComponentInstance[]>([]);
  const [selectedNode, setSelectedNode] = useState<Node | null>(null);
  const [selectedEdge, setSelectedEdge] = useState<Edge | null>(null);
  const [contextMenuNode, setContextMenuNode] = useState<Node | null>(null);
  const { show } = useContextMenu({ id: MENU_ID });
  
  // Refs to always have current state for bridge callbacks
  const nodesRef = useRef<Node[]>(nodes);
  const edgesRef = useRef<Edge[]>(edges);
  
  // Debug mode state
  const [showDebugPanel, setShowDebugPanel] = useState(false);
  const [debugLogs, setDebugLogs] = useState<ExecutionLogEntry[]>([]);
  const [isRunning, setIsRunning] = useState(false);
  const [isPaused, setIsPaused] = useState(false);
  const [pausedNodeName, setPausedNodeName] = useState<string | undefined>(undefined);
  const [executingNodeId, setExecutingNodeId] = useState<string | null>(null);
  const [nodeStatuses, setNodeStatuses] = useState<Record<string, 'pending' | 'running' | 'success' | 'error' | 'paused'>>({});
  
  // Keep refs in sync with state
  useEffect(() => {
    nodesRef.current = nodes;
    edgesRef.current = edges;
  }, [nodes, edges]);

  // Populate componentTypeId for nodes that don't have it (older workflows)
  useEffect(() => {
    if (componentTypes.length === 0) return;
    
    setNodes(currentNodes => {
      let hasChanges = false;
      const updatedNodes = currentNodes.map(node => {
        const data = node.data as any;
        // If node doesn't have componentTypeId but has componentTypeName, look it up
        if (!data.componentTypeId && data.componentTypeName) {
          const matchingType = componentTypes.find(ct => ct.name === data.componentTypeName);
          if (matchingType) {
            hasChanges = true;
            return {
              ...node,
              data: {
                ...data,
                componentTypeId: matchingType.id,
              },
            };
          }
        }
        return node;
      });
      return hasChanges ? updatedNodes : currentNodes;
    });
  }, [componentTypes]);

  // Initialize bridge and listen for messages from WPF
  useEffect(() => {
    initializeBridge({
      onLoadWorkflow: (workflow: { nodes: Node[]; edges: Edge[] }) => {
        console.log('Loading workflow:', workflow);
        setNodes(workflow.nodes || []);
        setEdges(workflow.edges || []);
      },
      
      onAddComponent: (component: any, position: { x: number; y: number }) => {
        console.log('onAddComponent - component with configSchema:', component);
        const newNode: Node = {
          id: `node-${Date.now()}`,
          type: 'componentNode',
          position,
          data: {
            label: component.displayName,
            icon: component.icon || '',
            componentType: {
              name: component.name,
              category: component.category,
              description: component.description || '',
            },
            componentTypeId: component.id,  // Store ID for saving as instance
            componentTypeName: component.name,  // Use 'name' not 'type' - this is the DB identifier
            configuration: '{}',
            configSchema: component.configSchema,
          },
        };
        console.log('onAddComponent - created node with configSchema:', newNode.data.configSchema);
        setNodes(nds => [...nds, newNode]);
        
        // Notify WPF that a component was added
        sendToWPF('componentAdded', { node: newNode });
      },

      onLoadComponentTypes: (types: ComponentTypeData[]) => {
        console.log('Loading component types:', types);
        console.log('First component type configSchema:', types[0]?.configSchema);
        setComponentTypes(types as ComponentType[]);
      },
      
      onLoadComponentInstances: (instances: ComponentInstance[]) => {
        console.log('App.tsx - onLoadComponentInstances received:', instances);
        console.log('App.tsx - Number of instances:', instances?.length);
        setComponentInstances(instances);
      },

      onGetWorkflow: () => {
        // Use refs to get current state, avoiding closure issues
        const result = {
          nodes: nodesRef.current,
          edges: edgesRef.current,
        };
        console.log('onGetWorkflow called - returning nodes:', result.nodes.length, 'edges:', result.edges.length);
        console.log('onGetWorkflow - edges data:', JSON.stringify(result.edges));
        // Return as JSON string for reliable C# deserialization
        return JSON.stringify(result);
      },

      onClearWorkflow: () => {
        setNodes([]);
        setEdges([]);
      },
      
      // Debug execution handlers
      onExecutionStart: () => {
        setIsRunning(true);
        setDebugLogs([]);
        setNodeStatuses({});
        setShowDebugPanel(true);
      },
      
      onNodeExecutionStart: (data: { nodeId: string; nodeName: string; inputs: any }) => {
        setExecutingNodeId(data.nodeId);
        setNodeStatuses(prev => ({ ...prev, [data.nodeId]: 'running' }));
        setDebugLogs(prev => [...prev, {
          id: `${data.nodeId}-${Date.now()}`,
          nodeId: data.nodeId,
          nodeName: data.nodeName,
          status: 'running',
          timestamp: new Date(),
          inputs: data.inputs
        }]);
      },
      
      onNodeExecutionComplete: (data: { nodeId: string; nodeName: string; outputs: any; duration: number }) => {
        setExecutingNodeId(null);
        setNodeStatuses(prev => ({ ...prev, [data.nodeId]: 'success' }));
        setDebugLogs(prev => prev.map(log => 
          log.nodeId === data.nodeId && log.status === 'running'
            ? { ...log, status: 'success' as const, outputs: data.outputs, duration: data.duration }
            : log
        ));
      },
      
      onNodeExecutionError: (data: { nodeId: string; nodeName: string; error: string; duration: number }) => {
        setExecutingNodeId(null);
        setNodeStatuses(prev => ({ ...prev, [data.nodeId]: 'error' }));
        setDebugLogs(prev => prev.map(log => 
          log.nodeId === data.nodeId && log.status === 'running'
            ? { ...log, status: 'error' as const, error: data.error, duration: data.duration }
            : log
        ));
      },
      
      onExecutionComplete: () => {
        setIsRunning(false);
        setExecutingNodeId(null);
        setIsPaused(false);
        setPausedNodeName(undefined);
      },
      
      onExecutionPaused: (data: { nodeId: string; nodeName: string; inputs: any }) => {
        setIsPaused(true);
        setPausedNodeName(data.nodeName);
        setExecutingNodeId(data.nodeId);
        setNodeStatuses(prev => ({ ...prev, [data.nodeId]: 'paused' }));
        setDebugLogs(prev => [...prev, {
          id: `${data.nodeId}-paused-${Date.now()}`,
          nodeId: data.nodeId,
          nodeName: data.nodeName,
          status: 'paused',
          timestamp: new Date(),
          inputs: data.inputs
        }]);
      },
      
      onExecutionResumed: () => {
        setIsPaused(false);
        setPausedNodeName(undefined);
      },
    });

    // Request initial data
    sendToWPF('ready', {});
  }, []); // Empty dependency array - only run once on mount

  // Validate if a connection is allowed based on type compatibility
  const isValidConnection = useCallback(
    (connection: any): boolean => {
      if (!('source' in connection) || !('target' in connection)) return false;
      
      const sourceNode = nodes.find(n => n.id === connection.source);
      const targetNode = nodes.find(n => n.id === connection.target);
      
      if (!sourceNode || !targetNode) return false;
      
      // Self-connections are not allowed
      if (connection.source === connection.target) return false;
      
      // Get output type from source
      const sourceOutputs = (sourceNode.data as any)?.configSchema?.outputs || [];
      const sourcePort = sourceOutputs.find((o: any) => o.name === connection.sourceHandle);
      const sourceType = sourcePort?.type || 'any';
      
      // Get input type from target
      const targetInputs = (targetNode.data as any)?.configSchema?.inputs || [];
      const targetPort = targetInputs.find((i: any) => i.name === connection.targetHandle);
      const targetType = targetPort?.type || 'any';
      
      // Check if connection is allowed (exact or coercible)
      const allowed = isConnectionAllowed(sourceType, targetType);
      
      if (allowed) {
        const warning = getCoercionWarning(
          sourcePort?.label || connection.sourceHandle || 'Output',
          sourceType,
          targetPort?.label || connection.targetHandle || 'Input',
          targetType
        );
        if (warning) {
          console.warn('Type coercion required:', warning);
        }
      } else {
        console.warn(
          `Cannot connect ${sourcePort?.label || sourceType} to ${targetPort?.label || targetType}: incompatible types`
        );
      }
      
      return allowed;
    },
    [nodes]
  );

  // Handle connection start (for visual feedback)
  const onConnectStart = useCallback(
    (_event: any, params: any) => {
      const { nodeId, handleId } = params;
      const node = nodes.find(n => n.id === nodeId);
      if (!node) return;
      
      const outputs = (node.data as any)?.configSchema?.outputs || [];
      const port = outputs.find((o: any) => o.name === handleId);
      const handleType = port?.type || 'any';
      
      console.log(`Connect start: ${nodeId}/${handleId} (${handleType})`);
    },
    [nodes]
  );

  // Handle connection end (clear visual feedback)
  const onConnectEnd = useCallback(() => {
    console.log('Connect end');
  }, []);

  // Handle connection creation
  const onConnect = useCallback(
    (params: Connection) => {
      // Validate before creating
      if (!isValidConnection(params)) {
        console.warn('Connection rejected: type mismatch');
        return;
      }

      const newEdge: Edge = {
        id: `e${params.source}-${params.target}-${Date.now()}`,
        source: params.source ?? '',
        target: params.target ?? '',
        sourceHandle: params.sourceHandle ?? undefined,
        targetHandle: params.targetHandle ?? undefined,
        animated: false,
      };
      setEdges((eds) => addEdge(newEdge as any, eds));
      
      // Notify WPF about new connection with explicit port mapping
      sendToWPF('connectionCreated', {
        fromStepId: params.source,
        toStepId: params.target,
        sourceHandle: params.sourceHandle,
        targetHandle: params.targetHandle,
      });
    },
    [setEdges, isValidConnection]
  );

  // Handle node click
  const onNodeClick = useCallback((_event: React.MouseEvent, node: Node) => {
    setSelectedNode(node);
    sendToWPF('nodeClicked', { nodeId: node.id, data: node.data });
  }, []);

  // Handle node drag stop (save positions)
  const onNodeDragStop = useCallback((_event: React.MouseEvent, node: Node) => {
    sendToWPF('nodeMoved', {
      nodeId: node.id,
      position: node.position,
    });
  }, []);

  // Handle edge click
  const onEdgeClick = useCallback((_event: React.MouseEvent, edge: Edge) => {
    setSelectedEdge(edge);
    setSelectedNode(null); // Clear node selection when edge is clicked
    sendToWPF('edgeClicked', { edgeId: edge.id, data: edge });
  }, []);

  // Handle deleting selected node or edge with Delete key
  useEffect(() => {
    const handleKeyDown = (event: KeyboardEvent) => {
      // Check if Delete or Backspace key is pressed
      if (event.key === 'Delete' || event.key === 'Backspace') {
        // Prevent default browser behavior for Backspace
        if (event.key === 'Backspace') {
          // Only prevent if not in an input field
          const target = event.target as HTMLElement;
          if (target.tagName === 'INPUT' || target.tagName === 'TEXTAREA' || target.isContentEditable) {
            return;
          }
          event.preventDefault();
        }

        // Delete selected edge first (if any)
        if (selectedEdge) {
          setEdges(eds => eds.filter(e => e.id !== selectedEdge.id));
          sendToWPF('edgeDeleted', { edgeId: selectedEdge.id });
          setSelectedEdge(null);
        }
        // Delete selected node if no edge is selected
        else if (selectedNode) {
          const confirmed = confirm(`Delete node "${selectedNode.data.label}"?`);
          if (confirmed) {
            setNodes(nds => nds.filter(n => n.id !== selectedNode.id));
            // Remove connected edges
            setEdges(eds => eds.filter(e => e.source !== selectedNode.id && e.target !== selectedNode.id));
            sendToWPF('nodeDeleted', { nodeId: selectedNode.id });
            setSelectedNode(null);
          }
        }
      }
    };

    window.addEventListener('keydown', handleKeyDown);
    return () => window.removeEventListener('keydown', handleKeyDown);
  }, [selectedNode, selectedEdge, setNodes, setEdges]);

  // Clear edge selection when clicking on canvas
  const onPaneClick = useCallback(() => {
    setSelectedEdge(null);
    setSelectedNode(null);
  }, []);

  // Handle adding component from sidebar
  const handleAddComponent = useCallback((component: ComponentType | ComponentInstance, isInstance: boolean) => {
    console.log('handleAddComponent - component:', component);
    console.log('handleAddComponent - configSchema:', (component as ComponentType).configSchema);
    
    // Get componentTypeId - for instances, we need to look up the parent type ID
    let componentTypeId: number | undefined;
    let parentType: ComponentType | undefined;
    let configSchema: any;
    
    if (isInstance) {
      const instance = component as ComponentInstance;
      // Use configSchema from instance if available (loaded from DB), otherwise look up parent type
      if (instance.configSchema) {
        configSchema = instance.configSchema;
        componentTypeId = instance.componentTypeId;
      } else {
        // Fallback: find the parent component type by name
        parentType = componentTypes.find(ct => ct.name === instance.componentType);
        componentTypeId = parentType?.id;
        configSchema = parentType?.configSchema;
      }
    } else {
      componentTypeId = (component as ComponentType).id;
      configSchema = (component as ComponentType).configSchema;
    }
    
    const newNode: Node = {
      id: `node-${Date.now()}`,
      type: 'componentNode',
      position: { x: 250, y: 100 },
      data: {
        label: isInstance ? (component as ComponentInstance).name : (component as ComponentType).displayName,
        icon: component.icon,
        componentType: {
          category: isInstance ? 'Instance' : (component as ComponentType).category,
          description: component.description || '',
        },
        componentTypeId: componentTypeId,  // Store ID for saving as instance
        componentTypeName: isInstance ? (component as ComponentInstance).componentType : (component as ComponentType).name,  // DB identifier
        isSharedInstance: isInstance,
        instanceColor: isInstance ? (component as ComponentInstance).color : undefined,
        configuration: isInstance ? (component as ComponentInstance).configuration : '{}',
        configSchema: configSchema,  // Use schema from instance or parent type
      },
    };
    console.log('handleAddComponent - newNode.data.configSchema:', newNode.data.configSchema);
    console.log('handleAddComponent - componentTypeId:', componentTypeId);
    setNodes(nds => [...nds, newNode]);
    sendToWPF('componentAdded', { node: newNode, isInstance });
  }, [setNodes, componentTypes]);

  // Handle updating node from properties panel
  const handleUpdateNode = useCallback((nodeId: string, updates: any) => {
    setNodes(nds => 
      nds.map(node => 
        node.id === nodeId 
          ? { ...node, ...updates }
          : node
      )
    );
    sendToWPF('nodeUpdated', { nodeId, updates });
    setSelectedNode(prev => prev?.id === nodeId ? { ...prev, ...updates } : prev);
  }, [setNodes]);

  // Handle closing properties panel
  const handleCloseProperties = useCallback(() => {
    setSelectedNode(null);
  }, []);

  // Handle context menu on node right-click
  const onNodeContextMenu = useCallback((event: React.MouseEvent, node: Node) => {
    event.preventDefault();
    setContextMenuNode(node);
    show({
      event,
      props: { node }
    });
  }, [show]);

  // Context menu handlers
  const handleDuplicateInstance = useCallback(() => {
    if (!contextMenuNode || !contextMenuNode.data.isSharedInstance) return;
    
    const instanceId = contextMenuNode.data.instanceId;
    const newName = prompt('Enter a name for the duplicated instance:', `${contextMenuNode.data.label} (Copy)`);
    
    if (newName && newName.trim()) {
      sendToWPF('duplicateInstance', { instanceId, newName: newName.trim() });
    }
  }, [contextMenuNode]);

  const handleConvertToIndependent = useCallback(() => {
    if (!contextMenuNode || !contextMenuNode.data.isSharedInstance) return;
    
    const confirmed = confirm('Convert this shared instance to an independent copy?\n\nThis node will no longer be affected by changes to the shared instance.');
    if (confirmed) {
      sendToWPF('convertToIndependent', { nodeId: contextMenuNode.id });
      // Update node to mark as independent
      handleUpdateNode(contextMenuNode.id, {
        data: { ...contextMenuNode.data, isSharedInstance: false }
      });
    }
  }, [contextMenuNode, handleUpdateNode]);

  const handleDeleteNode = useCallback(() => {
    if (!contextMenuNode) return;
    
    const confirmed = confirm(`Delete node "${contextMenuNode.data.label}"?`);
    if (confirmed) {
      setNodes(nds => nds.filter(n => n.id !== contextMenuNode.id));
      // Remove connected edges
      setEdges(eds => eds.filter(e => e.source !== contextMenuNode.id && e.target !== contextMenuNode.id));
      sendToWPF('nodeDeleted', { nodeId: contextMenuNode.id });
      if (selectedNode?.id === contextMenuNode.id) {
        setSelectedNode(null);
      }
    }
  }, [contextMenuNode, selectedNode, setNodes, setEdges]);

  const handleSaveAsInstance = useCallback(() => {
    if (!contextMenuNode) return;
    
    console.log('handleSaveAsInstance - contextMenuNode.data:', contextMenuNode.data);
    
    const componentTypeId = (contextMenuNode.data as any).componentTypeId;
    
    if (!componentTypeId) {
      alert('Error: Unable to save instance - component type ID is missing. This may be an older workflow. Try re-adding the component.');
      console.error('Missing componentTypeId in node data:', contextMenuNode.data);
      return;
    }
    
    const name = prompt('Enter a name for this component instance:', `${contextMenuNode.data.label} Instance`);
    
    if (name && name.trim()) {
      const configuration = (contextMenuNode.data as any).configuration || '{}';
      const componentType = (contextMenuNode.data as any).componentType;
      
      console.log('Saving instance:', {
        componentTypeId,
        name: name.trim(),
        description: componentType?.description || '',
        configuration,
        icon: (contextMenuNode.data as any).icon || '',
        color: (contextMenuNode.data as any).instanceColor || '#666'
      });
      
      sendToWPF('saveAsInstance', {
        componentTypeId,
        name: name.trim(),
        description: componentType?.description || '',
        configuration,
        icon: (contextMenuNode.data as any).icon || '',
        color: (contextMenuNode.data as any).instanceColor || '#666'
      });
    }
  }, [contextMenuNode]);

  // Debug mode handlers
  const handleRunDebug = useCallback(() => {
    setShowDebugPanel(true);
    setDebugLogs([]);
    setNodeStatuses({});
    sendToWPF('runDebug', { nodes, edges });
  }, [nodes, edges]);

  const handleClearLogs = useCallback(() => {
    setDebugLogs([]);
    setNodeStatuses({});
    setIsPaused(false);
    setPausedNodeName(undefined);
  }, []);

  const handleCopyLogs = useCallback(() => {
    const logText = debugLogs.map(log => {
      let entry = `[${log.timestamp.toISOString()}] ${log.status.toUpperCase()} - ${log.nodeName}`;
      if (log.duration) entry += ` (${log.duration}ms)`;
      if (log.inputs) entry += `\n  Inputs: ${JSON.stringify(log.inputs)}`;
      if (log.outputs) entry += `\n  Outputs: ${JSON.stringify(log.outputs)}`;
      if (log.error) entry += `\n  Error: ${log.error}`;
      return entry;
    }).join('\n\n');
    
    navigator.clipboard.writeText(logText);
  }, [debugLogs]);

  const handleDebugStep = useCallback(() => {
    sendToWPF('debugStep', {});
  }, []);

  const handleDebugPauseResume = useCallback(() => {
    if (isPaused) {
      sendToWPF('debugResume', {});
      setIsPaused(false);
      setPausedNodeName(undefined);
    } else {
      sendToWPF('debugPause', {});
    }
  }, [isPaused]);

  // Apply execution status styling to nodes
  const styledNodes = useMemo(() => {
    return nodes.map(node => {
      const status = nodeStatuses[node.id];
      let className = '';
      if (status === 'paused') className = 'node-paused';
      else if (executingNodeId === node.id) className = 'node-executing';
      else if (status === 'success') className = 'node-success';
      else if (status === 'error') className = 'node-error';
      
      return className ? { ...node, className } : node;
    });
  }, [nodes, nodeStatuses, executingNodeId]);

  // Apply selection and type-compatibility styling to edges
  const styledEdges = useMemo(() => {
    return edges.map(edge => {
      const sourceNode = nodes.find(n => n.id === edge.source);
      const targetNode = nodes.find(n => n.id === edge.target);
      
      let edgeColor = '#0078d4'; // Default blue
      let edgeStyle: any = { stroke: edgeColor, strokeWidth: 2 };
      
      // Check type compatibility
      if (sourceNode && targetNode && edge.sourceHandle && edge.targetHandle) {
        const sourceOutputs = (sourceNode.data as any)?.configSchema?.outputs || [];
        const sourcePort = sourceOutputs.find((o: any) => o.name === edge.sourceHandle);
        const sourceType = sourcePort?.type || 'any';
        
        const targetInputs = (targetNode.data as any)?.configSchema?.inputs || [];
        const targetPort = targetInputs.find((i: any) => i.name === edge.targetHandle);
        const targetType = targetPort?.type || 'any';
        
        const compatibility = isTypeCompatible(sourceType, targetType);
        
        if (compatibility === 'coercible') {
          // Dashed orange for type coercion
          edgeStyle = { 
            stroke: '#f59e0b', 
            strokeWidth: 2,
            strokeDasharray: '5,5'
          };
        } else if (compatibility === 'incompatible') {
          // Dashed red for invalid connections (legacy)
          edgeStyle = {
            stroke: '#ef4444',
            strokeWidth: 2,
            strokeDasharray: '5,5'
          };
        }
      }
      
      // Apply selection styling on top
      if (selectedEdge?.id === edge.id) {
        edgeStyle = { ...edgeStyle, stroke: '#00d4ff', strokeWidth: 3 };
      }
      
      return {
        ...edge,
        selected: selectedEdge?.id === edge.id,
        style: edgeStyle
      };
    });
  }, [edges, selectedEdge, nodes]);

  return (
    <div className="app-container">
      {/* Debug Toolbar */}
      <div className="debug-toolbar">
        <button 
          className={`toolbar-btn run-btn ${isRunning ? 'running' : ''}`}
          onClick={handleRunDebug}
          disabled={isRunning || nodes.length === 0}
          title="Run workflow and show logs"
        >
          {isRunning ? '⏳ Running...' : '▶️ Run & Show Logs'}
        </button>
        <button 
          className="toolbar-btn save-btn"
          onClick={() => sendToWPF('workflowSaved', { nodes, edges })}
          title="Save workflow"
        >
          💾 Save
        </button>
        <button 
          className={`toolbar-btn logs-btn ${showDebugPanel ? 'active' : ''}`}
          onClick={() => setShowDebugPanel(!showDebugPanel)}
          title="Toggle debug panel"
        >
          🔍 Logs {debugLogs.length > 0 && `(${debugLogs.length})`}
        </button>
      </div>
      
      <div className="main-content">
        <Sidebar 
          componentTypes={componentTypes}
          componentInstances={componentInstances}
          onAddComponent={handleAddComponent}
        />
        <div className="canvas-container">
        <ReactFlow
        nodes={styledNodes}
        edges={styledEdges}
        onNodesChange={onNodesChange}
        onEdgesChange={onEdgesChange}
        onConnect={onConnect}
        onConnectStart={onConnectStart}
        onConnectEnd={onConnectEnd}
        isValidConnection={isValidConnection}
        onNodeClick={onNodeClick}
        onNodeDragStop={onNodeDragStop}
        onEdgeClick={onEdgeClick}
        onNodeContextMenu={onNodeContextMenu}
        onPaneClick={onPaneClick}
        nodeTypes={nodeTypes}
        fitView
        attributionPosition="bottom-left"
      >
        <Background />
        <Controls />
        <MiniMap
          nodeColor={(node: Node) => {
            const category = (node.data as any)?.componentType?.category;
            switch (category) {
              case 'DataSource': return '#3b82f6';
              case 'Action': return '#10b981';
              case 'Logic': return '#f59e0b';
              default: return '#6b7280';
            }
          }}
          maskColor="rgba(0, 0, 0, 0.6)"
        />
      </ReactFlow>
      </div>
      <PropertiesPanel 
        selectedNode={selectedNode}
        onUpdateNode={handleUpdateNode}
        onClose={handleCloseProperties}
      />
      </div>
      
      <Menu id={MENU_ID} theme="dark">
        {((contextMenuNode?.data as any)?.isSharedInstance) && (
          <>
            <Item onClick={handleDuplicateInstance}>
              <span>🔗 Duplicate Instance</span>
            </Item>
            <Item onClick={handleConvertToIndependent}>
              <span>📋 Convert to Independent Copy</span>
            </Item>
          </>
        )}
        {!((contextMenuNode?.data as any)?.isSharedInstance) && (
          <Item onClick={handleSaveAsInstance}>
            <span>💾 Save as Reusable Instance</span>
          </Item>
        )}
        <Item onClick={handleDeleteNode}>
          <span style={{ color: '#ef4444' }}>🗑️ Delete Node</span>
        </Item>
      </Menu>
      
      {/* Debug Panel */}
      <DebugPanel
        isVisible={showDebugPanel}
        logs={debugLogs}
        isRunning={isRunning}
        isPaused={isPaused}
        pausedNodeName={pausedNodeName}
        onClose={() => setShowDebugPanel(false)}
        onClear={handleClearLogs}
        onCopyLogs={handleCopyLogs}
        onStep={handleDebugStep}
        onPauseResume={handleDebugPauseResume}
      />
    </div>
  );
}

export default App;
