"""App Steps CRUD routes."""
from flask import Blueprint, request, jsonify
from flask_jwt_extended import jwt_required, get_jwt_identity
from app.database import db
from app.models.app_step import AppStep, StepConnection
from app.sync_utils import track_sync_change

app_steps_bp = Blueprint('app_steps', __name__)


def get_user_id():
    return int(get_jwt_identity())


@app_steps_bp.route('/app/<int:app_id>', methods=['GET'])
@jwt_required()
def get_app_steps(app_id):
    """Get all steps for an app."""
    uid = get_user_id()
    steps = AppStep.query.filter_by(user_id=uid, app_id=app_id)\
        .order_by(AppStep.step_order).all()
    return jsonify({'steps': [s.to_dict() for s in steps]}), 200


@app_steps_bp.route('/<int:step_id>', methods=['GET'])
@jwt_required()
def get_step(step_id):
    """Get a specific step."""
    uid = get_user_id()
    step = AppStep.query.filter_by(id=step_id, user_id=uid).first()
    if not step:
        return jsonify({'error': 'Step not found'}), 404
    return jsonify({'step': step.to_dict()}), 200


@app_steps_bp.route('', methods=['POST'])
@jwt_required()
def create_step():
    """Create a new app step."""
    uid = get_user_id()
    data = request.get_json()
    if not data:
        return jsonify({'error': 'Missing request body'}), 400
    
    step = AppStep(
        user_id=uid,
        app_id=data.get('app_id'),
        component_type_id=data.get('component_type_id'),
        step_name=data.get('step_name'),
        step_order=data.get('step_order', 0),
        configuration=data.get('configuration'),
        position_x=data.get('position_x', 0),
        position_y=data.get('position_y', 0),
        component_instance_id=data.get('component_instance_id'),
        instance_version=data.get('instance_version'),
        invoked_app_id=data.get('invoked_app_id'),
        local_id=data.get('local_id'),
    )
    
    db.session.add(step)
    db.session.flush()
    track_sync_change(uid, 'app_step', step.id, 'create')
    db.session.commit()
    return jsonify({'step': step.to_dict()}), 201


@app_steps_bp.route('/<int:step_id>', methods=['PUT'])
@jwt_required()
def update_step(step_id):
    """Update an app step."""
    uid = get_user_id()
    step = AppStep.query.filter_by(id=step_id, user_id=uid).first()
    if not step:
        return jsonify({'error': 'Step not found'}), 404
    
    data = request.get_json()
    updatable = [
        'component_type_id', 'step_name', 'step_order', 'configuration',
        'position_x', 'position_y', 'component_instance_id',
        'instance_version', 'invoked_app_id', 'local_id'
    ]
    
    for field in updatable:
        if field in data:
            setattr(step, field, data[field])
    
    step.sync_version = (step.sync_version or 0) + 1
    track_sync_change(uid, 'app_step', step.id, 'update')
    db.session.commit()
    return jsonify({'step': step.to_dict()}), 200


@app_steps_bp.route('/<int:step_id>', methods=['DELETE'])
@jwt_required()
def delete_step(step_id):
    """Delete an app step."""
    uid = get_user_id()
    step = AppStep.query.filter_by(id=step_id, user_id=uid).first()
    if not step:
        return jsonify({'error': 'Step not found'}), 404
    
    deleted_id = step.id
    db.session.delete(step)
    track_sync_change(uid, 'app_step', deleted_id, 'delete')
    db.session.commit()
    return jsonify({'message': 'Step deleted'}), 200


# Connections
@app_steps_bp.route('/connections/app/<int:app_id>', methods=['GET'])
@jwt_required()
def get_connections(app_id):
    """Get all connections for an app."""
    uid = get_user_id()
    connections = StepConnection.query.filter_by(user_id=uid, app_id=app_id).all()
    return jsonify({'connections': [c.to_dict() for c in connections]}), 200


@app_steps_bp.route('/connections', methods=['POST'])
@jwt_required()
def create_connection():
    """Create a step connection."""
    uid = get_user_id()
    data = request.get_json()
    if not data:
        return jsonify({'error': 'Missing request body'}), 400
    
    connection = StepConnection(
        user_id=uid,
        app_id=data.get('app_id'),
        from_step_id=data.get('from_step_id'),
        to_step_id=data.get('to_step_id'),
        output_mappings_json=data.get('output_mappings_json'),
        connection_condition=data.get('connection_condition'),
        priority=data.get('priority', 0),
        local_id=data.get('local_id'),
    )
    
    db.session.add(connection)
    db.session.flush()
    track_sync_change(uid, 'step_connection', connection.id, 'create')
    db.session.commit()
    return jsonify({'connection': connection.to_dict()}), 201


@app_steps_bp.route('/connections/<int:connection_id>', methods=['DELETE'])
@jwt_required()
def delete_connection(connection_id):
    """Delete a step connection."""
    uid = get_user_id()
    connection = StepConnection.query.filter_by(id=connection_id, user_id=uid).first()
    if not connection:
        return jsonify({'error': 'Connection not found'}), 404
    
    deleted_id = connection.id
    db.session.delete(connection)
    track_sync_change(uid, 'step_connection', deleted_id, 'delete')
    db.session.commit()
    return jsonify({'message': 'Connection deleted'}), 200
