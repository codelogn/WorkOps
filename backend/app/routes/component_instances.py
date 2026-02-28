"""Component Instances CRUD routes."""
from flask import Blueprint, request, jsonify
from flask_jwt_extended import jwt_required, get_jwt_identity
from app.database import db
from app.models.component import ComponentInstance, InstanceVersion
from app.sync_utils import track_sync_change

component_instances_bp = Blueprint('component_instances', __name__)


def get_user_id():
    return int(get_jwt_identity())


@component_instances_bp.route('', methods=['GET'])
@jwt_required()
def get_all():
    """Get all component instances."""
    uid = get_user_id()
    instances = ComponentInstance.query.filter_by(user_id=uid)\
        .order_by(ComponentInstance.name).all()
    return jsonify({'instances': [i.to_dict() for i in instances]}), 200


@component_instances_bp.route('/<int:instance_id>', methods=['GET'])
@jwt_required()
def get_one(instance_id):
    """Get a specific component instance."""
    uid = get_user_id()
    instance = ComponentInstance.query.filter_by(id=instance_id, user_id=uid).first()
    if not instance:
        return jsonify({'error': 'Instance not found'}), 404
    return jsonify({'instance': instance.to_dict()}), 200


@component_instances_bp.route('', methods=['POST'])
@jwt_required()
def create():
    """Create a new component instance."""
    uid = get_user_id()
    data = request.get_json()
    if not data:
        return jsonify({'error': 'Missing request body'}), 400
    
    instance = ComponentInstance(
        user_id=uid,
        component_type_id=data.get('component_type_id'),
        name=data.get('name', ''),
        description=data.get('description'),
        configuration=data.get('configuration'),
        icon=data.get('icon'),
        color=data.get('color'),
        version=data.get('version', 1),
        local_id=data.get('local_id'),
    )
    
    db.session.add(instance)
    db.session.flush()
    track_sync_change(uid, 'component_instance', instance.id, 'create')
    db.session.commit()
    return jsonify({'instance': instance.to_dict()}), 201


@component_instances_bp.route('/<int:instance_id>', methods=['PUT'])
@jwt_required()
def update(instance_id):
    """Update a component instance."""
    uid = get_user_id()
    instance = ComponentInstance.query.filter_by(id=instance_id, user_id=uid).first()
    if not instance:
        return jsonify({'error': 'Instance not found'}), 404
    
    data = request.get_json()
    updatable = ['name', 'description', 'configuration', 'icon', 'color', 'version', 'local_id']
    
    for field in updatable:
        if field in data:
            setattr(instance, field, data[field])
    
    instance.sync_version = (instance.sync_version or 0) + 1
    track_sync_change(uid, 'component_instance', instance.id, 'update')
    db.session.commit()
    return jsonify({'instance': instance.to_dict()}), 200


@component_instances_bp.route('/<int:instance_id>', methods=['DELETE'])
@jwt_required()
def delete(instance_id):
    """Delete a component instance."""
    uid = get_user_id()
    instance = ComponentInstance.query.filter_by(id=instance_id, user_id=uid).first()
    if not instance:
        return jsonify({'error': 'Instance not found'}), 404
    
    data = request.args
    convert_to_independent = data.get('convert_to_independent', 'false').lower() == 'true'
    
    if convert_to_independent:
        # Update all steps using this instance to be independent
        from app.models.app_step import AppStep
        steps = AppStep.query.filter_by(component_instance_id=instance_id, user_id=uid).all()
        for step in steps:
            step.configuration = instance.configuration
            step.component_instance_id = None
            step.instance_version = None
    
    deleted_id = instance.id
    db.session.delete(instance)
    track_sync_change(uid, 'component_instance', deleted_id, 'delete')
    db.session.commit()
    return jsonify({'message': 'Instance deleted'}), 200


# Version history
@component_instances_bp.route('/<int:instance_id>/versions', methods=['GET'])
@jwt_required()
def get_versions(instance_id):
    """Get version history for an instance."""
    uid = get_user_id()
    instance = ComponentInstance.query.filter_by(id=instance_id, user_id=uid).first()
    if not instance:
        return jsonify({'error': 'Instance not found'}), 404
    
    versions = InstanceVersion.query.filter_by(component_instance_id=instance_id)\
        .order_by(InstanceVersion.version_number.desc()).all()
    return jsonify({'versions': [v.to_dict() for v in versions]}), 200


@component_instances_bp.route('/<int:instance_id>/rollback/<int:version_id>', methods=['POST'])
@jwt_required()
def rollback(instance_id, version_id):
    """Rollback an instance to a specific version."""
    uid = get_user_id()
    instance = ComponentInstance.query.filter_by(id=instance_id, user_id=uid).first()
    if not instance:
        return jsonify({'error': 'Instance not found'}), 404
    
    version = InstanceVersion.query.filter_by(
        id=version_id, component_instance_id=instance_id
    ).first()
    if not version:
        return jsonify({'error': 'Version not found'}), 404
    
    data = request.get_json() or {}
    
    # Save current as a new version first
    new_version = InstanceVersion(
        component_instance_id=instance_id,
        version_number=instance.version + 1,
        configuration=instance.configuration,
        change_notes=data.get('change_notes', f'Rollback to version {version.version_number}'),
    )
    db.session.add(new_version)
    
    # Apply rollback
    instance.configuration = version.configuration
    instance.version = new_version.version_number
    instance.sync_version = (instance.sync_version or 0) + 1
    
    track_sync_change(uid, 'component_instance', instance.id, 'update')
    db.session.commit()
    return jsonify({'instance': instance.to_dict()}), 200


@component_instances_bp.route('/<int:instance_id>/usage-count', methods=['GET'])
@jwt_required()
def usage_count(instance_id):
    """Get usage count of an instance."""
    uid = get_user_id()
    from app.models.app_step import AppStep
    count = AppStep.query.filter_by(
        component_instance_id=instance_id, user_id=uid
    ).count()
    return jsonify({'count': count}), 200


@component_instances_bp.route('/check-name', methods=['GET'])
@jwt_required()
def check_name():
    """Check if a name is unique for component instances."""
    uid = get_user_id()
    name = request.args.get('name', '')
    exclude_id = request.args.get('exclude_id', type=int)
    
    query = ComponentInstance.query.filter_by(user_id=uid, name=name)
    if exclude_id:
        query = query.filter(ComponentInstance.id != exclude_id)
    
    exists = query.first() is not None
    return jsonify({'is_unique': not exists}), 200
