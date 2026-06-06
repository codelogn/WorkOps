"""HotNav CRUD routes."""
from flask import Blueprint, request, jsonify
from flask_jwt_extended import jwt_required, get_jwt_identity
from app.database import db
from app.models.hotnav import HotNav, HotNavRoot
from app.sync_utils import track_sync_change

hotnav_bp = Blueprint('hotnav', __name__)


def get_user_id():
    return int(get_jwt_identity())


@hotnav_bp.route('', methods=['GET'])
@jwt_required()
def get_hotnavs():
    """Get all HotNavs for current user."""
    uid = get_user_id()
    hotnavs = HotNav.query.filter_by(user_id=uid).order_by(HotNav.sort_order).all()
    return jsonify({'hotnavs': [h.to_dict() for h in hotnavs]}), 200


@hotnav_bp.route('/<int:hotnav_id>', methods=['GET'])
@jwt_required()
def get_hotnav(hotnav_id):
    """Get a specific HotNav."""
    uid = get_user_id()
    hotnav = HotNav.query.filter_by(id=hotnav_id, user_id=uid).first()
    if not hotnav:
        return jsonify({'error': 'HotNav not found'}), 404
    return jsonify({'hotnav': hotnav.to_dict()}), 200


@hotnav_bp.route('', methods=['POST'])
@jwt_required()
def create_hotnav():
    """Create a new HotNav."""
    uid = get_user_id()
    data = request.get_json()
    if not data:
        return jsonify({'error': 'Missing request body'}), 400
    
    hotnav = HotNav(
        user_id=uid,
        name=data.get('name', ''),
        include_files=data.get('include_files', False),
        max_depth=data.get('max_depth', 3),
        sort_order=data.get('sort_order', 0),
        local_id=data.get('local_id'),
    )
    
    db.session.add(hotnav)
    db.session.flush()
    
    # Handle roots
    for root_data in data.get('roots', []):
        root = HotNavRoot(
            hot_nav_id=hotnav.id,
            path=root_data.get('path', ''),
            sort_order=root_data.get('sort_order', 0),
            local_id=root_data.get('local_id'),
        )
        db.session.add(root)
    
    track_sync_change(uid, 'hot_nav', hotnav.id, 'create')
    db.session.commit()
    return jsonify({'hotnav': hotnav.to_dict()}), 201


@hotnav_bp.route('/<int:hotnav_id>', methods=['PUT'])
@jwt_required()
def update_hotnav(hotnav_id):
    """Update a HotNav."""
    uid = get_user_id()
    hotnav = HotNav.query.filter_by(id=hotnav_id, user_id=uid).first()
    if not hotnav:
        return jsonify({'error': 'HotNav not found'}), 404
    
    data = request.get_json()
    
    if 'name' in data:
        hotnav.name = data['name']
    if 'include_files' in data:
        hotnav.include_files = data['include_files']
    if 'max_depth' in data:
        hotnav.max_depth = data['max_depth']
    if 'sort_order' in data:
        hotnav.sort_order = data['sort_order']
    
    hotnav.sync_version = (hotnav.sync_version or 0) + 1
    
    # Replace roots if provided
    if 'roots' in data:
        HotNavRoot.query.filter_by(hot_nav_id=hotnav.id).delete()
        for root_data in data['roots']:
            root = HotNavRoot(
                hot_nav_id=hotnav.id,
                path=root_data.get('path', ''),
                sort_order=root_data.get('sort_order', 0),
                local_id=root_data.get('local_id'),
            )
            db.session.add(root)
    
    track_sync_change(uid, 'hot_nav', hotnav.id, 'update')
    db.session.commit()
    return jsonify({'hotnav': hotnav.to_dict()}), 200


@hotnav_bp.route('/<int:hotnav_id>', methods=['DELETE'])
@jwt_required()
def delete_hotnav(hotnav_id):
    """Delete a HotNav."""
    uid = get_user_id()
    hotnav = HotNav.query.filter_by(id=hotnav_id, user_id=uid).first()
    if not hotnav:
        return jsonify({'error': 'HotNav not found'}), 404
    
    deleted_id = hotnav.id
    db.session.delete(hotnav)
    track_sync_change(uid, 'hot_nav', deleted_id, 'delete')
    db.session.commit()
    return jsonify({'message': 'HotNav deleted'}), 200
