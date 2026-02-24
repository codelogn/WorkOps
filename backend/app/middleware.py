"""Request logging middleware — records every API request to access_logs."""
import time
from flask import request, g
from flask_jwt_extended import get_jwt_identity, verify_jwt_in_request
from app.database import db
from app.models.access_log import AccessLog


def init_access_logging(app):
    """Register before/after request hooks for access logging."""

    @app.before_request
    def _before_request():
        g.request_start = time.perf_counter()
        # Try to get user identity (won't fail if no token)
        g.current_user_id = None
        g.current_username = None
        try:
            verify_jwt_in_request(optional=True)
            uid = get_jwt_identity()
            if uid:
                g.current_user_id = int(uid)
                from flask_jwt_extended import get_jwt
                claims = get_jwt()
                g.current_username = claims.get('username')
        except Exception:
            pass

    @app.after_request
    def _after_request(response):
        # Skip logging for health checks and static assets to reduce noise
        if request.path in ('/api/health', '/health') or request.path.startswith('/static'):
            return response

        duration_ms = None
        if hasattr(g, 'request_start'):
            duration_ms = (time.perf_counter() - g.request_start) * 1000

        try:
            log = AccessLog(
                user_id=getattr(g, 'current_user_id', None),
                username=getattr(g, 'current_username', None),
                method=request.method,
                path=request.path,
                status_code=response.status_code,
                ip_address=request.remote_addr,
                user_agent=str(request.user_agent)[:500] if request.user_agent else None,
                request_size=request.content_length,
                response_size=response.content_length,
                duration_ms=round(duration_ms, 2) if duration_ms else None,
            )
            db.session.add(log)
            db.session.commit()
        except Exception:
            db.session.rollback()

        return response
