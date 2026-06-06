"""Notifications CRUD routes."""
from datetime import datetime, timezone
from flask import Blueprint, request, jsonify
from flask_jwt_extended import jwt_required, get_jwt_identity
from app.database import db
from app.models.notification import Notification
from app.sync_utils import track_sync_change

notifications_bp = Blueprint('notifications', __name__)


def get_user_id():
    return int(get_jwt_identity())


@notifications_bp.route('', methods=['GET'])
@jwt_required()
def get_notifications():
    """Get recent notifications."""
    uid = get_user_id()
    count = request.args.get('count', 50, type=int)
    
    notifications = Notification.query.filter_by(user_id=uid)\
        .order_by(Notification.created_at.desc())\
        .limit(count).all()
    return jsonify({'notifications': [n.to_dict() for n in notifications]}), 200


@notifications_bp.route('/unread-count', methods=['GET'])
@jwt_required()
def unread_count():
    """Get count of unread notifications."""
    uid = get_user_id()
    count = Notification.query.filter_by(user_id=uid)\
        .filter(Notification.read_at.is_(None)).count()
    return jsonify({'count': count}), 200


@notifications_bp.route('', methods=['POST'])
@jwt_required()
def create_notification():
    """Create a new notification."""
    uid = get_user_id()
    data = request.get_json()
    if not data:
        return jsonify({'error': 'Missing request body'}), 400
    
    notification = Notification(
        user_id=uid,
        title=data.get('title'),
        message=data.get('message'),
        notification_type=data.get('notification_type'),
        link_id=data.get('link_id'),
        status=data.get('status'),
        local_id=data.get('local_id'),
    )
    
    db.session.add(notification)
    db.session.flush()
    track_sync_change(uid, 'notification', notification.id, 'create')
    db.session.commit()
    return jsonify({'notification': notification.to_dict()}), 201


@notifications_bp.route('/<int:notification_id>/read', methods=['POST'])
@jwt_required()
def mark_read(notification_id):
    """Mark a notification as read."""
    uid = get_user_id()
    notification = Notification.query.filter_by(id=notification_id, user_id=uid).first()
    if not notification:
        return jsonify({'error': 'Notification not found'}), 404
    
    notification.read_at = datetime.now(timezone.utc)
    track_sync_change(uid, 'notification', notification.id, 'update')
    db.session.commit()
    return jsonify({'notification': notification.to_dict()}), 200


@notifications_bp.route('/mark-all-read', methods=['POST'])
@jwt_required()
def mark_all_read():
    """Mark all notifications as read."""
    uid = get_user_id()
    now = datetime.now(timezone.utc)
    Notification.query.filter_by(user_id=uid)\
        .filter(Notification.read_at.is_(None))\
        .update({'read_at': now})
    db.session.commit()
    return jsonify({'message': 'All notifications marked as read'}), 200


@notifications_bp.route('/<int:notification_id>', methods=['DELETE'])
@jwt_required()
def delete_notification(notification_id):
    """Delete a notification."""
    uid = get_user_id()
    notification = Notification.query.filter_by(id=notification_id, user_id=uid).first()
    if not notification:
        return jsonify({'error': 'Notification not found'}), 404
    
    deleted_id = notification.id
    db.session.delete(notification)
    track_sync_change(uid, 'notification', deleted_id, 'delete')
    db.session.commit()
    return jsonify({'message': 'Notification deleted'}), 200


@notifications_bp.route('/clear', methods=['DELETE'])
@jwt_required()
def clear_notifications():
    """Delete all notifications for current user."""
    uid = get_user_id()
    Notification.query.filter_by(user_id=uid).delete()
    db.session.commit()
    return jsonify({'message': 'All notifications cleared'}), 200
