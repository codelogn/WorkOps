"""App, AppVersion, AppExecutionLog models."""
from datetime import datetime, timezone
from app.database import db


class App(db.Model):
    __tablename__ = 'apps'
    
    id = db.Column(db.Integer, primary_key=True, autoincrement=True)
    user_id = db.Column(db.Integer, db.ForeignKey('users.id'), nullable=False, index=True)
    
    name = db.Column(db.String(255), nullable=False)
    description = db.Column(db.Text, nullable=True)
    show_in_menu = db.Column(db.Boolean, default=False)
    run_as_service = db.Column(db.Boolean, default=False)
    icon = db.Column(db.String(500), nullable=True)
    is_active = db.Column(db.Boolean, default=True)
    draft_version = db.Column(db.Integer, default=0)
    published_version = db.Column(db.Integer, default=0)
    created_at = db.Column(db.DateTime, default=lambda: datetime.now(timezone.utc))
    updated_at = db.Column(db.DateTime, default=lambda: datetime.now(timezone.utc),
                           onupdate=lambda: datetime.now(timezone.utc))
    
    # Sync tracking
    local_id = db.Column(db.Integer, nullable=True)
    sync_version = db.Column(db.Integer, default=1)
    last_synced_at = db.Column(db.DateTime, nullable=True)
    
    # Relationships
    steps = db.relationship('AppStep', backref='app', lazy='dynamic', cascade='all, delete-orphan',
                            foreign_keys='[AppStep.app_id]')
    triggers = db.relationship('AppTrigger', backref='app', lazy='dynamic', cascade='all, delete-orphan')
    versions = db.relationship('AppVersion', backref='app', lazy='dynamic', cascade='all, delete-orphan')
    settings = db.relationship('AppSetting', backref='app', lazy='dynamic', cascade='all, delete-orphan')
    execution_logs = db.relationship('AppExecutionLog', backref='app', lazy='dynamic', cascade='all, delete-orphan')
    step_connections = db.relationship('StepConnection', backref='app', lazy='dynamic', cascade='all, delete-orphan')
    
    def to_dict(self, include_steps=False, include_triggers=False):
        result = {
            'id': self.id,
            'name': self.name,
            'description': self.description,
            'show_in_menu': self.show_in_menu,
            'run_as_service': self.run_as_service,
            'icon': self.icon,
            'is_active': self.is_active,
            'draft_version': self.draft_version,
            'published_version': self.published_version,
            'has_unpublished_changes': (self.draft_version or 0) > (self.published_version or 0),
            'created_at': self.created_at.isoformat() if self.created_at else None,
            'updated_at': self.updated_at.isoformat() if self.updated_at else None,
            'local_id': self.local_id,
            'sync_version': self.sync_version,
        }
        if include_steps:
            result['steps'] = [s.to_dict() for s in self.steps.all()]
        if include_triggers:
            result['triggers'] = [t.to_dict() for t in self.triggers.all()]
        return result


class AppVersion(db.Model):
    __tablename__ = 'app_versions'
    
    id = db.Column(db.Integer, primary_key=True, autoincrement=True)
    user_id = db.Column(db.Integer, db.ForeignKey('users.id'), nullable=False, index=True)
    app_id = db.Column(db.Integer, db.ForeignKey('apps.id', ondelete='CASCADE'), nullable=False)
    
    version_number = db.Column(db.Integer, nullable=False)
    workflow_json = db.Column(db.Text, nullable=True)
    release_notes = db.Column(db.Text, nullable=True)
    is_active = db.Column(db.Boolean, default=True)
    published_by = db.Column(db.String(255), nullable=True)
    published_at = db.Column(db.DateTime, default=lambda: datetime.now(timezone.utc))
    
    # Sync tracking
    local_id = db.Column(db.Integer, nullable=True)
    sync_version = db.Column(db.Integer, default=1)
    
    def to_dict(self):
        return {
            'id': self.id,
            'app_id': self.app_id,
            'version_number': self.version_number,
            'workflow_json': self.workflow_json,
            'release_notes': self.release_notes,
            'is_active': self.is_active,
            'published_by': self.published_by,
            'published_at': self.published_at.isoformat() if self.published_at else None,
            'local_id': self.local_id,
            'sync_version': self.sync_version,
        }


class AppExecutionLog(db.Model):
    __tablename__ = 'app_execution_logs'
    
    id = db.Column(db.Integer, primary_key=True, autoincrement=True)
    user_id = db.Column(db.Integer, db.ForeignKey('users.id'), nullable=False, index=True)
    app_id = db.Column(db.Integer, db.ForeignKey('apps.id', ondelete='CASCADE'), nullable=False)
    
    triggered_by = db.Column(db.String(100), nullable=True)
    started_at = db.Column(db.DateTime, default=lambda: datetime.now(timezone.utc))
    completed_at = db.Column(db.DateTime, nullable=True)
    status = db.Column(db.String(50), nullable=True)
    error_message = db.Column(db.Text, nullable=True)
    execution_data = db.Column(db.Text, nullable=True)
    parent_execution_id = db.Column(db.Integer, db.ForeignKey('app_execution_logs.id'), nullable=True)
    
    # Sync tracking
    local_id = db.Column(db.Integer, nullable=True)
    sync_version = db.Column(db.Integer, default=1)
    
    parent_execution = db.relationship('AppExecutionLog', remote_side=[id], backref='child_executions')
    
    def to_dict(self):
        return {
            'id': self.id,
            'app_id': self.app_id,
            'triggered_by': self.triggered_by,
            'started_at': self.started_at.isoformat() if self.started_at else None,
            'completed_at': self.completed_at.isoformat() if self.completed_at else None,
            'status': self.status,
            'error_message': self.error_message,
            'execution_data': self.execution_data,
            'parent_execution_id': self.parent_execution_id,
            'local_id': self.local_id,
            'sync_version': self.sync_version,
        }
