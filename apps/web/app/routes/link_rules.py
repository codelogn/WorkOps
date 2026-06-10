"""Link Rules CRUD routes."""
from datetime import datetime, timezone
from flask import Blueprint, request, jsonify
from flask_jwt_extended import jwt_required, get_jwt_identity
from app.database import db
from app.models.link_rule import LinkRule, LinkRuleAction
from app.sync_utils import track_sync_change

link_rules_bp = Blueprint('link_rules', __name__)


def get_user_id():
    return int(get_jwt_identity())


@link_rules_bp.route('', methods=['GET'])
@jwt_required()
def get_link_rules():
    """List link rules, optionally filtered by link_id."""
    uid = get_user_id()
    link_id = request.args.get('link_id', type=int)

    query = LinkRule.query.filter_by(user_id=uid)
    if link_id is not None:
        query = query.filter(
            (LinkRule.link_id == link_id) | (LinkRule.link_id.is_(None))
        )
    rules = query.order_by(LinkRule.priority, LinkRule.name).all()
    return jsonify({'link_rules': [r.to_dict() for r in rules]}), 200


@link_rules_bp.route('/<int:rule_id>', methods=['GET'])
@jwt_required()
def get_link_rule(rule_id):
    """Get a single link rule with its actions."""
    uid = get_user_id()
    rule = LinkRule.query.filter_by(id=rule_id, user_id=uid).first()
    if not rule:
        return jsonify({'error': 'Link rule not found'}), 404
    return jsonify({'link_rule': rule.to_dict()}), 200


@link_rules_bp.route('', methods=['POST'])
@jwt_required()
def create_link_rule():
    """Create a link rule with optional nested actions."""
    uid = get_user_id()
    data = request.get_json()
    if not data or not data.get('name'):
        return jsonify({'error': 'name is required'}), 400

    rule = LinkRule(
        user_id=uid,
        name=data['name'],
        description=data.get('description'),
        is_enabled=data.get('is_enabled', True),
        trigger_event=data.get('trigger_event', 0),
        link_id=data.get('link_id'),
        conditions_json=data.get('conditions_json'),
        condition_logic=data.get('condition_logic', 'AND'),
        priority=data.get('priority', 0),
        local_id=data.get('local_id'),
    )
    db.session.add(rule)
    db.session.flush()

    for idx, a in enumerate(data.get('actions', [])):
        action = LinkRuleAction(
            user_id=uid,
            link_rule_id=rule.id,
            action_type=a.get('action_type', 0),
            action_config_json=a.get('action_config_json'),
            sort_order=a.get('sort_order', idx),
            is_enabled=a.get('is_enabled', True),
            local_id=a.get('local_id'),
        )
        db.session.add(action)

    track_sync_change(uid, 'link_rule', rule.id, 'create')
    db.session.commit()
    return jsonify({'link_rule': rule.to_dict()}), 201


@link_rules_bp.route('/<int:rule_id>', methods=['PUT'])
@jwt_required()
def update_link_rule(rule_id):
    """Update a link rule; replaces all its actions."""
    uid = get_user_id()
    rule = LinkRule.query.filter_by(id=rule_id, user_id=uid).first()
    if not rule:
        return jsonify({'error': 'Link rule not found'}), 404

    data = request.get_json()
    if not data:
        return jsonify({'error': 'Missing request body'}), 400

    rule.name = data.get('name', rule.name)
    rule.description = data.get('description', rule.description)
    rule.is_enabled = data.get('is_enabled', rule.is_enabled)
    rule.trigger_event = data.get('trigger_event', rule.trigger_event)
    rule.link_id = data.get('link_id', rule.link_id)
    rule.conditions_json = data.get('conditions_json', rule.conditions_json)
    rule.condition_logic = data.get('condition_logic', rule.condition_logic)
    rule.priority = data.get('priority', rule.priority)
    rule.updated_at = datetime.now(timezone.utc)

    if 'actions' in data:
        # Replace all actions
        for existing in list(rule.actions):
            db.session.delete(existing)
        db.session.flush()
        for idx, a in enumerate(data['actions']):
            action = LinkRuleAction(
                user_id=uid,
                link_rule_id=rule.id,
                action_type=a.get('action_type', 0),
                action_config_json=a.get('action_config_json'),
                sort_order=a.get('sort_order', idx),
                is_enabled=a.get('is_enabled', True),
                local_id=a.get('local_id'),
            )
            db.session.add(action)

    track_sync_change(uid, 'link_rule', rule.id, 'update')
    db.session.commit()
    return jsonify({'link_rule': rule.to_dict()}), 200


@link_rules_bp.route('/<int:rule_id>', methods=['DELETE'])
@jwt_required()
def delete_link_rule(rule_id):
    """Delete a link rule (cascades to actions)."""
    uid = get_user_id()
    rule = LinkRule.query.filter_by(id=rule_id, user_id=uid).first()
    if not rule:
        return jsonify({'error': 'Link rule not found'}), 404

    db.session.delete(rule)
    track_sync_change(uid, 'link_rule', rule_id, 'delete')
    db.session.commit()
    return jsonify({'message': 'Link rule deleted'}), 200


@link_rules_bp.route('/<int:rule_id>/toggle', methods=['POST'])
@jwt_required()
def toggle_link_rule(rule_id):
    """Toggle the is_enabled flag."""
    uid = get_user_id()
    rule = LinkRule.query.filter_by(id=rule_id, user_id=uid).first()
    if not rule:
        return jsonify({'error': 'Link rule not found'}), 404

    rule.is_enabled = not rule.is_enabled
    rule.updated_at = datetime.now(timezone.utc)
    track_sync_change(uid, 'link_rule', rule.id, 'update')
    db.session.commit()
    return jsonify({'link_rule': rule.to_dict()}), 200
