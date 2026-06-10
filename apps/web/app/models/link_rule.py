"""Link Rule and LinkRuleAction models."""
from datetime import datetime, timezone
from app.database import db


class LinkRule(db.Model):
    __tablename__ = 'link_rules'

    id = db.Column(db.Integer, primary_key=True, autoincrement=True)
    user_id = db.Column(db.Integer, db.ForeignKey('users.id'), nullable=False, index=True)

    name = db.Column(db.String(255), nullable=False)
    description = db.Column(db.Text, nullable=True)
    is_enabled = db.Column(db.Boolean, default=True)

    # 0=OnOpen 1=OnCreate 2=OnUpdate 3=OnDelete
    trigger_event = db.Column(db.Integer, nullable=False, default=0)
    # null = applies to all links
    link_id = db.Column(db.Integer, nullable=True)

    conditions_json = db.Column(db.Text, nullable=True)
    condition_logic = db.Column(db.String(10), default='AND')
    priority = db.Column(db.Integer, default=0)

    created_at = db.Column(db.DateTime, default=lambda: datetime.now(timezone.utc))
    updated_at = db.Column(db.DateTime, default=lambda: datetime.now(timezone.utc),
                           onupdate=lambda: datetime.now(timezone.utc))

    # Sync tracking
    local_id = db.Column(db.Integer, nullable=True)
    sync_version = db.Column(db.Integer, default=1)
    last_synced_at = db.Column(db.DateTime, nullable=True)

    actions = db.relationship('LinkRuleAction', backref='rule', cascade='all, delete-orphan',
                              order_by='LinkRuleAction.sort_order')

    def to_dict(self, include_actions=True):
        d = {
            'id': self.id,
            'name': self.name,
            'description': self.description,
            'is_enabled': self.is_enabled,
            'trigger_event': self.trigger_event,
            'link_id': self.link_id,
            'conditions_json': self.conditions_json,
            'condition_logic': self.condition_logic,
            'priority': self.priority,
            'created_at': self.created_at.isoformat() if self.created_at else None,
            'updated_at': self.updated_at.isoformat() if self.updated_at else None,
            'local_id': self.local_id,
            'sync_version': self.sync_version,
        }
        if include_actions:
            d['actions'] = [a.to_dict() for a in self.actions]
        return d


class LinkRuleAction(db.Model):
    __tablename__ = 'link_rule_actions'

    id = db.Column(db.Integer, primary_key=True, autoincrement=True)
    user_id = db.Column(db.Integer, db.ForeignKey('users.id'), nullable=False, index=True)
    link_rule_id = db.Column(db.Integer, db.ForeignKey('link_rules.id', ondelete='CASCADE'),
                             nullable=False, index=True)

    # 0=Toast 1=Balloon 2=Sound 3=TextToSpeech 4=ScreenFlash
    # 5=Webhook 6=Email 7=Telegram 8=CustomOverlay
    action_type = db.Column(db.Integer, nullable=False, default=0)
    action_config_json = db.Column(db.Text, nullable=True)
    sort_order = db.Column(db.Integer, default=0)
    is_enabled = db.Column(db.Boolean, default=True)

    # Sync tracking
    local_id = db.Column(db.Integer, nullable=True)
    sync_version = db.Column(db.Integer, default=1)

    def to_dict(self):
        return {
            'id': self.id,
            'link_rule_id': self.link_rule_id,
            'action_type': self.action_type,
            'action_config_json': self.action_config_json,
            'sort_order': self.sort_order,
            'is_enabled': self.is_enabled,
            'local_id': self.local_id,
            'sync_version': self.sync_version,
        }
