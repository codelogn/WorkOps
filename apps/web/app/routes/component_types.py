"""Component Types CRUD routes."""
from flask import Blueprint, request, jsonify
from flask_jwt_extended import jwt_required, get_jwt_identity
from app.database import db
from app.models.component import ComponentType
from app.sync_utils import track_sync_change

component_types_bp = Blueprint('component_types', __name__)


def get_user_id():
    return int(get_jwt_identity())


@component_types_bp.route('', methods=['GET'])
@jwt_required()
def get_all():
    """Get all component types. Query param: category."""
    uid = get_user_id()
    query = ComponentType.query.filter_by(user_id=uid)
    
    category = request.args.get('category')
    if category:
        query = query.filter_by(category=category)
    
    types = query.order_by(ComponentType.name).all()
    return jsonify({'component_types': [t.to_dict() for t in types]}), 200


@component_types_bp.route('/<int:type_id>', methods=['GET'])
@jwt_required()
def get_one(type_id):
    """Get a specific component type."""
    uid = get_user_id()
    ct = ComponentType.query.filter_by(id=type_id, user_id=uid).first()
    if not ct:
        return jsonify({'error': 'Component type not found'}), 404
    return jsonify({'component_type': ct.to_dict()}), 200


@component_types_bp.route('/by-name/<string:name>', methods=['GET'])
@jwt_required()
def get_by_name(name):
    """Get a component type by name."""
    uid = get_user_id()
    ct = ComponentType.query.filter_by(user_id=uid, name=name).first()
    if not ct:
        return jsonify({'error': 'Component type not found'}), 404
    return jsonify({'component_type': ct.to_dict()}), 200


@component_types_bp.route('', methods=['POST'])
@jwt_required()
def create():
    """Create a new component type."""
    uid = get_user_id()
    data = request.get_json()
    if not data:
        return jsonify({'error': 'Missing request body'}), 400
    
    ct = ComponentType(
        user_id=uid,
        name=data.get('name', ''),
        category=data.get('category'),
        display_name=data.get('display_name'),
        description=data.get('description'),
        icon=data.get('icon'),
        config_schema=data.get('config_schema'),
        is_built_in=data.get('is_built_in', False),
        is_enabled=data.get('is_enabled', True),
        executor_class=data.get('executor_class'),
        local_id=data.get('local_id'),
    )
    
    db.session.add(ct)
    db.session.flush()
    track_sync_change(uid, 'component_type', ct.id, 'create')
    db.session.commit()
    return jsonify({'component_type': ct.to_dict()}), 201


@component_types_bp.route('/<int:type_id>', methods=['PUT'])
@jwt_required()
def update(type_id):
    """Update a component type."""
    uid = get_user_id()
    ct = ComponentType.query.filter_by(id=type_id, user_id=uid).first()
    if not ct:
        return jsonify({'error': 'Component type not found'}), 404
    
    data = request.get_json()
    updatable = [
        'name', 'category', 'display_name', 'description', 'icon',
        'config_schema', 'is_built_in', 'is_enabled', 'executor_class', 'local_id'
    ]
    
    for field in updatable:
        if field in data:
            setattr(ct, field, data[field])
    
    ct.sync_version = (ct.sync_version or 0) + 1
    track_sync_change(uid, 'component_type', ct.id, 'update')
    db.session.commit()
    return jsonify({'component_type': ct.to_dict()}), 200


@component_types_bp.route('/<int:type_id>', methods=['DELETE'])
@jwt_required()
def delete(type_id):
    """Delete a component type."""
    uid = get_user_id()
    ct = ComponentType.query.filter_by(id=type_id, user_id=uid).first()
    if not ct:
        return jsonify({'error': 'Component type not found'}), 404
    
    deleted_id = ct.id
    db.session.delete(ct)
    track_sync_change(uid, 'component_type', deleted_id, 'delete')
    db.session.commit()
    return jsonify({'message': 'Component type deleted'}), 200
