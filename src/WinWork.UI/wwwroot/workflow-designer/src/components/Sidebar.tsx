import { useState } from 'react';
import './Sidebar.css';

export interface ComponentType {
  id: number;
  name: string;
  displayName: string;
  category: string;
  icon: string;
  description: string;
  configSchema: any;
}

export interface ComponentInstance {
  id: number;
  componentTypeId: number;
  componentType: string;  // The component type name (e.g., 'form_input', 'display_modal')
  name: string;
  description: string;
  icon: string;
  color: string;
  configuration: string;
  configSchema?: any;  // Schema from parent ComponentType for rendering form fields
}

interface SidebarProps {
  componentTypes: ComponentType[];
  componentInstances: ComponentInstance[];
  onAddComponent: (component: ComponentType | ComponentInstance, isInstance: boolean) => void;
}

export default function Sidebar({ componentTypes, componentInstances, onAddComponent }: SidebarProps) {
  const [searchTerm, setSearchTerm] = useState('');
  const [expandedSection, setExpandedSection] = useState<string | null>(null); // Both sections can be expanded
  const [expandedCategories, setExpandedCategories] = useState<Set<string>>(new Set(['Input/Output', 'Logic & Flow']));

  // Langflow-style category configuration with order and colors
  const CATEGORY_CONFIG: Record<string, { icon: string; color: string; order: number }> = {
    'Input/Output': { icon: '📥', color: '#3b82f6', order: 1 },
    'Logic & Flow': { icon: '🔀', color: '#f59e0b', order: 2 },
    'Variables': { icon: '📌', color: '#ec4899', order: 3 },
    'Data Processing': { icon: '⚙️', color: '#8b5cf6', order: 4 },
    'Web & APIs': { icon: '🌐', color: '#10b981', order: 5 },
    'Databases': { icon: '💾', color: '#6366f1', order: 6 },
    'Files': { icon: '📁', color: '#f97316', order: 7 },
    'Utilities': { icon: '🛠️', color: '#6b7280', order: 8 },
    // Legacy category mappings
    'Logic': { icon: '🧠', color: '#f59e0b', order: 100 },
    'DataSource': { icon: '📊', color: '#3b82f6', order: 101 },
    'Action': { icon: '⚡', color: '#10b981', order: 102 },
    'Input': { icon: '📝', color: '#3b82f6', order: 103 },
  };

  // Group components by category
  const groupedComponents = componentTypes.reduce((acc, component) => {
    if (!acc[component.category]) {
      acc[component.category] = [];
    }
    acc[component.category].push(component);
    return acc;
  }, {} as Record<string, ComponentType[]>);

  // Sort categories by configured order
  const sortedCategories = Object.keys(groupedComponents).sort((a, b) => {
    const orderA = CATEGORY_CONFIG[a]?.order ?? 999;
    const orderB = CATEGORY_CONFIG[b]?.order ?? 999;
    return orderA - orderB;
  });

  // Filter components based on search
  const filteredComponents = sortedCategories.reduce((acc, category) => {
    const components = groupedComponents[category];
    const filtered = components.filter(c => 
      c.displayName.toLowerCase().includes(searchTerm.toLowerCase()) ||
      c.description.toLowerCase().includes(searchTerm.toLowerCase()) ||
      c.name.toLowerCase().includes(searchTerm.toLowerCase())
    );
    if (filtered.length > 0) {
      acc[category] = filtered;
    }
    return acc;
  }, {} as Record<string, ComponentType[]>);

  // Filter instances based on search
  const filteredInstances = componentInstances.filter(inst => {
    const name = inst.name || '';
    const description = inst.description || '';
    const searchLower = searchTerm.toLowerCase();
    return name.toLowerCase().includes(searchLower) || 
           description.toLowerCase().includes(searchLower);
  });
  
  console.log('Sidebar - componentInstances:', componentInstances);
  console.log('Sidebar - filteredInstances:', filteredInstances);
  console.log('Sidebar - expandedSection:', expandedSection);

  const toggleSection = (section: string) => {
    setExpandedSection(expandedSection === section ? null : section);
  };

  const toggleCategory = (category: string) => {
    const newExpanded = new Set(expandedCategories);
    if (newExpanded.has(category)) {
      newExpanded.delete(category);
    } else {
      newExpanded.add(category);
    }
    setExpandedCategories(newExpanded);
  };

  const getCategoryConfig = (category: string) => {
    return CATEGORY_CONFIG[category] || { icon: '📦', color: '#6b7280', order: 999 };
  };

  return (
    <div className="sidebar langflow-sidebar">
      <div className="sidebar-header">
        <h3>🔧 Workflow Designer</h3>
        <div className="search-box">
          <span className="search-icon">🔍</span>
          <input
            type="text"
            placeholder="Search components..."
            value={searchTerm}
            onChange={(e) => setSearchTerm(e.target.value)}
          />
          {searchTerm && (
            <button className="clear-search" onClick={() => setSearchTerm('')}>×</button>
          )}
        </div>
      </div>

      <div className="sidebar-content">
        {/* Component Types Section */}
        <div className="main-section">
          <div 
            className={`section-header ${expandedSection === 'Components' || expandedSection === null ? 'expanded' : ''}`}
            onClick={() => toggleSection('Components')}
          >
            <span className="section-icon">🧩</span>
            <span className="section-name">Components</span>
            <span className="section-count">{componentTypes.length}</span>
            <span className="expand-icon">{expandedSection === 'Components' || expandedSection === null ? '▼' : '▶'}</span>
          </div>
          
          {(expandedSection === 'Components' || expandedSection === null) && (
            <div className="section-content">
              {Object.entries(filteredComponents).map(([category, components]) => {
                const config = getCategoryConfig(category);
                const isExpanded = expandedCategories.has(category);
                
                return (
                  <div key={category} className="category-section">
                    <div 
                      className={`category-header ${isExpanded ? 'expanded' : ''}`}
                      onClick={() => toggleCategory(category)}
                      style={{ '--category-color': config.color } as React.CSSProperties}
                    >
                      <span className="category-icon">{config.icon}</span>
                      <span className="category-name">{category}</span>
                      <span className="category-count">{components.length}</span>
                      <span className="expand-icon">{isExpanded ? '▼' : '▶'}</span>
                    </div>
                    
                    {isExpanded && (
                      <div className="component-list">
                        {components.map((component) => (
                          <div
                            key={component.id}
                            className="component-item"
                            draggable
                            onDragStart={(e) => {
                              e.dataTransfer.setData('application/reactflow', JSON.stringify({ ...component, isInstance: false }));
                              e.dataTransfer.effectAllowed = 'move';
                            }}
                            onClick={() => onAddComponent(component, false)}
                            style={{ '--component-color': config.color } as React.CSSProperties}
                          >
                            <span className="component-icon">{component.icon}</span>
                            <div className="component-info">
                              <div className="component-name">{component.displayName}</div>
                              <div className="component-description">{component.description}</div>
                            </div>
                          </div>
                        ))}
                      </div>
                    )}
                  </div>
                );
              })}

              {Object.keys(filteredComponents).length === 0 && searchTerm && (
                <div className="empty-state">
                  <p>No components found for "{searchTerm}"</p>
                </div>
              )}
            </div>
          )}
        </div>

        {/* Component Instances Section */}
        <div className="main-section">
          <div 
            className={`section-header ${expandedSection === 'Instances' || expandedSection === null ? 'expanded' : ''}`}
            onClick={() => toggleSection('Instances')}
          >
            <span className="section-icon">⭐</span>
            <span className="section-name">My Instances</span>
            <span className="section-count">{componentInstances.length}</span>
            <span className="expand-icon">{expandedSection === 'Instances' || expandedSection === null ? '▼' : '▶'}</span>
          </div>
          
          {(expandedSection === 'Instances' || expandedSection === null) && (
            <div className="section-content">
              {filteredInstances.length === 0 ? (
                <div className="empty-state">
                  <p>No saved instances yet</p>
                  <small>Right-click a component to save as instance</small>
                </div>
              ) : (
                <div className="instance-list">
                  {filteredInstances.map((instance) => (
                    <div
                      key={instance.id}
                      className="component-item instance-item"
                      style={{ '--component-color': instance.color || '#0078d4' } as React.CSSProperties}
                      draggable
                      onDragStart={(e) => {
                        e.dataTransfer.setData('application/reactflow', JSON.stringify({ ...instance, isInstance: true }));
                        e.dataTransfer.effectAllowed = 'move';
                      }}
                      onClick={() => onAddComponent(instance, true)}
                    >
                      <span className="component-icon">{instance.icon}</span>
                      <div className="component-info">
                        <div className="component-name">
                          {instance.name}
                          <span className="instance-badge">🔗</span>
                        </div>
                        <div className="component-description">{instance.description}</div>
                      </div>
                    </div>
                  ))}
                </div>
              )}
            </div>
          )}
        </div>
      </div>
    </div>
  );
}
