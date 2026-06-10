"""Sync routes — bidirectional sync between desktop SQLite and remote API."""
from datetime import datetime, timezone, timedelta
from flask import Blueprint, request, jsonify, current_app
from flask_jwt_extended import jwt_required, get_jwt_identity
from app.database import db
from app.models.sync_metadata import SyncMetadata
from app.models.sync_lock import SyncLock, _ensure_utc
from app.models.sync_error_log import SyncErrorLog
import traceback
from app.models.link import Link
from app.models.tag import Tag, LinkTag
from app.models.settings import AppSettings, AppSetting
from app.models.notification import Notification
from app.models.hotnav import HotNav, HotNavRoot
from app.models.app import App, AppVersion, AppExecutionLog
from app.models.app_step import AppStep, StepConnection
from app.models.app_trigger import AppTrigger
from app.models.component import ComponentType, ComponentInstance, InstanceVersion
from app.models.link_rule import LinkRule, LinkRuleAction

sync_bp = Blueprint('sync', __name__)

# Map entity type strings to model classes
ENTITY_MAP = {
    'link': Link,
    'tag': Tag,
    'link_tag': LinkTag,
    'app_settings': AppSettings,
    'app_setting': AppSetting,
    'notification': Notification,
    'hot_nav': HotNav,
    'hot_nav_root': HotNavRoot,
    'app': App,
    'app_version': AppVersion,
    'app_execution_log': AppExecutionLog,
    'app_step': AppStep,
    'step_connection': StepConnection,
    'app_trigger': AppTrigger,
    'component_type': ComponentType,
    'component_instance': ComponentInstance,
    'instance_version': InstanceVersion,
    'link_rule': LinkRule,
    'link_rule_action': LinkRuleAction,
}


def get_user_id():
    return int(get_jwt_identity())


def _log_sync_error(user_id, operation, error_message, entity_type=None, client_id=None, details=None):
    """Persist a sync/import error for the dashboard error log."""
    try:
        entry = SyncErrorLog(
            user_id=user_id,
            operation=operation,
            entity_type=entity_type,
            client_id=client_id,
            error_message=str(error_message)[:2000],
            details=details[:4000] if details else None,
        )
        db.session.add(entry)
        db.session.commit()
    except Exception:
        db.session.rollback()


@sync_bp.route('/push', methods=['POST'])
@jwt_required()
def push_changes():
    """
    Client pushes local changes to server.
    
    Request body:
    {
        "client_id": "desktop-abc123",
        "changes": [
            {
                "entity_type": "link",
                "action": "create|update|delete",
                "local_id": 42,
                "data": { ... entity fields ... },
                "client_sync_version": 5
            }
        ]
    }
    
    Response:
    {
        "results": [
            {
                "entity_type": "link",
                "local_id": 42,
                "server_id": 101,
                "status": "applied|conflict|error",
                "server_sync_version": 6,
                "conflict_data": null | { ... server version ... }
            }
        ]
    }
    """
    uid = get_user_id()
    data = request.get_json()
    if not data:
        return jsonify({'error': 'Missing request body'}), 400
    
    client_id = data.get('client_id', 'unknown')
    changes = data.get('changes', [])
    current_app.logger.info('[SYNC PUSH] client=%s, user=%s, changes=%d', client_id, uid, len(changes))
    results = []
    
    # Check for lock — another client might be pushing
    _cleanup_expired_locks(uid)
    active_lock = _get_active_lock(uid)
    if active_lock and active_lock.client_id != client_id:
        return jsonify({
            'error': 'Sync locked by another client',
            'held_by': active_lock.client_id,
            'retry_after_seconds': max(1, int((_ensure_utc(active_lock.expires_at) - datetime.now(timezone.utc)).total_seconds())),
        }), 409
    
    for change in changes:
        entity_type = change.get('entity_type')
        action = change.get('action')
        local_id = change.get('local_id')
        entity_data = change.get('data', {})
        client_sync_version = change.get('client_sync_version', 0)
        
        model_class = ENTITY_MAP.get(entity_type)
        if not model_class:
            results.append({
                'entity_type': entity_type,
                'local_id': local_id,
                'status': 'error',
                'error': f'Unknown entity type: {entity_type}'
            })
            continue
        
        try:
            result = _process_change(
                uid, client_id, model_class, entity_type,
                action, local_id, entity_data, client_sync_version
            )
            results.append(result)
        except Exception as e:
            db.session.rollback()
            _log_sync_error(uid, 'push', str(e), entity_type=entity_type, client_id=client_id, details=traceback.format_exc())
            results.append({
                'entity_type': entity_type,
                'local_id': local_id,
                'status': 'error',
                'error': str(e)
            })
    
    try:
        db.session.commit()
    except Exception as e:
        db.session.rollback()
        _log_sync_error(uid, 'push', f'Commit failed: {str(e)}', client_id=client_id, details=traceback.format_exc())
        current_app.logger.error('[SYNC PUSH] Commit failed: %s', str(e))
        return jsonify({'error': f'Commit failed: {str(e)}'}), 500
    
    applied = sum(1 for r in results if r.get('status') == 'applied')
    errors = sum(1 for r in results if r.get('status') == 'error')
    conflicts = sum(1 for r in results if r.get('status') == 'conflict')
    current_app.logger.info('[SYNC PUSH] Done: applied=%d, errors=%d, conflicts=%d', applied, errors, conflicts)
    return jsonify({'results': results}), 200


@sync_bp.route('/pull', methods=['POST'])
@jwt_required()
def pull_changes():
    """
    Client pulls server changes since last sync.
    
    Request body:
    {
        "client_id": "desktop-abc123",
        "last_sync_versions": {
            "link": 10,
            "tag": 5,
            "app": 3
        }
    }
    
    Response:
    {
        "changes": {
            "link": [
                {
                    "server_id": 101,
                    "local_id": 42,
                    "action": "create|update|delete",
                    "data": { ... },
                    "sync_version": 11
                }
            ]
        },
        "current_versions": {
            "link": 15,
            "tag": 5,
            "app": 7
        }
    }
    """
    uid = get_user_id()
    data = request.get_json()
    if not data:
        return jsonify({'error': 'Missing request body'}), 400
    
    client_id = data.get('client_id', 'unknown')
    last_sync_versions = data.get('last_sync_versions', {})
    current_app.logger.info('[SYNC PULL] client=%s, user=%s', client_id, uid)
    
    changes = {}
    current_versions = {}
    
    for entity_type, model_class in ENTITY_MAP.items():
        # Skip join tables without user_id
        if entity_type == 'link_tag':
            continue
        
        last_version = last_sync_versions.get(entity_type, 0)
        
        # Get changes from sync metadata
        sync_records = SyncMetadata.query.filter(
            SyncMetadata.user_id == uid,
            SyncMetadata.entity_type == entity_type,
            SyncMetadata.sync_version > last_version,
            SyncMetadata.client_id != client_id  # Don't echo back own changes
        ).order_by(SyncMetadata.sync_version).all()
        
        if sync_records:
            entity_changes = []
            for rec in sync_records:
                change_entry = {
                    'server_id': rec.entity_id,
                    'local_id': rec.local_id,
                    'action': rec.action,
                    'sync_version': rec.sync_version,
                }
                
                if rec.action != 'delete':
                    # Fetch current entity data
                    if hasattr(model_class, 'user_id'):
                        entity = model_class.query.filter_by(
                            id=rec.entity_id, user_id=uid
                        ).first()
                    else:
                        entity = model_class.query.get(rec.entity_id)
                    
                    if entity and hasattr(entity, 'to_dict'):
                        change_entry['data'] = entity.to_dict()
                    elif entity:
                        change_entry['data'] = {
                            c.name: getattr(entity, c.name)
                            for c in entity.__table__.columns
                        }
                
                entity_changes.append(change_entry)
            
            changes[entity_type] = entity_changes
        
        # Get max sync version for this entity type
        max_version = db.session.query(
            db.func.max(SyncMetadata.sync_version)
        ).filter_by(
            user_id=uid,
            entity_type=entity_type
        ).scalar()
        current_versions[entity_type] = max_version or 0
    
    total_changes = sum(len(v) for v in changes.values())
    current_app.logger.info('[SYNC PULL] Done: %d total changes across %d entity types', total_changes, len(changes))
    return jsonify({
        'changes': changes,
        'current_versions': current_versions
    }), 200


@sync_bp.route('/status', methods=['GET'])
@jwt_required()
def sync_status():
    """Get current sync status — version counts per entity."""
    uid = get_user_id()
    
    status = {}
    for entity_type in ENTITY_MAP:
        if entity_type == 'link_tag':
            continue
        max_version = db.session.query(
            db.func.max(SyncMetadata.sync_version)
        ).filter_by(user_id=uid, entity_type=entity_type).scalar()
        
        total = db.session.query(db.func.count(SyncMetadata.id))\
            .filter_by(user_id=uid, entity_type=entity_type).scalar()
        
        status[entity_type] = {
            'max_sync_version': max_version or 0,
            'total_sync_records': total or 0,
        }
    
    return jsonify({'sync_status': status}), 200


@sync_bp.route('/activity', methods=['GET'])
@jwt_required()
def sync_activity():
    """Get recent sync activity — last N sync metadata entries with summary."""
    uid = get_user_id()
    limit = request.args.get('limit', 50, type=int)

    # Recent sync entries (most recent first)
    recent = SyncMetadata.query.filter_by(user_id=uid)\
        .order_by(SyncMetadata.changed_at.desc())\
        .limit(limit).all()

    # Summary: count by action
    action_counts = {}
    for row in db.session.query(
        SyncMetadata.action,
        db.func.count(SyncMetadata.id)
    ).filter_by(user_id=uid).group_by(SyncMetadata.action).all():
        action_counts[row[0]] = row[1]

    # Summary: count by entity_type
    type_counts = {}
    for row in db.session.query(
        SyncMetadata.entity_type,
        db.func.count(SyncMetadata.id)
    ).filter_by(user_id=uid).group_by(SyncMetadata.entity_type).all():
        type_counts[row[0]] = row[1]

    # Count distinct clients
    distinct_clients = db.session.query(
        db.func.count(db.func.distinct(SyncMetadata.client_id))
    ).filter_by(user_id=uid).scalar() or 0

    # Conflicts
    conflicts = SyncMetadata.query.filter_by(
        user_id=uid, conflict_resolved=False
    ).filter(SyncMetadata.conflict_data.isnot(None)).count()

    # Last sync time
    last_sync = db.session.query(
        db.func.max(SyncMetadata.changed_at)
    ).filter_by(user_id=uid).scalar()

    # Active locks
    now = datetime.now(timezone.utc)
    active_lock = SyncLock.query.filter(
        SyncLock.user_id == uid,
        SyncLock.expires_at >= now
    ).first()

    return jsonify({
        'entries': [e.to_dict() for e in recent],
        'summary': {
            'total_entries': sum(type_counts.values()) if type_counts else 0,
            'by_action': action_counts,
            'by_entity_type': type_counts,
            'distinct_clients': distinct_clients,
            'unresolved_conflicts': conflicts,
            'last_sync_at': last_sync.isoformat() if last_sync else None,
        },
        'active_lock': active_lock.to_dict() if active_lock else None,
    }), 200


@sync_bp.route('/error-logs', methods=['GET'])
@jwt_required()
def get_error_logs():
    """Return recent sync/import error logs."""
    uid = get_user_id()
    limit = request.args.get('limit', 50, type=int)
    logs = SyncErrorLog.query.filter_by(user_id=uid)\
        .order_by(SyncErrorLog.created_at.desc())\
        .limit(limit).all()
    return jsonify({'logs': [l.to_dict() for l in logs], 'total': len(logs)}), 200


@sync_bp.route('/error-logs', methods=['DELETE'])
@jwt_required()
def clear_error_logs():
    """Delete all sync error logs for the current user."""
    uid = get_user_id()
    deleted = SyncErrorLog.query.filter_by(user_id=uid).delete()
    db.session.commit()
    return jsonify({'deleted': deleted}), 200


@sync_bp.route('/wipe-all-data', methods=['DELETE'])
@jwt_required()
def wipe_all_data():
    """Delete ALL data for the current user — full reset.

    Removes all links, tags, apps, notifications, hotnavs, settings,
    component types/instances, sync metadata, and error logs.
    """
    uid = get_user_id()

    # Delete in reverse dependency order (children first)
    delete_order = [
        'step_connection', 'app_step', 'instance_version',
        'app_setting', 'component_instance', 'app_execution_log',
        'app_version', 'app_trigger', 'link_tag', 'hot_nav_root',
        'app', 'link', 'component_type',
        'hot_nav', 'notification', 'app_settings', 'tag',
    ]

    deleted_counts = {}
    try:
        # Clear sync metadata & error logs
        SyncMetadata.query.filter_by(user_id=uid).delete()
        SyncErrorLog.query.filter_by(user_id=uid).delete()

        # Nullify self-referential FKs before deleting
        Link.query.filter_by(user_id=uid).filter(Link.parent_id.isnot(None))\
            .update({'parent_id': None}, synchronize_session=False)
        AppExecutionLog.query.filter_by(user_id=uid)\
            .filter(AppExecutionLog.parent_execution_id.isnot(None))\
            .update({'parent_execution_id': None}, synchronize_session=False)
        db.session.flush()

        for entity_type in delete_order:
            model_class = ENTITY_MAP.get(entity_type)
            if not model_class:
                continue
            if hasattr(model_class, 'user_id'):
                count = model_class.query.filter_by(user_id=uid).delete()
                if count:
                    deleted_counts[entity_type] = count
            elif entity_type == 'link_tag':
                link_ids = [l.id for l in Link.query.filter_by(user_id=uid).with_entities(Link.id).all()]
                if link_ids:
                    count = LinkTag.query.filter(LinkTag.link_id.in_(link_ids)).delete(synchronize_session=False)
                    if count:
                        deleted_counts['link_tag'] = count
            elif entity_type == 'hot_nav_root':
                hnav_ids = [h.id for h in HotNav.query.filter_by(user_id=uid).with_entities(HotNav.id).all()]
                if hnav_ids:
                    count = HotNavRoot.query.filter(HotNavRoot.hot_nav_id.in_(hnav_ids)).delete(synchronize_session=False)
                    if count:
                        deleted_counts['hot_nav_root'] = count
            elif entity_type == 'instance_version':
                ci_ids = [c.id for c in ComponentInstance.query.filter_by(user_id=uid).with_entities(ComponentInstance.id).all()]
                if ci_ids:
                    count = InstanceVersion.query.filter(InstanceVersion.component_instance_id.in_(ci_ids)).delete(synchronize_session=False)
                    if count:
                        deleted_counts['instance_version'] = count

        db.session.commit()
        return jsonify({'message': 'All data wiped successfully', 'deleted': deleted_counts}), 200
    except Exception as e:
        db.session.rollback()
        return jsonify({'error': f'Wipe failed: {str(e)}'}), 500


@sync_bp.route('/resolve-conflict', methods=['POST'])
@jwt_required()
def resolve_conflict():
    """
    Resolve a sync conflict.
    
    Request body:
    {
        "entity_type": "link",
        "server_id": 101,
        "resolution": "keep_server|keep_client|merge",
        "merged_data": { ... }  // Only if resolution == "merge"
    }
    """
    uid = get_user_id()
    data = request.get_json()
    if not data:
        return jsonify({'error': 'Missing request body'}), 400
    
    entity_type = data.get('entity_type')
    server_id = data.get('server_id') or data.get('entity_id')
    resolution = data.get('resolution')
    
    model_class = ENTITY_MAP.get(entity_type)
    if not model_class:
        return jsonify({'error': f'Unknown entity type: {entity_type}'}), 400
    
    # Clear conflict flags
    conflicts = SyncMetadata.query.filter_by(
        user_id=uid,
        entity_type=entity_type,
        entity_id=server_id,
        has_conflict=True
    ).all()
    
    if not conflicts:
        return jsonify({'error': 'No conflict found'}), 404
    
    if resolution == 'keep_server':
        # Just clear the conflict, server data stays
        for c in conflicts:
            c.has_conflict = False
            c.conflict_data = None
        db.session.commit()
        
        entity = model_class.query.filter_by(id=server_id, user_id=uid).first()
        return jsonify({
            'resolution': 'keep_server',
            'data': entity.to_dict() if entity and hasattr(entity, 'to_dict') else None
        }), 200
    
    elif resolution == 'keep_client':
        # Apply client data from conflict_data
        merged_data = data.get('merged_data')
        if not merged_data:
            # Use conflict_data from the last conflict record
            import json
            for c in conflicts:
                if c.conflict_data:
                    merged_data = json.loads(c.conflict_data) if isinstance(c.conflict_data, str) else c.conflict_data
                    break
        
        if merged_data:
            entity = model_class.query.filter_by(id=server_id, user_id=uid).first()
            if entity:
                _apply_data(entity, merged_data)
        
        for c in conflicts:
            c.has_conflict = False
            c.conflict_data = None
        
        db.session.commit()
        entity = model_class.query.filter_by(id=server_id, user_id=uid).first()
        return jsonify({
            'resolution': 'keep_client',
            'data': entity.to_dict() if entity and hasattr(entity, 'to_dict') else None
        }), 200
    
    elif resolution == 'merge':
        merged_data = data.get('merged_data', {})
        entity = model_class.query.filter_by(id=server_id, user_id=uid).first()
        if entity:
            _apply_data(entity, merged_data)
        
        for c in conflicts:
            c.has_conflict = False
            c.conflict_data = None
        
        db.session.commit()
        return jsonify({
            'resolution': 'merge',
            'data': entity.to_dict() if entity and hasattr(entity, 'to_dict') else None
        }), 200
    
    elif resolution == 'save_as_copy':
        # Accept server version for original entity AND create a new copy from client data
        import json as json_mod
        import copy as copy_mod
        
        # Get client_data from request (the local version to save as copy)
        client_data = data.get('client_data')
        if isinstance(client_data, str):
            try:
                client_data = json_mod.loads(client_data)
            except (json_mod.JSONDecodeError, TypeError):
                client_data = None
        
        # If no client_data in request, try conflict_data from DB
        if not client_data:
            for c in conflicts:
                if c.conflict_data:
                    client_data = json_mod.loads(c.conflict_data) if isinstance(c.conflict_data, str) else c.conflict_data
                    break
        
        copy_id = None
        if client_data:
            # Create a new entity as a copy
            new_entity = model_class(user_id=uid)
            _apply_data(new_entity, client_data, exclude=['id', 'user_id'])
            
            # Distinguish the copy — append " (copy)" to name/title if it has one
            for name_field in ('name', 'title', 'label', 'text'):
                if hasattr(new_entity, name_field):
                    current = getattr(new_entity, name_field)
                    if current:
                        setattr(new_entity, name_field, f"{current} (copy)")
                    break
            
            db.session.add(new_entity)
            db.session.flush()  # get the new ID
            copy_id = new_entity.id
            
            # Create sync metadata for the copy
            copy_meta = SyncMetadata(
                user_id=uid,
                entity_type=entity_type,
                entity_id=copy_id,
                sync_version=1,
                has_conflict=False
            )
            db.session.add(copy_meta)
        
        # Clear conflict on original
        for c in conflicts:
            c.has_conflict = False
            c.conflict_data = None
        
        db.session.commit()
        
        original = model_class.query.filter_by(id=server_id, user_id=uid).first()
        original_meta = SyncMetadata.query.filter_by(
            user_id=uid, entity_type=entity_type, entity_id=server_id
        ).first()
        
        return jsonify({
            'resolution': 'save_as_copy',
            'data': original.to_dict() if original and hasattr(original, 'to_dict') else None,
            'sync_version': original_meta.sync_version if original_meta else 0,
            'copy_id': copy_id
        }), 200
    
    return jsonify({'error': 'Invalid resolution type'}), 400


@sync_bp.route('/full-export', methods=['GET'])
@jwt_required()
def full_export():
    """Export all user data — used for initial sync from server to client and web export."""
    uid = get_user_id()
    
    export = {}
    for entity_type, model_class in ENTITY_MAP.items():
        if hasattr(model_class, 'user_id'):
            entities = model_class.query.filter_by(user_id=uid).all()
        elif entity_type == 'link_tag':
            link_ids = [l.id for l in Link.query.filter_by(user_id=uid).with_entities(Link.id).all()]
            entities = LinkTag.query.filter(LinkTag.link_id.in_(link_ids)).all() if link_ids else []
        elif entity_type == 'hot_nav_root':
            hnav_ids = [h.id for h in HotNav.query.filter_by(user_id=uid).with_entities(HotNav.id).all()]
            entities = HotNavRoot.query.filter(HotNavRoot.hot_nav_id.in_(hnav_ids)).all() if hnav_ids else []
        elif entity_type == 'instance_version':
            ci_ids = [c.id for c in ComponentInstance.query.filter_by(user_id=uid).with_entities(ComponentInstance.id).all()]
            entities = InstanceVersion.query.filter(InstanceVersion.component_instance_id.in_(ci_ids)).all() if ci_ids else []
        else:
            continue
        
        if not entities:
            export[entity_type] = []
        elif hasattr(entities[0], 'to_dict'):
            export[entity_type] = [e.to_dict() for e in entities]
        else:
            export[entity_type] = [
                {c.name: getattr(e, c.name) for c in e.__table__.columns}
                for e in entities
            ]
    
    # Serialize datetimes for JSON
    import json
    from datetime import datetime as dt_type
    def _serialize(obj):
        if isinstance(obj, dt_type):
            return obj.isoformat()
        raise TypeError(f'Not serializable: {type(obj)}')
    
    return json.loads(json.dumps({'export': export}, default=_serialize)), 200


@sync_bp.route('/web-import', methods=['POST'])
@jwt_required()
def web_import():
    """Import data from a JSON file (web UI).
    
    Accepts the same format as full-export: { export: { entity_type: [...] } }
    Wraps the data into the full-import format and delegates to that logic.
    """
    data = request.get_json()
    if not data or 'export' not in data:
        return jsonify({'error': 'Invalid format. Expected { "export": { ... } }'}), 400
    
    # Reformat to match full-import's expected input
    import_data = {
        'client_id': 'web-import',
        'entities': data['export'],
    }
    
    # Delegate to full_import by injecting the reformatted data
    uid = get_user_id()
    entities = import_data['entities']
    client_id = import_data['client_id']
    
    import_results = {}
    id_map = {}
    
    FK_REMAP = {
        'hot_nav_root': {'hot_nav_id': 'hot_nav'},
        'link': {'parent_id': 'link'},
        'link_tag': {'link_id': 'link', 'tag_id': 'tag'},
        'app_setting': {'app_id': 'app'},
        'app_version': {'app_id': 'app'},
        'app_execution_log': {'app_id': 'app', 'parent_execution_id': 'app_execution_log'},
        'app_step': {'app_id': 'app', 'component_type_id': 'component_type',
                     'component_instance_id': 'component_instance', 'invoked_app_id': 'app'},
        'step_connection': {'app_id': 'app', 'from_step_id': 'app_step', 'to_step_id': 'app_step'},
        'app_trigger': {'app_id': 'app'},
        'component_instance': {'component_type_id': 'component_type'},
        'instance_version': {'component_instance_id': 'component_instance'},
    }
    
    delete_order = [
        'step_connection', 'app_step', 'instance_version',
        'app_setting', 'component_instance', 'app_execution_log',
        'app_version', 'app_trigger', 'link_tag', 'hot_nav_root',
        'app', 'link', 'component_type',
        'hot_nav', 'notification', 'app_settings', 'tag',
    ]
    
    try:
        SyncMetadata.query.filter_by(user_id=uid).delete()
        
        for entity_type in delete_order:
            model_class = ENTITY_MAP.get(entity_type)
            if not model_class:
                continue
            if hasattr(model_class, 'user_id'):
                model_class.query.filter_by(user_id=uid).delete()
            elif entity_type == 'link_tag':
                link_ids = [l.id for l in Link.query.filter_by(user_id=uid).with_entities(Link.id).all()]
                if link_ids:
                    LinkTag.query.filter(LinkTag.link_id.in_(link_ids)).delete(synchronize_session=False)
            elif entity_type == 'hot_nav_root':
                hnav_ids = [h.id for h in HotNav.query.filter_by(user_id=uid).with_entities(HotNav.id).all()]
                if hnav_ids:
                    HotNavRoot.query.filter(HotNavRoot.hot_nav_id.in_(hnav_ids)).delete(synchronize_session=False)
            elif entity_type == 'instance_version':
                ci_ids = [c.id for c in ComponentInstance.query.filter_by(user_id=uid).with_entities(ComponentInstance.id).all()]
                if ci_ids:
                    InstanceVersion.query.filter(InstanceVersion.component_instance_id.in_(ci_ids)).delete(synchronize_session=False)
        
        db.session.flush()
    except Exception as e:
        db.session.rollback()
        _log_sync_error(uid, 'web_import', f'Cleanup failed: {str(e)}', client_id=client_id, details=traceback.format_exc())
        return jsonify({'error': f'Pre-import cleanup failed: {str(e)}'}), 500
    
    ordered_types = [
        'tag', 'app_settings', 'notification', 'hot_nav',
        'component_type', 'link', 'app',
        'hot_nav_root', 'link_tag', 'app_trigger', 'app_version',
        'app_execution_log', 'component_instance', 'app_setting',
        'instance_version', 'app_step',
        'step_connection',
    ]
    
    SELF_REF_FK = {
        'link': 'parent_id',
        'app_execution_log': 'parent_execution_id',
    }
    
    for entity_type in ordered_types:
        if entity_type not in entities:
            continue
        
        model_class = ENTITY_MAP.get(entity_type)
        if not model_class:
            continue
        
        id_map.setdefault(entity_type, {})
        remap_rules = FK_REMAP.get(entity_type, {})
        
        entity_list = entities[entity_type]
        
        self_ref_col = SELF_REF_FK.get(entity_type)
        if self_ref_col and len(entity_list) > 1:
            entity_list = _topological_sort(entity_list, self_ref_col)
        
        created = 0
        skipped = 0
        errors = 0
        for entity_data in entity_list:
            local_id = entity_data.get('id') or entity_data.get('local_id')
            
            skip_entity = False
            for fk_col, parent_type in remap_rules.items():
                old_fk_value = entity_data.get(fk_col)
                if old_fk_value is not None:
                    parent_map = id_map.get(parent_type, {})
                    new_fk_value = parent_map.get(int(old_fk_value))
                    if new_fk_value is not None:
                        entity_data[fk_col] = new_fk_value
                    else:
                        if parent_type == entity_type:
                            entity_data[fk_col] = None
                        else:
                            skip_entity = True
                            break
            
            if skip_entity:
                skipped += 1
                continue
            
            try:
                obj = model_class()
                if hasattr(obj, 'user_id'):
                    obj.user_id = uid
                if hasattr(obj, 'local_id'):
                    obj.local_id = local_id
                
                _apply_data(obj, entity_data, exclude=['id', 'user_id', 'local_id'])
                
                db.session.add(obj)
                db.session.flush()
                
                entity_id = getattr(obj, 'id', None)
                if local_id is not None and entity_id is not None:
                    id_map[entity_type][int(local_id)] = entity_id
                
                if entity_id is not None:
                    sync_meta = SyncMetadata(
                        user_id=uid,
                        entity_type=entity_type,
                        entity_id=entity_id,
                        local_id=local_id,
                        client_id=client_id,
                        action='create',
                        sync_version=1,
                    )
                    db.session.add(sync_meta)
                created += 1
            except Exception as e:
                db.session.rollback()
                errors += 1
                _log_sync_error(uid, 'web_import', str(e), entity_type=entity_type, client_id=client_id,
                                details=f"local_id={local_id}\n{traceback.format_exc()}")
        
        result = {'created': created}
        if skipped:
            result['skipped'] = skipped
        if errors:
            result['errors'] = errors
        import_results[entity_type] = result
    
    try:
        db.session.commit()
    except Exception as e:
        db.session.rollback()
        _log_sync_error(uid, 'web_import', f'Import failed: {str(e)}', client_id=client_id, details=traceback.format_exc())
        return jsonify({'error': f'Import failed: {str(e)}'}), 500
    
    return jsonify({'results': import_results}), 200


@sync_bp.route('/full-import', methods=['POST'])
@jwt_required()
def full_import():
    """Import all data from client — used for initial upload to server.
    
    Deletes existing user data first (to avoid UNIQUE constraint violations),
    then inserts fresh data with proper FK remapping.
    """
    uid = get_user_id()
    data = request.get_json()
    if not data:
        return jsonify({'error': 'Missing request body'}), 400
    
    client_id = data.get('client_id', 'unknown')
    entities = data.get('entities', {})
    
    import_results = {}
    
    # Maps: entity_type → { old_local_id (int) → new_server_id (int) }
    id_map = {}
    
    # FK remapping: entity_type → { fk_column_name: parent_entity_type }
    FK_REMAP = {
        'hot_nav_root': {'hot_nav_id': 'hot_nav'},
        'link': {'parent_id': 'link'},
        'link_tag': {'link_id': 'link', 'tag_id': 'tag'},
        'app_setting': {'app_id': 'app'},
        'app_version': {'app_id': 'app'},
        'app_execution_log': {'app_id': 'app', 'parent_execution_id': 'app_execution_log'},
        'app_step': {'app_id': 'app', 'component_type_id': 'component_type',
                     'component_instance_id': 'component_instance', 'invoked_app_id': 'app'},
        'step_connection': {'app_id': 'app', 'from_step_id': 'app_step', 'to_step_id': 'app_step'},
        'app_trigger': {'app_id': 'app'},
        'component_instance': {'component_type_id': 'component_type'},
        'instance_version': {'component_instance_id': 'component_instance'},
    }
    
    # ── Step 1: Delete existing user data in REVERSE dependency order ──
    # Children first, then parents — respects FK constraints
    delete_order = [
        'step_connection', 'app_step', 'instance_version',
        'app_setting', 'component_instance', 'app_execution_log',
        'app_version', 'app_trigger', 'link_tag', 'hot_nav_root',
        'app', 'link', 'component_type',
        'hot_nav', 'notification', 'app_settings', 'tag',
    ]
    
    try:
        # Clear sync metadata for this user first
        SyncMetadata.query.filter_by(user_id=uid).delete()
        
        for entity_type in delete_order:
            model_class = ENTITY_MAP.get(entity_type)
            if not model_class:
                continue
            if hasattr(model_class, 'user_id'):
                model_class.query.filter_by(user_id=uid).delete()
            elif entity_type == 'link_tag':
                # LinkTag has no user_id — delete via join through links
                link_ids = [l.id for l in Link.query.filter_by(user_id=uid).with_entities(Link.id).all()]
                if link_ids:
                    LinkTag.query.filter(LinkTag.link_id.in_(link_ids)).delete(synchronize_session=False)
            elif entity_type == 'hot_nav_root':
                # HotNavRoot has no user_id — delete via join through hot_navs
                hnav_ids = [h.id for h in HotNav.query.filter_by(user_id=uid).with_entities(HotNav.id).all()]
                if hnav_ids:
                    HotNavRoot.query.filter(HotNavRoot.hot_nav_id.in_(hnav_ids)).delete(synchronize_session=False)
            elif entity_type == 'instance_version':
                # InstanceVersion has no user_id — delete via component_instances
                ci_ids = [c.id for c in ComponentInstance.query.filter_by(user_id=uid).with_entities(ComponentInstance.id).all()]
                if ci_ids:
                    InstanceVersion.query.filter(InstanceVersion.component_instance_id.in_(ci_ids)).delete(synchronize_session=False)
        
        db.session.flush()
    except Exception as e:
        db.session.rollback()
        _log_sync_error(uid, 'full_import', f'Cleanup failed: {str(e)}', client_id=client_id, details=traceback.format_exc())
        return jsonify({'error': f'Pre-import cleanup failed: {str(e)}'}), 500
    
    # ── Step 2: Insert fresh data in dependency order ──
    ordered_types = [
        'tag', 'app_settings', 'notification', 'hot_nav',
        'component_type', 'link', 'app',
        'hot_nav_root', 'link_tag', 'app_trigger', 'app_version',
        'app_execution_log', 'component_instance', 'app_setting',
        'instance_version', 'app_step',
        'step_connection',
    ]
    
    # Self-referential FK columns: entity types whose FK points back to themselves.
    # These need topological sorting so parents are inserted before children.
    SELF_REF_FK = {
        'link': 'parent_id',
        'app_execution_log': 'parent_execution_id',
    }
    
    for entity_type in ordered_types:
        if entity_type not in entities:
            continue
        
        model_class = ENTITY_MAP.get(entity_type)
        if not model_class:
            continue
        
        id_map.setdefault(entity_type, {})
        remap_rules = FK_REMAP.get(entity_type, {})
        
        entity_list = entities[entity_type]
        
        # For self-referential types, topologically sort: roots first, then children
        self_ref_col = SELF_REF_FK.get(entity_type)
        if self_ref_col and len(entity_list) > 1:
            entity_list = _topological_sort(entity_list, self_ref_col)
        
        created = 0
        skipped = 0
        errors = 0
        for entity_data in entity_list:
            local_id = entity_data.get('id') or entity_data.get('local_id')
            
            # Remap foreign key columns from old local IDs to new server IDs
            skip_entity = False
            for fk_col, parent_type in remap_rules.items():
                old_fk_value = entity_data.get(fk_col)
                if old_fk_value is not None:
                    parent_map = id_map.get(parent_type, {})
                    new_fk_value = parent_map.get(int(old_fk_value))
                    if new_fk_value is not None:
                        entity_data[fk_col] = new_fk_value
                    else:
                        # For self-ref FK, set to NULL instead of skipping
                        # (the parent may not exist — orphaned child)
                        if parent_type == entity_type:
                            entity_data[fk_col] = None
                        else:
                            skip_entity = True
                            break
            
            if skip_entity:
                skipped += 1
                continue
            
            try:
                # Create entity
                obj = model_class()
                if hasattr(obj, 'user_id'):
                    obj.user_id = uid
                if hasattr(obj, 'local_id'):
                    obj.local_id = local_id
                
                _apply_data(obj, entity_data, exclude=['id', 'user_id', 'local_id'])
                
                db.session.add(obj)
                db.session.flush()
                
                # Record old→new ID mapping (skip for join tables without id)
                entity_id = getattr(obj, 'id', None)
                if local_id is not None and entity_id is not None:
                    id_map[entity_type][int(local_id)] = entity_id
                
                # Record sync metadata (skip for join tables without id)
                if entity_id is not None:
                    sync_meta = SyncMetadata(
                        user_id=uid,
                        entity_type=entity_type,
                        entity_id=entity_id,
                        local_id=local_id,
                        client_id=client_id,
                        action='create',
                        sync_version=1,
                    )
                    db.session.add(sync_meta)
                created += 1
            except Exception as e:
                db.session.rollback()
                errors += 1
                _log_sync_error(uid, 'full_import', str(e), entity_type=entity_type, client_id=client_id,
                                details=f"local_id={local_id}\n{traceback.format_exc()}")
        
        result = {'created': created}
        if skipped:
            result['skipped'] = skipped
        if errors:
            result['errors'] = errors
        import_results[entity_type] = result
    
    try:
        db.session.commit()
    except Exception as e:
        db.session.rollback()
        _log_sync_error(uid, 'full_import', f'Import failed: {str(e)}', client_id=client_id, details=traceback.format_exc())
        return jsonify({'error': f'Import failed: {str(e)}'}), 500
    
    return jsonify({'results': import_results}), 200


# ─── Internal helpers ──────────────────────────────────────────

def _process_change(uid, client_id, model_class, entity_type, action, local_id, entity_data, client_sync_version):
    """Process a single sync change from the client."""
    
    # Look up if we already have a server record for this local_id
    existing_meta = SyncMetadata.query.filter_by(
        user_id=uid,
        entity_type=entity_type,
        local_id=local_id,
    ).first()
    
    if action == 'create':
        return _handle_create(uid, client_id, model_class, entity_type, local_id, entity_data)
    elif action == 'update':
        return _handle_update(uid, client_id, model_class, entity_type, local_id, entity_data, client_sync_version, existing_meta)
    elif action == 'delete':
        return _handle_delete(uid, client_id, model_class, entity_type, local_id, existing_meta)
    else:
        return {'entity_type': entity_type, 'local_id': local_id, 'status': 'error', 'error': f'Unknown action: {action}'}


def _handle_create(uid, client_id, model_class, entity_type, local_id, entity_data):
    """Handle a create change."""
    obj = model_class()
    if hasattr(obj, 'user_id'):
        obj.user_id = uid
    if hasattr(obj, 'local_id'):
        obj.local_id = local_id
    
    _apply_data(obj, entity_data, exclude=['id', 'user_id'])
    
    db.session.add(obj)
    db.session.flush()
    
    # Get next sync version for this entity type
    max_version = db.session.query(
        db.func.max(SyncMetadata.sync_version)
    ).filter_by(user_id=uid, entity_type=entity_type).scalar() or 0
    
    new_version = max_version + 1
    
    sync_meta = SyncMetadata(
        user_id=uid,
        entity_type=entity_type,
        entity_id=obj.id,
        local_id=local_id,
        client_id=client_id,
        action='create',
        sync_version=new_version,
    )
    db.session.add(sync_meta)
    
    return {
        'entity_type': entity_type,
        'local_id': local_id,
        'server_id': obj.id,
        'status': 'applied',
        'server_sync_version': new_version,
    }


def _handle_update(uid, client_id, model_class, entity_type, local_id, entity_data, client_sync_version, existing_meta):
    """Handle an update change (with conflict detection)."""
    if not existing_meta:
        return {'entity_type': entity_type, 'local_id': local_id, 'status': 'error', 'error': 'Entity not found on server'}
    
    server_id = existing_meta.entity_id
    
    # Check for conflicts: if server version is higher than what client knew about
    if existing_meta.sync_version > client_sync_version:
        # Conflict detected
        import json
        
        existing_meta.has_conflict = True
        existing_meta.conflict_data = json.dumps(entity_data)
        
        # Fetch current server data
        if hasattr(model_class, 'user_id'):
            entity = model_class.query.filter_by(id=server_id, user_id=uid).first()
        else:
            entity = model_class.query.get(server_id)
        
        server_data = None
        if entity and hasattr(entity, 'to_dict'):
            server_data = entity.to_dict()
        
        return {
            'entity_type': entity_type,
            'local_id': local_id,
            'server_id': server_id,
            'status': 'conflict',
            'server_sync_version': existing_meta.sync_version,
            'conflict_data': {
                'server': server_data,
                'client': entity_data,
            }
        }
    
    # No conflict — apply the update
    if hasattr(model_class, 'user_id'):
        entity = model_class.query.filter_by(id=server_id, user_id=uid).first()
    else:
        entity = model_class.query.get(server_id)
    
    if not entity:
        return {'entity_type': entity_type, 'local_id': local_id, 'status': 'error', 'error': 'Server entity missing'}
    
    _apply_data(entity, entity_data, exclude=['id', 'user_id'])
    
    max_version = db.session.query(
        db.func.max(SyncMetadata.sync_version)
    ).filter_by(user_id=uid, entity_type=entity_type).scalar() or 0
    
    new_version = max_version + 1
    
    existing_meta.sync_version = new_version
    existing_meta.client_id = client_id
    existing_meta.action = 'update'
    existing_meta.synced_at = datetime.now(timezone.utc)
    
    return {
        'entity_type': entity_type,
        'local_id': local_id,
        'server_id': server_id,
        'status': 'applied',
        'server_sync_version': new_version,
    }


def _handle_delete(uid, client_id, model_class, entity_type, local_id, existing_meta):
    """Handle a delete change."""
    if not existing_meta:
        return {'entity_type': entity_type, 'local_id': local_id, 'status': 'applied'}
    
    server_id = existing_meta.entity_id
    
    if hasattr(model_class, 'user_id'):
        entity = model_class.query.filter_by(id=server_id, user_id=uid).first()
    else:
        entity = model_class.query.get(server_id)
    
    if entity:
        db.session.delete(entity)
    
    max_version = db.session.query(
        db.func.max(SyncMetadata.sync_version)
    ).filter_by(user_id=uid, entity_type=entity_type).scalar() or 0
    
    new_version = max_version + 1
    
    existing_meta.sync_version = new_version
    existing_meta.client_id = client_id
    existing_meta.action = 'delete'
    existing_meta.synced_at = datetime.now(timezone.utc)
    
    return {
        'entity_type': entity_type,
        'local_id': local_id,
        'server_id': server_id,
        'status': 'applied',
        'server_sync_version': new_version,
    }


def _topological_sort(entities, parent_col):
    """Sort entities so that parents appear before children.
    
    For self-referential FK columns (e.g., link.parent_id → link.id),
    ensures parents are inserted first so their new server IDs are
    available for remapping child FK values.
    """
    by_id = {}
    for e in entities:
        eid = e.get('id') or e.get('local_id')
        if eid is not None:
            by_id[int(eid)] = e
    
    visited = set()
    result = []
    
    def visit(entity):
        eid = entity.get('id') or entity.get('local_id')
        if eid is not None:
            eid = int(eid)
        if eid in visited:
            return
        visited.add(eid)
        
        # Visit parent first (if it exists in the batch)
        parent_val = entity.get(parent_col)
        if parent_val is not None:
            parent_entity = by_id.get(int(parent_val))
            if parent_entity is not None:
                visit(parent_entity)
        
        result.append(entity)
    
    for e in entities:
        visit(e)
    
    return result


def _apply_data(entity, data, exclude=None):
    """Apply dictionary data to a model instance, skipping unknown columns.
    
    Handles C# JSON serialization quirks:
    - ISO 8601 datetime strings → Python datetime objects
    - String values for Integer columns → coerce to int
    """
    exclude = set(exclude or [])
    table = entity.__table__
    columns = {c.name: c for c in table.columns}
    
    for key, value in data.items():
        if key in exclude:
            continue
        col = columns.get(key)
        if col is None:
            continue
        
        # Coerce value to match column type
        if value is not None:
            col_type = type(col.type)
            
            # DateTime columns: parse ISO 8601 strings from C#
            if col_type in (db.DateTime,) or 'DateTime' in str(col.type):
                if isinstance(value, str):
                    try:
                        # Handle Z suffix, fractional seconds, etc.
                        v = value.replace('Z', '+00:00')
                        value = datetime.fromisoformat(v)
                    except (ValueError, TypeError):
                        value = None
            
            # Integer columns: coerce string/float to int
            elif col_type in (db.Integer,) or 'INTEGER' in str(col.type).upper():
                if isinstance(value, str):
                    try:
                        value = int(value)
                    except (ValueError, TypeError):
                        value = None
                elif isinstance(value, float):
                    value = int(value)
            
            # Boolean columns: coerce various truthy values
            elif col_type in (db.Boolean,) or 'BOOLEAN' in str(col.type).upper():
                if isinstance(value, str):
                    value = value.lower() in ('true', '1', 'yes')
                elif isinstance(value, (int, float)):
                    value = bool(value)
        
        setattr(entity, key, value)


# ---------------------------------------------------------------------------
# Sync Locking — prevents two clients from pushing simultaneously
# ---------------------------------------------------------------------------

def _cleanup_expired_locks(uid):
    """Remove all expired locks for a user."""
    now = datetime.now(timezone.utc)
    SyncLock.query.filter(
        SyncLock.user_id == uid,
        SyncLock.expires_at < now
    ).delete(synchronize_session=False)
    db.session.flush()


def _get_active_lock(uid, entity_type=None):
    """Return the active (non-expired) lock for user + optional entity type."""
    now = datetime.now(timezone.utc)
    q = SyncLock.query.filter(
        SyncLock.user_id == uid,
        SyncLock.expires_at >= now,
    )
    if entity_type:
        # Check for global lock OR entity-specific lock
        q = q.filter(
            db.or_(SyncLock.entity_type.is_(None), SyncLock.entity_type == entity_type)
        )
    else:
        q = q.filter(SyncLock.entity_type.is_(None))
    return q.first()


@sync_bp.route('/lock', methods=['POST'])
@jwt_required()
def acquire_lock():
    """
    Acquire a sync lock before pushing.
    
    Request body:
    {
        "client_id": "desktop-abc123",
        "entity_type": null,          // null = global lock, string = per-entity-type lock
        "ttl_seconds": 60             // optional, default 60
    }
    
    Response (200): { "lock": { ... }, "acquired": true }
    Response (409): { "lock": { ... }, "acquired": false, "held_by": "other-client" }
    """
    uid = get_user_id()
    data = request.get_json() or {}
    client_id = data.get('client_id', 'unknown')
    entity_type = data.get('entity_type')  # None = global
    ttl = data.get('ttl_seconds', SyncLock.DEFAULT_TTL_SECONDS)
    
    # Clean up expired locks first
    _cleanup_expired_locks(uid)
    
    # Check for existing active lock
    existing = _get_active_lock(uid, entity_type)
    if existing:
        if existing.client_id == client_id:
            # Same client re-acquiring — just refresh
            existing.refresh(ttl)
            db.session.commit()
            return jsonify({'lock': existing.to_dict(), 'acquired': True}), 200
        else:
            # Different client holds the lock
            return jsonify({
                'lock': existing.to_dict(),
                'acquired': False,
                'held_by': existing.client_id,
                'retry_after_seconds': max(1, int((_ensure_utc(existing.expires_at) - datetime.now(timezone.utc)).total_seconds())),
            }), 409
    
    # Create new lock
    now = datetime.now(timezone.utc)
    lock = SyncLock(
        user_id=uid,
        client_id=client_id,
        entity_type=entity_type,
        acquired_at=now,
        expires_at=now + timedelta(seconds=ttl),
        heartbeat_at=now,
    )
    db.session.add(lock)
    db.session.commit()
    
    return jsonify({'lock': lock.to_dict(), 'acquired': True}), 200


@sync_bp.route('/lock/heartbeat', methods=['POST'])
@jwt_required()
def lock_heartbeat():
    """
    Extend an active lock's expiry (keep-alive).
    
    Request body:
    {
        "client_id": "desktop-abc123",
        "entity_type": null,
        "ttl_seconds": 60
    }
    """
    uid = get_user_id()
    data = request.get_json() or {}
    client_id = data.get('client_id', 'unknown')
    entity_type = data.get('entity_type')
    ttl = data.get('ttl_seconds', SyncLock.DEFAULT_TTL_SECONDS)
    
    _cleanup_expired_locks(uid)
    
    existing = _get_active_lock(uid, entity_type)
    if not existing or existing.client_id != client_id:
        return jsonify({'error': 'No active lock found for this client'}), 404
    
    existing.refresh(ttl)
    db.session.commit()
    
    return jsonify({'lock': existing.to_dict()}), 200


@sync_bp.route('/lock', methods=['DELETE'])
@jwt_required()
def release_lock():
    """
    Release a sync lock after push completes.
    
    Request body:
    {
        "client_id": "desktop-abc123",
        "entity_type": null
    }
    Also accepts query params: ?client_id=xxx&entity_type=yyy
    """
    uid = get_user_id()
    # Accept client_id from JSON body or query params (DELETE body not always supported)
    data = request.get_json(silent=True) or {}
    client_id = data.get('client_id') or request.args.get('client_id', 'unknown')
    entity_type = data.get('entity_type') or request.args.get('entity_type')
    
    q = SyncLock.query.filter(
        SyncLock.user_id == uid,
        SyncLock.client_id == client_id,
    )
    if entity_type:
        q = q.filter(SyncLock.entity_type == entity_type)
    else:
        q = q.filter(SyncLock.entity_type.is_(None))
    
    deleted = q.delete(synchronize_session=False)
    db.session.commit()
    
    return jsonify({'released': deleted > 0}), 200


@sync_bp.route('/lock/status', methods=['GET'])
@jwt_required()
def lock_status():
    """Get all active locks for the current user."""
    uid = get_user_id()
    _cleanup_expired_locks(uid)
    db.session.commit()
    
    locks = SyncLock.query.filter_by(user_id=uid).all()
    return jsonify({
        'locks': [l.to_dict() for l in locks],
    }), 200
