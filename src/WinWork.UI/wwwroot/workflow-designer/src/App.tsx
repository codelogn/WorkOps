import { useCallback, useEffect, useState } from 'react';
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
import { initializeBridge, sendToWPF } from './bridge';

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
  const [contextMenuNode, setContextMenuNode] = useState<Node | null>(null);
  const { show } = useContextMenu({ id: MENU_ID });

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
          id: `new-${Date.now()}`,
          type: 'componentNode',
          position,
          data: {
            label: component.displayName,
            icon: component.icon || '',
            componentType: {
              category: component.category,
              description: component.description || '',
            },
            componentTypeName: component.type,  // For database lookups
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
        setComponentInstances(instances);
      },

      onGetWorkflow: () => {
        // Return current workflow state as JSON
        return {
          nodes,
          edges,
        };
      },

      onClearWorkflow: () => {
        setNodes([]);
        setEdges([]);
      },
    });

    // Request initial data
    sendToWPF('ready', {});
  }, [setNodes, setEdges, nodes, edges]);

  // Handle connection creation
  const onConnect = useCallback(
    (params: Connection) => {
      const newEdge: Edge = {
        id: `e${params.source}-${params.target}-${Date.now()}`,
        source: params.source ?? '',
        target: params.target ?? '',
        animated: false,
      };
      setEdges((eds) => addEdge(newEdge as any, eds));
      
      // Notify WPF about new connection
      sendToWPF('connectionCreated', {
        fromStepId: params.source,
        toStepId: params.target,
        sourceHandle: params.sourceHandle,
        targetHandle: params.targetHandle,
      });
    },
    [setEdges]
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
    sendToWPF('edgeClicked', { edgeId: edge.id, data: edge });
  }, []);

  // Handle adding component from sidebar
  const handleAddComponent = useCallback((component: ComponentType | ComponentInstance, isInstance: boolean) => {
    console.log('handleAddComponent - component:', component);
    console.log('handleAddComponent - configSchema:', (component as ComponentType).configSchema);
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
        isSharedInstance: isInstance,
        instanceColor: isInstance ? (component as ComponentInstance).color : undefined,
        configuration: isInstance ? (component as ComponentInstance).configuration : '{}',
        configSchema: isInstance ? {} : (component as ComponentType).configSchema,
      },
    };
    console.log('handleAddComponent - newNode.data.configSchema:', newNode.data.configSchema);
    setNodes(nds => [...nds, newNode]);
    sendToWPF('componentAdded', { node: newNode, isInstance });
  }, [setNodes]);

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
    
    const name = prompt('Enter a name for this component instance:', `${contextMenuNode.data.label} Instance`);
    
    if (name && name.trim()) {
      const componentTypeId = (contextMenuNode.data as any).componentTypeId || 1;
      const configuration = (contextMenuNode.data as any).configuration || '{}';
      const componentType = (contextMenuNode.data as any).componentType;
      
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

  return (
    <div className="app-container">
      <Sidebar 
        componentTypes={componentTypes}
        componentInstances={componentInstances}
        onAddComponent={handleAddComponent}
      />
      <div className="canvas-container">
      <ReactFlow
        nodes={nodes}
        edges={edges}
        onNodesChange={onNodesChange}
        onEdgesChange={onEdgesChange}
        onConnect={onConnect}
        onNodeClick={onNodeClick}
        onNodeDragStop={onNodeDragStop}
        onEdgeClick={onEdgeClick}
        onNodeContextMenu={onNodeContextMenu}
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
    </div>
  );
}

export default App;
