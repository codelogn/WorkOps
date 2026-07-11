"""Links CRUD routes - all scoped by authenticated user."""
from datetime import datetime, timezone
from flask import Blueprint, request, jsonify
from flask_jwt_extended import jwt_required, get_jwt_identity
from app.database import db
from app.models.link import Link
from app.models.tag import Tag, LinkTag
from app.sync_utils import track_sync_change

links_bp = Blueprint('links', __name__)


def get_user_id():
    return int(get_jwt_identity())


@links_bp.route('/tree', methods=['GET'])
@jwt_required()
def get_links_tree():
    """Get links as a hierarchical tree (root items with nested children)."""
    uid = get_user_id()
    root_links = Link.query.filter_by(user_id=uid, parent_id=None)\
        .order_by(Link.sort_order).all()
    return jsonify({'links': [l.to_dict(include_children=True, include_tags=True) for l in root_links]}), 200


@links_bp.route('', methods=['GET'])
@jwt_required()
def get_links():
    """Get all links for current user.
    Query params: root_only, parent_id, search, favorites,
                  link_type (int), is_hotclick (bool), has_reminder (bool).
    """
    uid = get_user_id()

    root_only = request.args.get('root_only', 'false').lower() == 'true'
    parent_id = request.args.get('parent_id', type=int)
    search = request.args.get('search', '')
    favorites = request.args.get('favorites', 'false').lower() == 'true'
    link_type = request.args.get('link_type', type=int)
    is_hotclick = request.args.get('is_hotclick', 'false').lower() == 'true'
    has_reminder = request.args.get('has_reminder', 'false').lower() == 'true'

    query = Link.query.filter_by(user_id=uid)

    # Additive filters — applied before the mutually-exclusive block below
    if link_type is not None:
        query = query.filter(Link.type == link_type)
    if is_hotclick:
        query = query.filter(Link.is_hotclick == True)
    if has_reminder:
        # ToDo-type links (formerly Time, type 9) OR any link with reminder enabled.
        # Type 9 is retained for back-compat with rows not yet migrated to ToDo (type 10).
        query = query.filter(db.or_(Link.type == 10, Link.type == 9, Link.enable_reminder == True))

    # Mutually-exclusive structural / text filters
    if favorites:
        query = query.filter(Link.is_favorite == True)
    elif search:
        query = query.filter(
            db.or_(
                Link.name.ilike(f'%{search}%'),
                Link.description.ilike(f'%{search}%'),
                Link.url.ilike(f'%{search}%'),
                Link.notes.ilike(f'%{search}%'),
                Link.whiteboard_search_text.ilike(f'%{search}%'),
                Link.spreadsheet_search_text.ilike(f'%{search}%'),
            )
        )
    elif root_only:
        query = query.filter(Link.parent_id.is_(None))
    elif parent_id is not None:
        query = query.filter_by(parent_id=parent_id)

    links = query.order_by(Link.sort_order).all()
    return jsonify({'links': [l.to_dict(include_children=root_only) for l in links]}), 200


@links_bp.route('/<int:link_id>', methods=['GET'])
@jwt_required()
def get_link(link_id):
    """Get a specific link."""
    uid = get_user_id()
    link = Link.query.filter_by(id=link_id, user_id=uid).first()
    if not link:
        return jsonify({'error': 'Link not found'}), 404
    return jsonify({'link': link.to_dict(include_children=True)}), 200


@links_bp.route('', methods=['POST'])
@jwt_required()
def create_link():
    """Create a new link."""
    uid = get_user_id()
    data = request.get_json()
    if not data:
        return jsonify({'error': 'Missing request body'}), 400
    
    link = Link(
        user_id=uid,
        name=data.get('name', ''),
        url=data.get('url'),
        type=data.get('type', 0),
        command=data.get('command'),
        terminal_type=data.get('terminal_type'),
        cron_schedule=data.get('cron_schedule'),
        enable_cron_schedule=data.get('enable_cron_schedule', False),
        description=data.get('description'),
        notes=data.get('notes'),
        icon_path=data.get('icon_path'),
        parent_id=data.get('parent_id'),
        sort_order=data.get('sort_order', 0),
        is_expanded=data.get('is_expanded', False),
        is_selected=data.get('is_selected', False),
        is_favorite=data.get('is_favorite', False),
        is_hotclick=data.get('is_hotclick', False),
        is_win_start_enabled=data.get('is_win_start_enabled', False),
        start_at=_parse_datetime(data.get('start_at')),
        previous_start_at=_parse_datetime(data.get('previous_start_at')),
        recurrence_kind=data.get('recurrence_kind'),
        recurrence_rule_json=data.get('recurrence_rule_json'),
        notify_before_minutes=data.get('notify_before_minutes'),
        snoozed_until=_parse_datetime(data.get('snoozed_until')),
        enable_reminder=data.get('enable_reminder', False),
        minutes_interval=data.get('minutes_interval'),
        notification_type=data.get('notification_type', 0),
        status=data.get('status'),
        tray_menu_placement=data.get('tray_menu_placement', ''),
        menu_placement=data.get('menu_placement', ''),
        slideshow_config_json=data.get('slideshow_config_json'),
        folder_open_targets=data.get('folder_open_targets'),
        sticky_note_color=data.get('sticky_note_color'),
        sticky_note_font_color=data.get('sticky_note_font_color'),
        sticky_note_font_family=data.get('sticky_note_font_family'),
        sticky_note_font_size=data.get('sticky_note_font_size'),
        sticky_note_pinned=data.get('sticky_note_pinned', False),
        event_automation_config_json=data.get('event_automation_config_json'),
        web_service_config_json=data.get('web_service_config_json'),
        terminals_config_json=data.get('terminals_config_json'),
        server_config_json=data.get('server_config_json'),
        whiteboard_config_json=data.get('whiteboard_config_json'),
        whiteboard_search_text=data.get('whiteboard_search_text'),
        spreadsheet_config_json=data.get('spreadsheet_config_json'),
        spreadsheet_search_text=data.get('spreadsheet_search_text'),
        local_id=data.get('local_id'),
    )
    
    db.session.add(link)
    db.session.flush()  # Get the ID
    
    # Handle tags
    tag_ids = data.get('tag_ids', [])
    for tag_id in tag_ids:
        tag = Tag.query.filter_by(id=tag_id, user_id=uid).first()
        if tag:
            link_tag = LinkTag(link_id=link.id, tag_id=tag.id)
            db.session.add(link_tag)
    
    track_sync_change(uid, 'link', link.id, 'create')
    db.session.commit()
    return jsonify({'link': link.to_dict()}), 201


@links_bp.route('/<int:link_id>', methods=['PUT'])
@jwt_required()
def update_link(link_id):
    """Update a link."""
    uid = get_user_id()
    link = Link.query.filter_by(id=link_id, user_id=uid).first()
    if not link:
        return jsonify({'error': 'Link not found'}), 404
    
    data = request.get_json()
    
    # Update scalar fields
    updatable = [
        'name', 'url', 'type', 'command', 'terminal_type', 'cron_schedule',
        'enable_cron_schedule', 'description', 'notes', 'icon_path',
        'parent_id', 'sort_order', 'is_expanded', 'is_selected', 'is_favorite', 'is_hotclick',
        'is_win_start_enabled', 'recurrence_kind', 'recurrence_rule_json', 'notify_before_minutes',
        'enable_reminder', 'minutes_interval', 'notification_type', 'status',
        'tray_menu_placement', 'menu_placement', 'local_id', 'slideshow_config_json',
        'folder_open_targets',
        'sticky_note_color', 'sticky_note_font_color', 'sticky_note_font_family', 'sticky_note_font_size',
        'sticky_note_pinned',
        'event_automation_config_json',
        'web_service_config_json',
        'terminals_config_json',
        'server_config_json',
        'whiteboard_config_json', 'whiteboard_search_text',
        'spreadsheet_config_json', 'spreadsheet_search_text',
    ]
    datetime_fields = ['start_at', 'previous_start_at', 'snoozed_until']
    
    for field in updatable:
        if field in data:
            setattr(link, field, data[field])
    
    for field in datetime_fields:
        if field in data:
            setattr(link, field, _parse_datetime(data[field]))
    
    link.sync_version = (link.sync_version or 0) + 1
    
    # Handle tags if provided
    if 'tag_ids' in data:
        LinkTag.query.filter_by(link_id=link.id).delete()
        for tag_id in data['tag_ids']:
            tag = Tag.query.filter_by(id=tag_id, user_id=uid).first()
            if tag:
                db.session.add(LinkTag(link_id=link.id, tag_id=tag.id))
    
    track_sync_change(uid, 'link', link.id, 'update')
    db.session.commit()
    return jsonify({'link': link.to_dict()}), 200


@links_bp.route('/<int:link_id>', methods=['DELETE'])
@jwt_required()
def delete_link(link_id):
    """Delete a link and its children recursively."""
    uid = get_user_id()
    link = Link.query.filter_by(id=link_id, user_id=uid).first()
    if not link:
        return jsonify({'error': 'Link not found'}), 404
    
    deleted_id = link.id
    db.session.delete(link)
    track_sync_change(uid, 'link', deleted_id, 'delete')
    db.session.commit()
    return jsonify({'message': 'Link deleted'}), 200


@links_bp.route('/<int:link_id>/access', methods=['POST'])
@jwt_required()
def update_access(link_id):
    """Update access tracking for a link."""
    uid = get_user_id()
    link = Link.query.filter_by(id=link_id, user_id=uid).first()
    if not link:
        return jsonify({'error': 'Link not found'}), 404
    
    link.last_accessed_at = datetime.now(timezone.utc)
    link.access_count = (link.access_count or 0) + 1
    db.session.commit()
    return jsonify({'link': link.to_dict()}), 200


@links_bp.route('/<int:link_id>/move', methods=['POST'])
@jwt_required()
def move_link(link_id):
    """Move a link to a new parent/position."""
    uid = get_user_id()
    link = Link.query.filter_by(id=link_id, user_id=uid).first()
    if not link:
        return jsonify({'error': 'Link not found'}), 404
    
    data = request.get_json()
    link.parent_id = data.get('parent_id')
    link.sort_order = data.get('sort_order', 0)
    link.sync_version = (link.sync_version or 0) + 1
    track_sync_change(uid, 'link', link.id, 'update')
    db.session.commit()
    return jsonify({'link': link.to_dict()}), 200


@links_bp.route('/max-sort-order', methods=['GET'])
@jwt_required()
def max_sort_order():
    """Get max sort order for a given parent."""
    uid = get_user_id()
    parent_id = request.args.get('parent_id', type=int)
    
    query = Link.query.filter_by(user_id=uid)
    if parent_id:
        query = query.filter_by(parent_id=parent_id)
    else:
        query = query.filter(Link.parent_id.is_(None))
    
    result = query.with_entities(db.func.max(Link.sort_order)).scalar()
    return jsonify({'max_sort_order': result or 0}), 200


@links_bp.route('/favorites', methods=['GET'])
@jwt_required()
def get_favorites():
    """Get all favorite links."""
    uid = get_user_id()
    links = Link.query.filter_by(user_id=uid, is_favorite=True)\
        .order_by(Link.sort_order).all()
    return jsonify({'links': [l.to_dict() for l in links]}), 200


@links_bp.route('/<int:link_id>/toggle-favorite', methods=['POST'])
@jwt_required()
def toggle_favorite(link_id):
    """Toggle the favorite status of a link."""
    uid = get_user_id()
    link = Link.query.filter_by(id=link_id, user_id=uid).first()
    if not link:
        return jsonify({'error': 'Link not found'}), 404
    
    link.is_favorite = not link.is_favorite
    link.sync_version = (link.sync_version or 0) + 1
    track_sync_change(uid, 'link', link.id, 'update')
    db.session.commit()
    return jsonify({'link': link.to_dict()}), 200


@links_bp.route('/most-accessed', methods=['GET'])
@jwt_required()
def most_accessed():
    """Get most accessed links."""
    uid = get_user_id()
    count = request.args.get('count', 10, type=int)
    links = Link.query.filter_by(user_id=uid)\
        .order_by(Link.access_count.desc())\
        .limit(count).all()
    return jsonify({'links': [l.to_dict() for l in links]}), 200


@links_bp.route('/recently-accessed', methods=['GET'])
@jwt_required()
def recently_accessed():
    """Get recently accessed links."""
    uid = get_user_id()
    count = request.args.get('count', 10, type=int)
    links = Link.query.filter_by(user_id=uid)\
        .filter(Link.last_accessed_at.isnot(None))\
        .order_by(Link.last_accessed_at.desc())\
        .limit(count).all()
    return jsonify({'links': [l.to_dict() for l in links]}), 200


@links_bp.route('/<int:link_id>/tags/<int:tag_id>', methods=['POST'])
@jwt_required()
def add_tag_to_link(link_id, tag_id):
    """Add a tag to a link."""
    uid = get_user_id()
    link = Link.query.filter_by(id=link_id, user_id=uid).first()
    tag = Tag.query.filter_by(id=tag_id, user_id=uid).first()
    
    if not link or not tag:
        return jsonify({'error': 'Link or tag not found'}), 404
    
    existing = LinkTag.query.filter_by(link_id=link_id, tag_id=tag_id).first()
    if not existing:
        db.session.add(LinkTag(link_id=link_id, tag_id=tag_id))
        db.session.commit()
    
    return jsonify({'message': 'Tag added'}), 200


@links_bp.route('/<int:link_id>/tags/<int:tag_id>', methods=['DELETE'])
@jwt_required()
def remove_tag_from_link(link_id, tag_id):
    """Remove a tag from a link."""
    uid = get_user_id()
    link = Link.query.filter_by(id=link_id, user_id=uid).first()
    if not link:
        return jsonify({'error': 'Link not found'}), 404
    
    LinkTag.query.filter_by(link_id=link_id, tag_id=tag_id).delete()
    db.session.commit()
    return jsonify({'message': 'Tag removed'}), 200


def _parse_datetime(value):
    """Parse ISO datetime string or return None."""
    if not value:
        return None
    if isinstance(value, datetime):
        return value
    try:
        return datetime.fromisoformat(value.replace('Z', '+00:00'))
    except (ValueError, AttributeError):
        return None
