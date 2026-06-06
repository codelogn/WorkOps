"""Settings CRUD routes."""
from flask import Blueprint, request, jsonify
from flask_jwt_extended import jwt_required, get_jwt_identity
from app.database import db
from app.models.settings import AppSettings, AppSetting
from app.sync_utils import track_sync_change

settings_bp = Blueprint('settings', __name__)


def get_user_id():
    return int(get_jwt_identity())


@settings_bp.route('', methods=['GET'])
@jwt_required()
def get_all_settings():
    """Get all global settings for current user."""
    uid = get_user_id()
    settings = AppSettings.query.filter_by(user_id=uid).all()
    return jsonify({'settings': [s.to_dict() for s in settings]}), 200


@settings_bp.route('/key/<string:key>', methods=['GET'])
@jwt_required()
def get_setting_by_key(key):
    """Get a setting by key."""
    uid = get_user_id()
    setting = AppSettings.query.filter_by(user_id=uid, key=key).first()
    if not setting:
        return jsonify({'error': 'Setting not found'}), 404
    return jsonify({'setting': setting.to_dict()}), 200


@settings_bp.route('/key/<string:key>/value', methods=['GET'])
@jwt_required()
def get_setting_value(key):
    """Get just the value of a setting."""
    uid = get_user_id()
    setting = AppSettings.query.filter_by(user_id=uid, key=key).first()
    if not setting:
        return jsonify({'value': None}), 200
    return jsonify({'value': setting.value}), 200


@settings_bp.route('', methods=['POST'])
@jwt_required()
def set_setting():
    """Create or update a setting by key."""
    uid = get_user_id()
    data = request.get_json()
    if not data:
        return jsonify({'error': 'Missing request body'}), 400
    
    key = data.get('key')
    value = data.get('value')
    
    if not key:
        return jsonify({'error': 'Key is required'}), 400
    
    setting = AppSettings.query.filter_by(user_id=uid, key=key).first()
    is_new = setting is None
    if setting:
        setting.value = str(value) if value is not None else None
        setting.description = data.get('description', setting.description)
        setting.sync_version = (setting.sync_version or 0) + 1
    else:
        setting = AppSettings(
            user_id=uid,
            key=key,
            value=str(value) if value is not None else None,
            description=data.get('description'),
            local_id=data.get('local_id'),
        )
        db.session.add(setting)
    
    db.session.flush()
    track_sync_change(uid, 'setting', setting.id, 'create' if is_new else 'update')
    db.session.commit()
    return jsonify({'setting': setting.to_dict()}), 200


@settings_bp.route('/key/<string:key>', methods=['DELETE'])
@jwt_required()
def delete_setting(key):
    """Delete a setting by key."""
    uid = get_user_id()
    setting = AppSettings.query.filter_by(user_id=uid, key=key).first()
    if not setting:
        return jsonify({'error': 'Setting not found'}), 404
    
    deleted_id = setting.id
    db.session.delete(setting)
    track_sync_change(uid, 'setting', deleted_id, 'delete')
    db.session.commit()
    return jsonify({'message': 'Setting deleted'}), 200


# App-specific settings routes
@settings_bp.route('/app/<int:app_id>', methods=['GET'])
@jwt_required()
def get_app_settings(app_id):
    """Get all settings for a specific app."""
    uid = get_user_id()
    settings = AppSetting.query.filter_by(user_id=uid, app_id=app_id).all()
    return jsonify({'settings': [s.to_dict() for s in settings]}), 200


@settings_bp.route('/app/<int:app_id>/key/<string:key>', methods=['GET'])
@jwt_required()
def get_app_setting(app_id, key):
    """Get a specific app setting."""
    uid = get_user_id()
    setting = AppSetting.query.filter_by(user_id=uid, app_id=app_id, key=key).first()
    if not setting:
        return jsonify({'error': 'Setting not found'}), 404
    return jsonify({'setting': setting.to_dict()}), 200


@settings_bp.route('/app/<int:app_id>', methods=['POST'])
@jwt_required()
def set_app_setting(app_id):
    """Create or update an app-specific setting."""
    uid = get_user_id()
    data = request.get_json()
    if not data:
        return jsonify({'error': 'Missing request body'}), 400
    
    key = data.get('key')
    value = data.get('value')
    
    if not key:
        return jsonify({'error': 'Key is required'}), 400
    
    setting = AppSetting.query.filter_by(user_id=uid, app_id=app_id, key=key).first()
    is_new = setting is None
    if setting:
        setting.value = str(value) if value is not None else None
        setting.sync_version = (setting.sync_version or 0) + 1
    else:
        setting = AppSetting(
            user_id=uid,
            app_id=app_id,
            key=key,
            value=str(value) if value is not None else None,
            local_id=data.get('local_id'),
        )
        db.session.add(setting)
    
    db.session.flush()
    track_sync_change(uid, 'app_setting', setting.id, 'create' if is_new else 'update')
    db.session.commit()
    return jsonify({'setting': setting.to_dict()}), 200
