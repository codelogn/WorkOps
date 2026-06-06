"""Access log model for tracking user activity and API usage."""
from datetime import datetime, timezone
from app.database import db


class AccessLog(db.Model):
    __tablename__ = 'access_logs'

    id = db.Column(db.Integer, primary_key=True, autoincrement=True)
    user_id = db.Column(db.Integer, db.ForeignKey('users.id'), nullable=True, index=True)
    username = db.Column(db.String(100), nullable=True)
    method = db.Column(db.String(10), nullable=False)          # GET, POST, PUT, DELETE
    path = db.Column(db.String(500), nullable=False)
    status_code = db.Column(db.Integer, nullable=True)
    ip_address = db.Column(db.String(45), nullable=True)       # IPv6 max length
    user_agent = db.Column(db.String(500), nullable=True)
    request_size = db.Column(db.Integer, nullable=True)        # bytes
    response_size = db.Column(db.Integer, nullable=True)       # bytes
    duration_ms = db.Column(db.Float, nullable=True)           # response time in ms
    created_at = db.Column(db.DateTime, default=lambda: datetime.now(timezone.utc),
                           nullable=False, index=True)

    __table_args__ = (
        db.Index('ix_access_logs_user_created', 'user_id', 'created_at'),
        db.Index('ix_access_logs_path', 'path'),
    )

    def to_dict(self):
        return {
            'id': self.id,
            'user_id': self.user_id,
            'username': self.username,
            'method': self.method,
            'path': self.path,
            'status_code': self.status_code,
            'ip_address': self.ip_address,
            'user_agent': self.user_agent,
            'request_size': self.request_size,
            'response_size': self.response_size,
            'duration_ms': self.duration_ms,
            'created_at': self.created_at.isoformat() if self.created_at else None,
        }
