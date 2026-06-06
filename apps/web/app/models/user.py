"""User model for multi-user authentication."""
from datetime import datetime, timezone
from werkzeug.security import generate_password_hash, check_password_hash
from app.database import db


class User(db.Model):
    __tablename__ = 'users'
    
    id = db.Column(db.Integer, primary_key=True, autoincrement=True)
    username = db.Column(db.String(100), unique=True, nullable=False, index=True)
    email = db.Column(db.String(255), unique=True, nullable=False, index=True)
    password_hash = db.Column(db.String(255), nullable=False)
    is_admin = db.Column(db.Boolean, default=False, nullable=False)
    is_active = db.Column(db.Boolean, default=True, nullable=False)
    created_at = db.Column(db.DateTime, default=lambda: datetime.now(timezone.utc), nullable=False)
    updated_at = db.Column(db.DateTime, default=lambda: datetime.now(timezone.utc), 
                           onupdate=lambda: datetime.now(timezone.utc))
    last_login_at = db.Column(db.DateTime, nullable=True)
    
    # Relationships
    links = db.relationship('Link', backref='owner', lazy='dynamic', cascade='all, delete-orphan')
    tags = db.relationship('Tag', backref='owner', lazy='dynamic', cascade='all, delete-orphan')
    app_settings_entries = db.relationship('AppSettings', backref='owner', lazy='dynamic', cascade='all, delete-orphan')
    notifications = db.relationship('Notification', backref='owner', lazy='dynamic', cascade='all, delete-orphan')
    hot_navs = db.relationship('HotNav', backref='owner', lazy='dynamic', cascade='all, delete-orphan')
    apps = db.relationship('App', backref='owner', lazy='dynamic', cascade='all, delete-orphan')
    component_types = db.relationship('ComponentType', backref='owner', lazy='dynamic', cascade='all, delete-orphan')
    component_instances = db.relationship('ComponentInstance', backref='owner', lazy='dynamic', cascade='all, delete-orphan')
    
    def set_password(self, password):
        self.password_hash = generate_password_hash(password)
    
    def check_password(self, password):
        return check_password_hash(self.password_hash, password)
    
    def to_dict(self):
        return {
            'id': self.id,
            'username': self.username,
            'email': self.email,
            'is_admin': self.is_admin,
            'is_active': self.is_active,
            'created_at': self.created_at.isoformat() if self.created_at else None,
            'updated_at': self.updated_at.isoformat() if self.updated_at else None,
            'last_login_at': self.last_login_at.isoformat() if self.last_login_at else None,
        }
