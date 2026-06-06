"""HotNav models."""
from datetime import datetime, timezone
from app.database import db


class HotNav(db.Model):
    __tablename__ = 'hot_navs'
    
    id = db.Column(db.Integer, primary_key=True, autoincrement=True)
    user_id = db.Column(db.Integer, db.ForeignKey('users.id'), nullable=False, index=True)
    
    name = db.Column(db.String(255), nullable=False)
    include_files = db.Column(db.Boolean, default=False)
    max_depth = db.Column(db.Integer, default=3)
    sort_order = db.Column(db.Integer, default=0)
    created_at = db.Column(db.DateTime, default=lambda: datetime.now(timezone.utc))
    updated_at = db.Column(db.DateTime, default=lambda: datetime.now(timezone.utc),
                           onupdate=lambda: datetime.now(timezone.utc))
    
    # Sync tracking
    local_id = db.Column(db.Integer, nullable=True)
    sync_version = db.Column(db.Integer, default=1)
    last_synced_at = db.Column(db.DateTime, nullable=True)
    
    roots = db.relationship('HotNavRoot', backref='hot_nav', lazy='joined', 
                            cascade='all, delete-orphan', order_by='HotNavRoot.sort_order')
    
    def to_dict(self, include_roots=True):
        result = {
            'id': self.id,
            'name': self.name,
            'include_files': self.include_files,
            'max_depth': self.max_depth,
            'sort_order': self.sort_order,
            'created_at': self.created_at.isoformat() if self.created_at else None,
            'updated_at': self.updated_at.isoformat() if self.updated_at else None,
            'local_id': self.local_id,
            'sync_version': self.sync_version,
        }
        if include_roots and self.roots:
            result['roots'] = [r.to_dict() for r in self.roots]
        else:
            result['roots'] = []
        return result


class HotNavRoot(db.Model):
    __tablename__ = 'hot_nav_roots'
    
    id = db.Column(db.Integer, primary_key=True, autoincrement=True)
    hot_nav_id = db.Column(db.Integer, db.ForeignKey('hot_navs.id', ondelete='CASCADE'), nullable=False)
    
    path = db.Column(db.String(1000), nullable=False)
    sort_order = db.Column(db.Integer, default=0)
    created_at = db.Column(db.DateTime, default=lambda: datetime.now(timezone.utc))
    updated_at = db.Column(db.DateTime, default=lambda: datetime.now(timezone.utc),
                           onupdate=lambda: datetime.now(timezone.utc))
    
    # Sync tracking
    local_id = db.Column(db.Integer, nullable=True)
    sync_version = db.Column(db.Integer, default=1)
    
    def to_dict(self):
        return {
            'id': self.id,
            'hot_nav_id': self.hot_nav_id,
            'path': self.path,
            'sort_order': self.sort_order,
            'created_at': self.created_at.isoformat() if self.created_at else None,
            'updated_at': self.updated_at.isoformat() if self.updated_at else None,
            'local_id': self.local_id,
            'sync_version': self.sync_version,
        }
