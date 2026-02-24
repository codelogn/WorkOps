"""AppStep and StepConnection models."""
from datetime import datetime, timezone
from app.database import db


class AppStep(db.Model):
    __tablename__ = 'app_steps'
    
    id = db.Column(db.Integer, primary_key=True, autoincrement=True)
    user_id = db.Column(db.Integer, db.ForeignKey('users.id'), nullable=False, index=True)
    app_id = db.Column(db.Integer, db.ForeignKey('apps.id', ondelete='CASCADE'), nullable=False)
    component_type_id = db.Column(db.Integer, db.ForeignKey('component_types.id'), nullable=True)
    
    step_name = db.Column(db.String(255), nullable=True)
    step_order = db.Column(db.Integer, default=0)
    configuration = db.Column(db.Text, nullable=True)
    position_x = db.Column(db.Float, default=0)
    position_y = db.Column(db.Float, default=0)
    component_instance_id = db.Column(db.Integer, db.ForeignKey('component_instances.id'), nullable=True)
    instance_version = db.Column(db.Integer, nullable=True)
    invoked_app_id = db.Column(db.Integer, db.ForeignKey('apps.id'), nullable=True)
    
    # Sync tracking
    local_id = db.Column(db.Integer, nullable=True)
    sync_version = db.Column(db.Integer, default=1)
    
    # Relationships
    component_type = db.relationship('ComponentType', foreign_keys=[component_type_id])
    component_instance = db.relationship('ComponentInstance', foreign_keys=[component_instance_id])
    invoked_app = db.relationship('App', foreign_keys=[invoked_app_id])
    outgoing_connections = db.relationship('StepConnection', foreign_keys='StepConnection.from_step_id',
                                          backref='from_step', lazy='joined', cascade='all, delete-orphan')
    incoming_connections = db.relationship('StepConnection', foreign_keys='StepConnection.to_step_id',
                                          backref='to_step', lazy='joined', cascade='all, delete-orphan')
    
    def to_dict(self):
        return {
            'id': self.id,
            'app_id': self.app_id,
            'component_type_id': self.component_type_id,
            'step_name': self.step_name,
            'step_order': self.step_order,
            'configuration': self.configuration,
            'position_x': self.position_x,
            'position_y': self.position_y,
            'component_instance_id': self.component_instance_id,
            'instance_version': self.instance_version,
            'invoked_app_id': self.invoked_app_id,
            'local_id': self.local_id,
            'sync_version': self.sync_version,
            'component_type': self.component_type.to_dict() if self.component_type else None,
        }


class StepConnection(db.Model):
    __tablename__ = 'step_connections'
    
    id = db.Column(db.Integer, primary_key=True, autoincrement=True)
    user_id = db.Column(db.Integer, db.ForeignKey('users.id'), nullable=False, index=True)
    app_id = db.Column(db.Integer, db.ForeignKey('apps.id', ondelete='CASCADE'), nullable=False)
    from_step_id = db.Column(db.Integer, db.ForeignKey('app_steps.id', ondelete='CASCADE'), nullable=False)
    to_step_id = db.Column(db.Integer, db.ForeignKey('app_steps.id', ondelete='CASCADE'), nullable=False)
    
    output_mappings_json = db.Column(db.Text, nullable=True)
    connection_condition = db.Column(db.Text, nullable=True)
    priority = db.Column(db.Integer, default=0)
    
    # Sync tracking
    local_id = db.Column(db.Integer, nullable=True)
    sync_version = db.Column(db.Integer, default=1)
    
    def to_dict(self):
        return {
            'id': self.id,
            'app_id': self.app_id,
            'from_step_id': self.from_step_id,
            'to_step_id': self.to_step_id,
            'output_mappings_json': self.output_mappings_json,
            'connection_condition': self.connection_condition,
            'priority': self.priority,
            'local_id': self.local_id,
            'sync_version': self.sync_version,
        }
