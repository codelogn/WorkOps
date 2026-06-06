"""Component models: ComponentType, ComponentInstance, InstanceVersion."""
from datetime import datetime, timezone
from app.database import db


class ComponentType(db.Model):
    __tablename__ = 'component_types'
    
    id = db.Column(db.Integer, primary_key=True, autoincrement=True)
    user_id = db.Column(db.Integer, db.ForeignKey('users.id'), nullable=False, index=True)
    
    name = db.Column(db.String(255), nullable=False)
    category = db.Column(db.String(100), nullable=True)
    display_name = db.Column(db.String(255), nullable=True)
    description = db.Column(db.Text, nullable=True)
    icon = db.Column(db.String(500), nullable=True)
    config_schema = db.Column(db.Text, nullable=True)
    is_built_in = db.Column(db.Boolean, default=False)
    is_enabled = db.Column(db.Boolean, default=True)
    executor_class = db.Column(db.String(500), nullable=True)
    created_at = db.Column(db.DateTime, default=lambda: datetime.now(timezone.utc))
    updated_at = db.Column(db.DateTime, default=lambda: datetime.now(timezone.utc),
                           onupdate=lambda: datetime.now(timezone.utc))
    
    # Sync tracking
    local_id = db.Column(db.Integer, nullable=True)
    sync_version = db.Column(db.Integer, default=1)
    last_synced_at = db.Column(db.DateTime, nullable=True)
    
    instances = db.relationship('ComponentInstance', backref='component_type', lazy='dynamic')
    
    __table_args__ = (
        db.UniqueConstraint('user_id', 'name', name='uq_component_types_user_name'),
    )
    
    def to_dict(self):
        return {
            'id': self.id,
            'name': self.name,
            'category': self.category,
            'display_name': self.display_name,
            'description': self.description,
            'icon': self.icon,
            'config_schema': self.config_schema,
            'is_built_in': self.is_built_in,
            'is_enabled': self.is_enabled,
            'executor_class': self.executor_class,
            'created_at': self.created_at.isoformat() if self.created_at else None,
            'updated_at': self.updated_at.isoformat() if self.updated_at else None,
            'local_id': self.local_id,
            'sync_version': self.sync_version,
        }


class ComponentInstance(db.Model):
    __tablename__ = 'component_instances'
    
    id = db.Column(db.Integer, primary_key=True, autoincrement=True)
    user_id = db.Column(db.Integer, db.ForeignKey('users.id'), nullable=False, index=True)
    component_type_id = db.Column(db.Integer, db.ForeignKey('component_types.id'), nullable=False)
    
    name = db.Column(db.String(255), nullable=False)
    description = db.Column(db.Text, nullable=True)
    configuration = db.Column(db.Text, nullable=True)
    icon = db.Column(db.String(500), nullable=True)
    color = db.Column(db.String(50), nullable=True)
    version = db.Column(db.Integer, default=1)
    created_at = db.Column(db.DateTime, default=lambda: datetime.now(timezone.utc))
    updated_at = db.Column(db.DateTime, default=lambda: datetime.now(timezone.utc),
                           onupdate=lambda: datetime.now(timezone.utc))
    
    # Sync tracking
    local_id = db.Column(db.Integer, nullable=True)
    sync_version = db.Column(db.Integer, default=1)
    last_synced_at = db.Column(db.DateTime, nullable=True)
    
    version_history = db.relationship('InstanceVersion', backref='component_instance', 
                                      lazy='dynamic', cascade='all, delete-orphan')
    
    def to_dict(self):
        return {
            'id': self.id,
            'component_type_id': self.component_type_id,
            'name': self.name,
            'description': self.description,
            'configuration': self.configuration,
            'icon': self.icon,
            'color': self.color,
            'version': self.version,
            'created_at': self.created_at.isoformat() if self.created_at else None,
            'updated_at': self.updated_at.isoformat() if self.updated_at else None,
            'local_id': self.local_id,
            'sync_version': self.sync_version,
        }


class InstanceVersion(db.Model):
    __tablename__ = 'instance_versions'
    
    id = db.Column(db.Integer, primary_key=True, autoincrement=True)
    component_instance_id = db.Column(db.Integer, db.ForeignKey('component_instances.id', ondelete='CASCADE'), 
                                       nullable=False)
    
    version_number = db.Column(db.Integer, nullable=False)
    configuration = db.Column(db.Text, nullable=True)
    change_notes = db.Column(db.Text, nullable=True)
    created_at = db.Column(db.DateTime, default=lambda: datetime.now(timezone.utc))
    
    # Sync tracking
    local_id = db.Column(db.Integer, nullable=True)
    sync_version = db.Column(db.Integer, default=1)
    
    def to_dict(self):
        return {
            'id': self.id,
            'component_instance_id': self.component_instance_id,
            'version_number': self.version_number,
            'configuration': self.configuration,
            'change_notes': self.change_notes,
            'created_at': self.created_at.isoformat() if self.created_at else None,
            'local_id': self.local_id,
            'sync_version': self.sync_version,
        }
