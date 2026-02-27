"""Apps CRUD routes."""
from datetime import datetime, timezone
from flask import Blueprint, request, jsonify
from flask_jwt_extended import jwt_required, get_jwt_identity
from app.database import db
from app.models.app import App, AppVersion, AppExecutionLog
from app.models.app_step import AppStep, StepConnection
from app.models.component import ComponentType, ComponentInstance
from app.sync_utils import track_sync_change

apps_bp = Blueprint('apps', __name__)


def get_user_id():
    return int(get_jwt_identity())


@apps_bp.route('', methods=['GET'])
@jwt_required()
def get_apps():
    """Get all apps. Query params: menu_only, service_only."""
    uid = get_user_id()
    query = App.query.filter_by(user_id=uid)
    
    if request.args.get('menu_only', 'false').lower() == 'true':
        query = query.filter_by(show_in_menu=True, is_active=True)
    elif request.args.get('service_only', 'false').lower() == 'true':
        query = query.filter_by(run_as_service=True, is_active=True)
    
    apps = query.order_by(App.name).all()
    return jsonify({'apps': [a.to_dict() for a in apps]}), 200


@apps_bp.route('/<int:app_id>', methods=['GET'])
@jwt_required()
def get_app(app_id):
    """Get a specific app with steps and triggers."""
    uid = get_user_id()
    app = App.query.filter_by(id=app_id, user_id=uid).first()
    if not app:
        return jsonify({'error': 'App not found'}), 404
    return jsonify({'app': app.to_dict(include_steps=True, include_triggers=True)}), 200


@apps_bp.route('', methods=['POST'])
@jwt_required()
def create_app():
    """Create a new app."""
    uid = get_user_id()
    data = request.get_json()
    if not data:
        return jsonify({'error': 'Missing request body'}), 400
    
    app = App(
        user_id=uid,
        name=data.get('name', ''),
        description=data.get('description'),
        show_in_menu=data.get('show_in_menu', False),
        run_as_service=data.get('run_as_service', False),
        icon=data.get('icon'),
        is_active=data.get('is_active', True),
        draft_version=data.get('draft_version', 0),
        published_version=data.get('published_version', 0),
        local_id=data.get('local_id'),
    )
    
    db.session.add(app)
    db.session.flush()
    track_sync_change(uid, 'app', app.id, 'create')
    db.session.commit()
    return jsonify({'app': app.to_dict()}), 201


@apps_bp.route('/<int:app_id>', methods=['PUT'])
@jwt_required()
def update_app(app_id):
    """Update an app."""
    uid = get_user_id()
    app = App.query.filter_by(id=app_id, user_id=uid).first()
    if not app:
        return jsonify({'error': 'App not found'}), 404
    
    data = request.get_json()
    updatable = [
        'name', 'description', 'show_in_menu', 'run_as_service',
        'icon', 'is_active', 'draft_version', 'published_version', 'local_id'
    ]
    
    for field in updatable:
        if field in data:
            setattr(app, field, data[field])
    
    app.sync_version = (app.sync_version or 0) + 1
    track_sync_change(uid, 'app', app.id, 'update')
    db.session.commit()
    return jsonify({'app': app.to_dict()}), 200


@apps_bp.route('/<int:app_id>', methods=['DELETE'])
@jwt_required()
def delete_app(app_id):
    """Delete an app."""
    uid = get_user_id()
    app = App.query.filter_by(id=app_id, user_id=uid).first()
    if not app:
        return jsonify({'error': 'App not found'}), 404
    
    deleted_id = app.id
    db.session.delete(app)
    track_sync_change(uid, 'app', deleted_id, 'delete')
    db.session.commit()
    return jsonify({'message': 'App deleted'}), 200


# Versioning
@apps_bp.route('/<int:app_id>/versions', methods=['GET'])
@jwt_required()
def get_versions(app_id):
    """Get all versions of an app."""
    uid = get_user_id()
    versions = AppVersion.query.filter_by(user_id=uid, app_id=app_id)\
        .order_by(AppVersion.version_number.desc()).all()
    return jsonify({'versions': [v.to_dict() for v in versions]}), 200


@apps_bp.route('/<int:app_id>/publish', methods=['POST'])
@jwt_required()
def publish_app(app_id):
    """Publish a new version of an app."""
    uid = get_user_id()
    app = App.query.filter_by(id=app_id, user_id=uid).first()
    if not app:
        return jsonify({'error': 'App not found'}), 404
    
    data = request.get_json() or {}
    
    # Get next version number
    max_version = db.session.query(db.func.max(AppVersion.version_number))\
        .filter_by(app_id=app_id).scalar() or 0
    next_version = max_version + 1
    
    version = AppVersion(
        user_id=uid,
        app_id=app_id,
        version_number=next_version,
        workflow_json=data.get('workflow_json'),
        release_notes=data.get('release_notes'),
        is_active=True,
        published_by=data.get('published_by'),
        local_id=data.get('local_id'),
    )
    
    app.published_version = next_version
    
    db.session.add(version)
    track_sync_change(uid, 'app', app.id, 'update')
    db.session.commit()
    return jsonify({'version': version.to_dict()}), 201


@apps_bp.route('/<int:app_id>/restore/<int:version_number>', methods=['POST'])
@jwt_required()
def restore_version(app_id, version_number):
    """Restore an app to a specific version."""
    uid = get_user_id()
    app = App.query.filter_by(id=app_id, user_id=uid).first()
    if not app:
        return jsonify({'error': 'App not found'}), 404
    
    version = AppVersion.query.filter_by(
        app_id=app_id, user_id=uid, version_number=version_number
    ).first()
    if not version:
        return jsonify({'error': 'Version not found'}), 404
    
    app.draft_version = version_number
    track_sync_change(uid, 'app', app.id, 'update')
    db.session.commit()
    return jsonify({'app': app.to_dict(), 'version': version.to_dict()}), 200


# Execution history
@apps_bp.route('/<int:app_id>/executions', methods=['GET'])
@jwt_required()
def get_executions(app_id):
    """Get execution history for an app."""
    uid = get_user_id()
    limit = request.args.get('limit', 100, type=int)
    
    logs = AppExecutionLog.query.filter_by(user_id=uid, app_id=app_id)\
        .order_by(AppExecutionLog.started_at.desc())\
        .limit(limit).all()
    return jsonify({'executions': [l.to_dict() for l in logs]}), 200


@apps_bp.route('/<int:app_id>/executions', methods=['POST'])
@jwt_required()
def create_execution_log(app_id):
    """Create an execution log entry."""
    uid = get_user_id()
    data = request.get_json()
    if not data:
        return jsonify({'error': 'Missing request body'}), 400
    
    log = AppExecutionLog(
        user_id=uid,
        app_id=app_id,
        triggered_by=data.get('triggered_by'),
        started_at=_parse_datetime(data.get('started_at')) or datetime.now(timezone.utc),
        completed_at=_parse_datetime(data.get('completed_at')),
        status=data.get('status'),
        error_message=data.get('error_message'),
        execution_data=data.get('execution_data'),
        parent_execution_id=data.get('parent_execution_id'),
        local_id=data.get('local_id'),
    )
    
    db.session.add(log)
    db.session.flush()
    track_sync_change(uid, 'app_execution_log', log.id, 'create')
    db.session.commit()
    return jsonify({'execution': log.to_dict()}), 201


@apps_bp.route('/<int:app_id>/execution-bundle', methods=['GET'])
@jwt_required()
def get_execution_bundle(app_id):
    """Get all data needed for local execution: app, steps, connections, component types, instances, triggers.
    
    Returns a single JSON payload containing the complete app model graph
    so the desktop client can construct in-memory models and execute locally.
    """
    uid = get_user_id()
    app = App.query.filter_by(id=app_id, user_id=uid).first()
    if not app:
        return jsonify({'error': 'App not found'}), 404
    
    # Get steps with their component type and instance info
    steps = AppStep.query.filter_by(app_id=app_id, user_id=uid).all()
    
    # Get all connections for this app
    connections = StepConnection.query.filter_by(app_id=app_id, user_id=uid).all()
    
    # Collect unique component type IDs and instance IDs from steps
    component_type_ids = {s.component_type_id for s in steps if s.component_type_id}
    component_instance_ids = {s.component_instance_id for s in steps if s.component_instance_id}
    
    # Fetch component types and instances
    component_types = ComponentType.query.filter(
        ComponentType.id.in_(component_type_ids),
        ComponentType.user_id == uid
    ).all() if component_type_ids else []
    
    component_instances = ComponentInstance.query.filter(
        ComponentInstance.id.in_(component_instance_ids),
        ComponentInstance.user_id == uid
    ).all() if component_instance_ids else []
    
    # Get triggers
    from app.models.app_trigger import AppTrigger
    triggers = AppTrigger.query.filter_by(app_id=app_id, user_id=uid).all()
    
    return jsonify({
        'app': app.to_dict(),
        'steps': [s.to_dict() for s in steps],
        'connections': [c.to_dict() for c in connections],
        'component_types': [ct.to_dict() for ct in component_types],
        'component_instances': [ci.to_dict() for ci in component_instances],
        'triggers': [t.to_dict() for t in triggers],
    }), 200


def _parse_datetime(value):
    if not value:
        return None
    if isinstance(value, datetime):
        return value
    try:
        return datetime.fromisoformat(value.replace('Z', '+00:00'))
    except (ValueError, AttributeError):
        return None
