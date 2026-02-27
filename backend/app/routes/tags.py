"""Tags CRUD routes."""
from flask import Blueprint, request, jsonify
from flask_jwt_extended import jwt_required, get_jwt_identity
from app.database import db
from app.models.tag import Tag, LinkTag
from app.sync_utils import track_sync_change

tags_bp = Blueprint('tags', __name__)


def get_user_id():
    return int(get_jwt_identity())


@tags_bp.route('', methods=['GET'])
@jwt_required()
def get_tags():
    """Get all tags for current user."""
    uid = get_user_id()
    search = request.args.get('search', '')
    
    query = Tag.query.filter_by(user_id=uid)
    if search:
        query = query.filter(Tag.name.ilike(f'%{search}%'))
    
    tags = query.order_by(Tag.name).all()
    return jsonify({'tags': [t.to_dict() for t in tags]}), 200


@tags_bp.route('/<int:tag_id>', methods=['GET'])
@jwt_required()
def get_tag(tag_id):
    """Get a specific tag."""
    uid = get_user_id()
    tag = Tag.query.filter_by(id=tag_id, user_id=uid).first()
    if not tag:
        return jsonify({'error': 'Tag not found'}), 404
    return jsonify({'tag': tag.to_dict()}), 200


@tags_bp.route('', methods=['POST'])
@jwt_required()
def create_tag():
    """Create a new tag."""
    uid = get_user_id()
    data = request.get_json()
    if not data:
        return jsonify({'error': 'Missing request body'}), 400
    
    name = data.get('name', '').strip()
    if not name:
        return jsonify({'error': 'Tag name is required'}), 400
    
    # Check uniqueness per user
    existing = Tag.query.filter_by(user_id=uid, name=name).first()
    if existing:
        return jsonify({'error': f'Tag "{name}" already exists'}), 409
    
    tag = Tag(
        user_id=uid,
        name=name,
        color=data.get('color', '#007ACC'),
        description=data.get('description'),
        local_id=data.get('local_id'),
    )
    
    db.session.add(tag)
    db.session.flush()
    track_sync_change(uid, 'tag', tag.id, 'create')
    db.session.commit()
    return jsonify({'tag': tag.to_dict()}), 201


@tags_bp.route('/<int:tag_id>', methods=['PUT'])
@jwt_required()
def update_tag(tag_id):
    """Update a tag."""
    uid = get_user_id()
    tag = Tag.query.filter_by(id=tag_id, user_id=uid).first()
    if not tag:
        return jsonify({'error': 'Tag not found'}), 404
    
    data = request.get_json()
    
    if 'name' in data:
        new_name = data['name'].strip()
        existing = Tag.query.filter_by(user_id=uid, name=new_name).first()
        if existing and existing.id != tag_id:
            return jsonify({'error': f'Tag "{new_name}" already exists'}), 409
        tag.name = new_name
    
    if 'color' in data:
        tag.color = data['color']
    if 'description' in data:
        tag.description = data['description']
    
    tag.sync_version = (tag.sync_version or 0) + 1
    track_sync_change(uid, 'tag', tag.id, 'update')
    db.session.commit()
    return jsonify({'tag': tag.to_dict()}), 200


@tags_bp.route('/<int:tag_id>', methods=['DELETE'])
@jwt_required()
def delete_tag(tag_id):
    """Delete a tag."""
    uid = get_user_id()
    tag = Tag.query.filter_by(id=tag_id, user_id=uid).first()
    if not tag:
        return jsonify({'error': 'Tag not found'}), 404
    
    deleted_id = tag.id
    db.session.delete(tag)
    track_sync_change(uid, 'tag', deleted_id, 'delete')
    db.session.commit()
    return jsonify({'message': 'Tag deleted'}), 200


@tags_bp.route('/for-link/<int:link_id>', methods=['GET'])
@jwt_required()
def get_tags_for_link(link_id):
    """Get tags for a specific link."""
    uid = get_user_id()
    link_tags = LinkTag.query.join(Tag).filter(
        LinkTag.link_id == link_id,
        Tag.user_id == uid
    ).all()
    return jsonify({'tags': [lt.tag.to_dict() for lt in link_tags]}), 200
