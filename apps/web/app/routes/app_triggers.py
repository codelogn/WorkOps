"""App Triggers CRUD routes."""
from flask import Blueprint, request, jsonify
from flask_jwt_extended import jwt_required, get_jwt_identity
from app.database import db
from app.models.app_trigger import AppTrigger
from app.sync_utils import track_sync_change

app_triggers_bp = Blueprint('app_triggers', __name__)


def get_user_id():
    return int(get_jwt_identity())


@app_triggers_bp.route('/app/<int:app_id>', methods=['GET'])
@jwt_required()
def get_triggers(app_id):
    """Get all triggers for an app."""
    uid = get_user_id()
    triggers = AppTrigger.query.filter_by(user_id=uid, app_id=app_id).all()
    return jsonify({'triggers': [t.to_dict() for t in triggers]}), 200


@app_triggers_bp.route('/active-cron', methods=['GET'])
@jwt_required()
def get_active_cron_triggers():
    """Get all active cron triggers for current user."""
    uid = get_user_id()
    triggers = AppTrigger.query.filter_by(
        user_id=uid, trigger_type='cron', is_enabled=True
    ).all()
    return jsonify({'triggers': [t.to_dict() for t in triggers]}), 200


@app_triggers_bp.route('/startup', methods=['GET'])
@jwt_required()
def get_startup_triggers():
    """Get all startup triggers for current user."""
    uid = get_user_id()
    triggers = AppTrigger.query.filter_by(
        user_id=uid, trigger_type='startup', is_enabled=True
    ).all()
    return jsonify({'triggers': [t.to_dict() for t in triggers]}), 200


@app_triggers_bp.route('/<int:trigger_id>', methods=['GET'])
@jwt_required()
def get_trigger(trigger_id):
    """Get a specific trigger."""
    uid = get_user_id()
    trigger = AppTrigger.query.filter_by(id=trigger_id, user_id=uid).first()
    if not trigger:
        return jsonify({'error': 'Trigger not found'}), 404
    return jsonify({'trigger': trigger.to_dict()}), 200


@app_triggers_bp.route('', methods=['POST'])
@jwt_required()
def create_trigger():
    """Create a new trigger."""
    uid = get_user_id()
    data = request.get_json()
    if not data:
        return jsonify({'error': 'Missing request body'}), 400
    
    trigger = AppTrigger(
        user_id=uid,
        app_id=data.get('app_id'),
        trigger_type=data.get('trigger_type'),
        trigger_config=data.get('trigger_config'),
        cron_expression=data.get('cron_expression'),
        hotkey_combo=data.get('hotkey_combo'),
        is_enabled=data.get('is_enabled', True),
        local_id=data.get('local_id'),
    )
    
    db.session.add(trigger)
    db.session.flush()
    track_sync_change(uid, 'app_trigger', trigger.id, 'create')
    db.session.commit()
    return jsonify({'trigger': trigger.to_dict()}), 201


@app_triggers_bp.route('/<int:trigger_id>', methods=['PUT'])
@jwt_required()
def update_trigger(trigger_id):
    """Update a trigger."""
    uid = get_user_id()
    trigger = AppTrigger.query.filter_by(id=trigger_id, user_id=uid).first()
    if not trigger:
        return jsonify({'error': 'Trigger not found'}), 404
    
    data = request.get_json()
    updatable = [
        'trigger_type', 'trigger_config', 'cron_expression',
        'hotkey_combo', 'is_enabled', 'local_id'
    ]
    
    for field in updatable:
        if field in data:
            setattr(trigger, field, data[field])
    
    trigger.sync_version = (trigger.sync_version or 0) + 1
    track_sync_change(uid, 'app_trigger', trigger.id, 'update')
    db.session.commit()
    return jsonify({'trigger': trigger.to_dict()}), 200


@app_triggers_bp.route('/<int:trigger_id>', methods=['DELETE'])
@jwt_required()
def delete_trigger(trigger_id):
    """Delete a trigger."""
    uid = get_user_id()
    trigger = AppTrigger.query.filter_by(id=trigger_id, user_id=uid).first()
    if not trigger:
        return jsonify({'error': 'Trigger not found'}), 404
    
    deleted_id = trigger.id
    db.session.delete(trigger)
    track_sync_change(uid, 'app_trigger', deleted_id, 'delete')
    db.session.commit()
    return jsonify({'message': 'Trigger deleted'}), 200


@app_triggers_bp.route('/<int:trigger_id>/enable', methods=['POST'])
@jwt_required()
def enable_trigger(trigger_id):
    """Enable or disable a trigger."""
    uid = get_user_id()
    trigger = AppTrigger.query.filter_by(id=trigger_id, user_id=uid).first()
    if not trigger:
        return jsonify({'error': 'Trigger not found'}), 404
    
    data = request.get_json() or {}
    trigger.is_enabled = data.get('enabled', True)
    trigger.sync_version = (trigger.sync_version or 0) + 1
    track_sync_change(uid, 'app_trigger', trigger.id, 'update')
    db.session.commit()
    return jsonify({'trigger': trigger.to_dict()}), 200
