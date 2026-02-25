"""Monitoring routes — admin-only server metrics, access logs, and user analytics."""
import os
import platform
from datetime import datetime, timezone, timedelta
from flask import Blueprint, request, jsonify
from flask_jwt_extended import jwt_required, get_jwt, get_jwt_identity
from sqlalchemy import func, text, desc
from app.database import db
from app.models.user import User
from app.models.access_log import AccessLog
from app.models.link import Link
from app.models.tag import Tag
from app.models.notification import Notification
from app.models.app import App, AppExecutionLog
from app.models.sync_metadata import SyncMetadata
from app.models.sync_lock import SyncLock, _ensure_utc

monitoring_bp = Blueprint('monitoring', __name__)


def require_admin():
    claims = get_jwt()
    if not claims.get('is_admin', False):
        return jsonify({'error': 'Admin access required'}), 403
    return None


# ── Access Logs ──────────────────────────────────────────────────

@monitoring_bp.route('/access-logs', methods=['GET'])
@jwt_required()
def get_access_logs():
    """Get paginated access logs (admin only)."""
    error = require_admin()
    if error:
        return error

    page = request.args.get('page', 1, type=int)
    per_page = min(request.args.get('per_page', 50, type=int), 200)
    user_id = request.args.get('user_id', type=int)
    method = request.args.get('method')
    path_filter = request.args.get('path')
    status = request.args.get('status', type=int)
    since = request.args.get('since')  # ISO datetime

    query = AccessLog.query.order_by(desc(AccessLog.created_at))

    if user_id:
        query = query.filter(AccessLog.user_id == user_id)
    if method:
        query = query.filter(AccessLog.method == method.upper())
    if path_filter:
        query = query.filter(AccessLog.path.like(f'%{path_filter}%'))
    if status:
        query = query.filter(AccessLog.status_code == status)
    if since:
        try:
            since_dt = datetime.fromisoformat(since.replace('Z', '+00:00'))
            query = query.filter(AccessLog.created_at >= since_dt)
        except ValueError:
            pass

    pagination = query.paginate(page=page, per_page=per_page, error_out=False)

    return jsonify({
        'logs': [log.to_dict() for log in pagination.items],
        'total': pagination.total,
        'page': page,
        'per_page': per_page,
        'pages': pagination.pages,
    }), 200


@monitoring_bp.route('/access-logs/summary', methods=['GET'])
@jwt_required()
def access_logs_summary():
    """Get access log summary stats (admin only)."""
    error = require_admin()
    if error:
        return error

    hours = request.args.get('hours', 24, type=int)
    since = datetime.now(timezone.utc) - timedelta(hours=hours)

    # Total requests
    total = AccessLog.query.filter(AccessLog.created_at >= since).count()

    # By method
    by_method = db.session.query(
        AccessLog.method, func.count(AccessLog.id)
    ).filter(AccessLog.created_at >= since).group_by(AccessLog.method).all()

    # By status code bucket
    by_status = db.session.query(
        AccessLog.status_code, func.count(AccessLog.id)
    ).filter(AccessLog.created_at >= since).group_by(AccessLog.status_code).all()

    # Top paths
    top_paths = db.session.query(
        AccessLog.path, func.count(AccessLog.id).label('count')
    ).filter(AccessLog.created_at >= since).group_by(
        AccessLog.path
    ).order_by(desc('count')).limit(20).all()

    # Top users
    top_users = db.session.query(
        AccessLog.username, func.count(AccessLog.id).label('count')
    ).filter(
        AccessLog.created_at >= since,
        AccessLog.username.isnot(None)
    ).group_by(AccessLog.username).order_by(desc('count')).limit(10).all()

    # Average response time
    avg_duration = db.session.query(
        func.avg(AccessLog.duration_ms)
    ).filter(
        AccessLog.created_at >= since,
        AccessLog.duration_ms.isnot(None)
    ).scalar()

    # Error rate
    error_count = AccessLog.query.filter(
        AccessLog.created_at >= since,
        AccessLog.status_code >= 400
    ).count()

    # Requests per hour
    hourly = db.session.query(
        func.date_format(AccessLog.created_at, '%Y-%m-%d %H:00').label('hour'),
        func.count(AccessLog.id).label('count')
    ).filter(AccessLog.created_at >= since).group_by('hour').order_by('hour').all()

    return jsonify({
        'period_hours': hours,
        'total_requests': total,
        'by_method': {m: c for m, c in by_method},
        'by_status': {str(s): c for s, c in by_status if s},
        'top_paths': [{'path': p, 'count': c} for p, c in top_paths],
        'top_users': [{'username': u, 'count': c} for u, c in top_users],
        'avg_response_ms': round(avg_duration, 2) if avg_duration else None,
        'error_rate': round(error_count / total * 100, 2) if total > 0 else 0,
        'requests_per_hour': [{'hour': h, 'count': c} for h, c in hourly],
    }), 200


# ── Server Resource Monitoring ───────────────────────────────────

@monitoring_bp.route('/server-info', methods=['GET'])
@jwt_required()
def server_info():
    """Get server resource info (admin only)."""
    error = require_admin()
    if error:
        return error

    import shutil

    # System info
    info = {
        'platform': platform.platform(),
        'python_version': platform.python_version(),
        'hostname': platform.node(),
        'cpu_count': os.cpu_count(),
    }

    # Memory (try psutil first, fallback to /proc)
    try:
        import psutil
        mem = psutil.virtual_memory()
        info['memory'] = {
            'total_mb': round(mem.total / 1024 / 1024),
            'used_mb': round(mem.used / 1024 / 1024),
            'available_mb': round(mem.available / 1024 / 1024),
            'percent': mem.percent,
        }
        info['cpu_percent'] = psutil.cpu_percent(interval=0.5)
        info['process'] = {
            'pid': os.getpid(),
            'memory_mb': round(psutil.Process(os.getpid()).memory_info().rss / 1024 / 1024, 1),
            'cpu_percent': psutil.Process(os.getpid()).cpu_percent(interval=0.1),
        }
    except ImportError:
        info['memory'] = {'note': 'Install psutil for detailed memory info'}
        info['cpu_percent'] = None
        info['process'] = {'pid': os.getpid()}

    # Disk
    try:
        disk = shutil.disk_usage('/')
        info['disk'] = {
            'total_gb': round(disk.total / 1024 / 1024 / 1024, 1),
            'used_gb': round(disk.used / 1024 / 1024 / 1024, 1),
            'free_gb': round(disk.free / 1024 / 1024 / 1024, 1),
            'percent': round(disk.used / disk.total * 100, 1),
        }
    except Exception:
        info['disk'] = {}

    # Database stats
    try:
        result = db.session.execute(text("SELECT COUNT(*) FROM information_schema.PROCESSLIST")).scalar()
        info['db_connections'] = result

        db_size = db.session.execute(text(
            "SELECT ROUND(SUM(data_length + index_length) / 1024 / 1024, 2) "
            "FROM information_schema.TABLES WHERE table_schema = DATABASE()"
        )).scalar()
        info['db_size_mb'] = float(db_size) if db_size else 0
    except Exception as e:
        info['db_connections'] = None
        info['db_size_mb'] = None
        info['db_error'] = str(e)

    # Uptime (from first access log as approximation)
    first_log = AccessLog.query.order_by(AccessLog.created_at.asc()).first()
    info['logging_since'] = first_log.created_at.isoformat() if first_log else None

    return jsonify(info), 200


# ── Dashboard Analytics (Admin) ──────────────────────────────────

@monitoring_bp.route('/dashboard', methods=['GET'])
@jwt_required()
def admin_dashboard():
    """Get admin dashboard overview stats."""
    error = require_admin()
    if error:
        return error

    now = datetime.now(timezone.utc)
    last_24h = now - timedelta(hours=24)
    last_7d = now - timedelta(days=7)

    # User stats
    total_users = User.query.count()
    active_users = User.query.filter_by(is_active=True).count()
    admin_count = User.query.filter_by(is_admin=True).count()
    recent_logins = User.query.filter(User.last_login_at >= last_24h).count()

    # Content stats
    total_links = Link.query.count()
    total_tags = Tag.query.count()
    total_apps = App.query.count()
    total_notifications = Notification.query.count()

    # Activity stats
    requests_24h = AccessLog.query.filter(AccessLog.created_at >= last_24h).count()
    requests_7d = AccessLog.query.filter(AccessLog.created_at >= last_7d).count()
    errors_24h = AccessLog.query.filter(
        AccessLog.created_at >= last_24h,
        AccessLog.status_code >= 400
    ).count()

    # Sync stats
    active_locks = SyncLock.query.filter(SyncLock.expires_at > now).count()
    total_syncs = SyncMetadata.query.count()

    # Per-user content counts
    user_stats = db.session.query(
        User.id, User.username, User.is_admin, User.is_active,
        User.last_login_at,
        func.count(func.distinct(Link.id)).label('links'),
    ).outerjoin(Link, Link.user_id == User.id).group_by(
        User.id
    ).all()

    users_detail = []
    for u in user_stats:
        # Get additional counts per user
        tag_count = Tag.query.filter_by(user_id=u.id).count()
        app_count = App.query.filter_by(user_id=u.id).count()
        req_count = AccessLog.query.filter(
            AccessLog.user_id == u.id,
            AccessLog.created_at >= last_24h
        ).count()
        users_detail.append({
            'id': u.id,
            'username': u.username,
            'is_admin': u.is_admin,
            'is_active': u.is_active,
            'last_login_at': u.last_login_at.isoformat() if u.last_login_at else None,
            'links': u.links,
            'tags': tag_count,
            'apps': app_count,
            'requests_24h': req_count,
        })

    return jsonify({
        'users': {
            'total': total_users,
            'active': active_users,
            'admins': admin_count,
            'recent_logins_24h': recent_logins,
        },
        'content': {
            'links': total_links,
            'tags': total_tags,
            'apps': total_apps,
            'notifications': total_notifications,
        },
        'activity': {
            'requests_24h': requests_24h,
            'requests_7d': requests_7d,
            'errors_24h': errors_24h,
            'error_rate_24h': round(errors_24h / requests_24h * 100, 2) if requests_24h > 0 else 0,
        },
        'sync': {
            'active_locks': active_locks,
            'total_sync_entries': total_syncs,
        },
        'users_detail': users_detail,
    }), 200


# ── User Activity (for a specific user) ─────────────────────────

@monitoring_bp.route('/user-activity/<int:user_id>', methods=['GET'])
@jwt_required()
def user_activity(user_id):
    """Get activity log for a specific user (admin only)."""
    error = require_admin()
    if error:
        return error

    user = User.query.get(user_id)
    if not user:
        return jsonify({'error': 'User not found'}), 404

    page = request.args.get('page', 1, type=int)
    per_page = min(request.args.get('per_page', 50, type=int), 200)

    logs = AccessLog.query.filter_by(user_id=user_id).order_by(
        desc(AccessLog.created_at)
    ).paginate(page=page, per_page=per_page, error_out=False)

    # Summary
    now = datetime.now(timezone.utc)
    last_24h = now - timedelta(hours=24)
    recent_count = AccessLog.query.filter(
        AccessLog.user_id == user_id,
        AccessLog.created_at >= last_24h
    ).count()

    return jsonify({
        'user': user.to_dict(),
        'recent_requests_24h': recent_count,
        'logs': [l.to_dict() for l in logs.items],
        'total': logs.total,
        'page': page,
        'per_page': per_page,
        'pages': logs.pages,
    }), 200


# ── My Activity (user's own access logs, non-admin) ─────────────

@monitoring_bp.route('/my-activity', methods=['GET'])
@jwt_required()
def my_activity():
    """Get the current user's own access logs (no admin required)."""
    uid = int(get_jwt_identity())
    
    page = request.args.get('page', 1, type=int)
    per_page = min(request.args.get('per_page', 50, type=int), 200)
    method = request.args.get('method')
    path_filter = request.args.get('path')
    status = request.args.get('status', type=int)
    since = request.args.get('since')

    query = AccessLog.query.filter_by(user_id=uid).order_by(desc(AccessLog.created_at))

    if method:
        query = query.filter(AccessLog.method == method.upper())
    if path_filter:
        query = query.filter(AccessLog.path.like(f'%{path_filter}%'))
    if status:
        query = query.filter(AccessLog.status_code == status)
    if since:
        try:
            since_dt = datetime.fromisoformat(since.replace('Z', '+00:00'))
            query = query.filter(AccessLog.created_at >= since_dt)
        except ValueError:
            pass

    pagination = query.paginate(page=page, per_page=per_page, error_out=False)

    # Summary stats
    now = datetime.now(timezone.utc)
    last_24h = now - timedelta(hours=24)
    
    total_24h = AccessLog.query.filter(
        AccessLog.user_id == uid,
        AccessLog.created_at >= last_24h
    ).count()
    
    errors_24h = AccessLog.query.filter(
        AccessLog.user_id == uid,
        AccessLog.created_at >= last_24h,
        AccessLog.status_code >= 400
    ).count()

    # Breakdown by source (desktop client vs web)
    desktop_24h = AccessLog.query.filter(
        AccessLog.user_id == uid,
        AccessLog.created_at >= last_24h,
        AccessLog.user_agent.like('%WinWork%')
    ).count()
    
    web_24h = total_24h - desktop_24h

    return jsonify({
        'logs': [log.to_dict() for log in pagination.items],
        'total': pagination.total,
        'page': page,
        'per_page': per_page,
        'pages': pagination.pages,
        'summary': {
            'requests_24h': total_24h,
            'errors_24h': errors_24h,
            'desktop_requests_24h': desktop_24h,
            'web_requests_24h': web_24h,
        },
    }), 200
