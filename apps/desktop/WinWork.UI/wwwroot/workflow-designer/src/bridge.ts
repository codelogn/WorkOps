// Bridge for communication between WPF (C#) and React

interface MessageHandlers {
  onLoadWorkflow?: (data: any) => void;
  onAddComponent?: (componentType: any, position: { x: number; y: number }) => void;
  onLoadComponentTypes?: (types: any[]) => void;
  onLoadComponentInstances?: (instances: any[]) => void;
  onGetWorkflow?: () => any;
  onClearWorkflow?: () => void;
  // Debug execution handlers
  onExecutionStart?: () => void;
  onNodeExecutionStart?: (data: { nodeId: string; nodeName: string; inputs: any }) => void;
  onNodeExecutionComplete?: (data: { nodeId: string; nodeName: string; outputs: any; duration: number }) => void;
  onNodeExecutionError?: (data: { nodeId: string; nodeName: string; error: string; duration: number }) => void;
  onExecutionComplete?: () => void;
  // Debug pause/resume handlers
  onExecutionPaused?: (data: { nodeId: string; nodeName: string; inputs: any }) => void;
  onExecutionResumed?: () => void;
  // Version history handlers
  onVersionHistoryLoaded?: (data: { instanceId: number; versions: InstanceVersion[] }) => void;
  onRollbackComplete?: (data: { success: boolean; instanceId?: number; error?: string }) => void;
}

export interface InstanceVersion {
  id: number;
  componentInstanceId: number;
  versionNumber: number;
  configuration: string;
  changeNotes?: string;
  createdAt: string;
}

let messageHandlers: MessageHandlers = {};

// Initialize the bridge
export function initializeBridge(handlers: MessageHandlers) {
  messageHandlers = handlers;

  // Expose functions to C# via window object
  (window as any).loadWorkflow = (workflow: any) => {
    console.log('loadWorkflow called from C#:', workflow);
    messageHandlers.onLoadWorkflow?.(workflow);
  };

  (window as any).addComponent = (component: any) => {
    console.log('addComponent called from C#:', component);
    const position = { x: 100, y: 100 }; // Default position
    messageHandlers.onAddComponent?.(component, position);
  };

  (window as any).getWorkflow = () => {
    console.log('getWorkflow called from C#');
    return messageHandlers.onGetWorkflow?.() || null;
  };

  (window as any).clearWorkflow = () => {
    console.log('clearWorkflow called from C#');
    messageHandlers.onClearWorkflow?.();
  };

  (window as any).loadComponentTypes = (types: any[]) => {
    console.log('loadComponentTypes called from C#:', types);
    messageHandlers.onLoadComponentTypes?.(types);
  };

  (window as any).loadComponentInstances = (instances: any[]) => {
    console.log('loadComponentInstances called from C#:', instances);
    messageHandlers.onLoadComponentInstances?.(instances);
  };

  (window as any).onDeleteInstanceConfirmation = (data: any) => {
    console.log('onDeleteInstanceConfirmation called from C#:', data);
    // This will be handled by the context menu component
    const event = new CustomEvent('deleteInstanceConfirmation', { detail: data });
    window.dispatchEvent(event);
  };

  // Debug execution functions for WPF to call
  (window as any).onExecutionStart = () => {
    console.log('onExecutionStart called from C#');
    messageHandlers.onExecutionStart?.();
  };

  (window as any).onNodeExecutionStart = (data: { nodeId: string; nodeName: string; inputs: any }) => {
    console.log('onNodeExecutionStart called from C#:', data);
    messageHandlers.onNodeExecutionStart?.(data);
  };

  (window as any).onNodeExecutionComplete = (data: { nodeId: string; nodeName: string; outputs: any; duration: number }) => {
    console.log('onNodeExecutionComplete called from C#:', data);
    messageHandlers.onNodeExecutionComplete?.(data);
  };

  (window as any).onNodeExecutionError = (data: { nodeId: string; nodeName: string; error: string; duration: number }) => {
    console.log('onNodeExecutionError called from C#:', data);
    messageHandlers.onNodeExecutionError?.(data);
  };

  (window as any).onExecutionComplete = () => {
    console.log('onExecutionComplete called from C#');
    messageHandlers.onExecutionComplete?.();
  };

  (window as any).onExecutionPaused = (data: { nodeId: string; nodeName: string; inputs: any }) => {
    console.log('onExecutionPaused called from C#:', data);
    messageHandlers.onExecutionPaused?.(data);
  };

  (window as any).onExecutionResumed = () => {
    console.log('onExecutionResumed called from C#');
    messageHandlers.onExecutionResumed?.();
  };

  // Version history functions for WPF to call
  (window as any).onVersionHistoryLoaded = (data: { instanceId: number; versions: InstanceVersion[] }) => {
    console.log('onVersionHistoryLoaded called from C#:', data);
    messageHandlers.onVersionHistoryLoaded?.(data);
    // Also dispatch an event for components listening
    const event = new CustomEvent('versionHistoryLoaded', { detail: data });
    window.dispatchEvent(event);
  };

  (window as any).onRollbackComplete = (data: { success: boolean; instanceId?: number; error?: string }) => {
    console.log('onRollbackComplete called from C#:', data);
    messageHandlers.onRollbackComplete?.(data);
    // Also dispatch an event for components listening
    const event = new CustomEvent('rollbackComplete', { detail: data });
    window.dispatchEvent(event);
  };

  // Listen for messages from WPF via WebView2
  if (typeof window.chrome !== 'undefined' && window.chrome.webview) {
    window.chrome.webview.addEventListener('message', (event: any) => {
      handleMessage(event.data);
    });
  } else {
    // Development mode - listen for postMessage
    window.addEventListener('message', (event) => {
      if (event.data && event.data.type) {
        handleMessage(event.data);
      }
    });
  }
}

// Handle incoming messages from WPF
function handleMessage(message: any) {
  console.log('Received from WPF:', message);

  switch (message.type) {
    case 'loadWorkflow':
      messageHandlers.onLoadWorkflow?.(message.data);
      break;
    case 'addComponent':
      messageHandlers.onAddComponent?.(message.data.componentType, message.data.position);
      break;
    case 'loadComponentTypes':
      messageHandlers.onLoadComponentTypes?.(message.data);
      break;
    case 'loadComponentInstances':
      messageHandlers.onLoadComponentInstances?.(message.data);
      break;
    default:
      console.warn('Unknown message type:', message.type);
  }
}

// Send message to WPF
export function sendToWPF(type: string, data: any) {
  const message = { type, data };
  console.log('Sending to WPF:', message);

  if (typeof window.chrome !== 'undefined' && window.chrome.webview) {
    // Production - send via WebView2
    window.chrome.webview.postMessage(message);
  } else {
    // Development mode - log to console
    console.log('[DEV MODE] Would send to WPF:', message);
  }
}

// TypeScript declaration for chrome.webview
declare global {
  interface Window {
    chrome: {
      webview: {
        postMessage: (message: any) => void;
        addEventListener: (event: string, callback: (event: any) => void) => void;
      };
    };
    loadWorkflow: (workflow: any) => void;
    addComponent: (component: any) => void;
    getWorkflow: () => any;
    clearWorkflow: () => void;
    loadComponentTypes: (types: any[]) => void;
    loadComponentInstances: (instances: any[]) => void;
    onDeleteInstanceConfirmation: (data: any) => void;
    // Debug execution functions
    onExecutionStart: () => void;
    onNodeExecutionStart: (data: { nodeId: string; nodeName: string; inputs: any }) => void;
    onNodeExecutionComplete: (data: { nodeId: string; nodeName: string; outputs: any; duration: number }) => void;
    onNodeExecutionError: (data: { nodeId: string; nodeName: string; error: string; duration: number }) => void;
    onExecutionComplete: () => void;
    // Version history functions
    onVersionHistoryLoaded: (data: { instanceId: number; versions: InstanceVersion[] }) => void;
    onRollbackComplete: (data: { success: boolean; instanceId?: number; error?: string }) => void;
  }
}

// Helper functions for version history
export function getVersionHistory(instanceId: number) {
  sendToWPF('getVersionHistory', { instanceId });
}

export function rollbackToVersion(instanceId: number, versionId: number, changeNotes?: string) {
  sendToWPF('rollbackVersion', { instanceId, versionId, changeNotes });
}
