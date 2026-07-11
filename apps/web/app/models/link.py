"""Link model - mirrors WinWork.Models.Link with user_id scoping."""
from datetime import datetime, timezone
from app.database import db


class Link(db.Model):
    __tablename__ = 'links'
    
    id = db.Column(db.Integer, primary_key=True, autoincrement=True)
    user_id = db.Column(db.Integer, db.ForeignKey('users.id'), nullable=False, index=True)
    
    # Core fields
    name = db.Column(db.String(255), nullable=False)
    url = db.Column(db.String(2048), nullable=True)
    type = db.Column(db.Integer, nullable=False, default=0)  # LinkType enum
    command = db.Column(db.String(2000), nullable=True)
    terminal_type = db.Column(db.String(100), nullable=True)
    cron_schedule = db.Column(db.String(100), nullable=True)
    enable_cron_schedule = db.Column(db.Boolean, default=False)
    description = db.Column(db.String(1000), nullable=True)
    notes = db.Column(db.Text, nullable=True)
    icon_path = db.Column(db.String(500), nullable=True)
    
    # Hierarchy
    parent_id = db.Column(db.Integer, db.ForeignKey('links.id'), nullable=True, index=True)
    sort_order = db.Column(db.Integer, default=0)
    
    # Tracking
    created_at = db.Column(db.DateTime, default=lambda: datetime.now(timezone.utc))
    updated_at = db.Column(db.DateTime, default=lambda: datetime.now(timezone.utc),
                           onupdate=lambda: datetime.now(timezone.utc))
    last_accessed_at = db.Column(db.DateTime, nullable=True)
    access_count = db.Column(db.Integer, default=0)
    
    # UI state
    is_expanded = db.Column(db.Boolean, default=False)
    is_selected = db.Column(db.Boolean, default=False)
    is_favorite = db.Column(db.Boolean, default=False)
    is_hotclick = db.Column(db.Boolean, default=False)
    is_win_start_enabled = db.Column(db.Boolean, default=False)
    
    # Time/Reminder fields
    start_at = db.Column(db.DateTime, nullable=True)
    previous_start_at = db.Column(db.DateTime, nullable=True)
    recurrence_kind = db.Column(db.Integer, nullable=True)
    recurrence_rule_json = db.Column(db.Text, nullable=True)
    notify_before_minutes = db.Column(db.Integer, nullable=True)
    snoozed_until = db.Column(db.DateTime, nullable=True)
    enable_reminder = db.Column(db.Boolean, default=False)
    minutes_interval = db.Column(db.Integer, nullable=True)
    notification_type = db.Column(db.Integer, default=0)
    
    # Status & Tray
    status = db.Column(db.String(100), nullable=True)
    tray_menu_placement = db.Column(db.String(50), default='')
    menu_placement = db.Column(db.String(200), default='')
    
    # Slideshow configuration (JSON)
    slideshow_config_json = db.Column(db.Text, nullable=True)
    
    # Folder Path — open-with targets (CSV: Explorer,PowerShell,...)
    folder_open_targets = db.Column(db.Text, nullable=True)

    # Sticky Note configuration
    sticky_note_color = db.Column(db.String(20), nullable=True)
    sticky_note_font_color = db.Column(db.String(20), nullable=True)
    sticky_note_font_family = db.Column(db.String(100), nullable=True)
    sticky_note_font_size = db.Column(db.Float, nullable=True)
    sticky_note_pinned = db.Column(db.Boolean, default=False)
    
    # Event Automation configuration (JSON)
    event_automation_config_json = db.Column(db.Text, nullable=True)
    
    # Web Service configuration (JSON)
    web_service_config_json = db.Column(db.Text, nullable=True)

    # Terminals configuration (JSON)
    terminals_config_json = db.Column(db.Text, nullable=True)

    # Server configuration (JSON)
    server_config_json = db.Column(db.Text, nullable=True)

    # Whiteboard configuration (JSON) + denormalized search text
    whiteboard_config_json = db.Column(db.Text, nullable=True)
    whiteboard_search_text = db.Column(db.Text, nullable=True)

    # Spreadsheet configuration (JSON) + denormalized search text
    spreadsheet_config_json = db.Column(db.Text, nullable=True)
    spreadsheet_search_text = db.Column(db.Text, nullable=True)

    # Sync tracking
    local_id = db.Column(db.Integer, nullable=True)  # Original SQLite ID for sync mapping
    sync_version = db.Column(db.Integer, default=1)
    last_synced_at = db.Column(db.DateTime, nullable=True)
    
    # Relationships
    children = db.relationship('Link', backref=db.backref('parent', remote_side=[id]),
                               lazy='dynamic', cascade='all, delete-orphan')
    link_tags = db.relationship('LinkTag', backref='link', lazy='joined', cascade='all, delete-orphan')
    
    __table_args__ = (
        db.Index('ix_links_parent_sort', 'parent_id', 'sort_order'),
        db.Index('ix_links_user_parent', 'user_id', 'parent_id'),
    )
    
    def to_dict(self, include_children=False, include_tags=True):
        result = {
            'id': self.id,
            'name': self.name,
            'url': self.url,
            'type': self.type,
            'command': self.command,
            'terminal_type': self.terminal_type,
            'cron_schedule': self.cron_schedule,
            'enable_cron_schedule': self.enable_cron_schedule,
            'description': self.description,
            'notes': self.notes,
            'icon_path': self.icon_path,
            'parent_id': self.parent_id,
            'sort_order': self.sort_order,
            'created_at': self.created_at.isoformat() if self.created_at else None,
            'updated_at': self.updated_at.isoformat() if self.updated_at else None,
            'last_accessed_at': self.last_accessed_at.isoformat() if self.last_accessed_at else None,
            'access_count': self.access_count,
            'is_expanded': self.is_expanded,
            'is_selected': self.is_selected,
            'is_favorite': self.is_favorite,
            'is_hotclick': self.is_hotclick,
            'is_win_start_enabled': self.is_win_start_enabled,
            'start_at': self.start_at.isoformat() if self.start_at else None,
            'previous_start_at': self.previous_start_at.isoformat() if self.previous_start_at else None,
            'recurrence_kind': self.recurrence_kind,
            'recurrence_rule_json': self.recurrence_rule_json,
            'notify_before_minutes': self.notify_before_minutes,
            'snoozed_until': self.snoozed_until.isoformat() if self.snoozed_until else None,
            'enable_reminder': self.enable_reminder,
            'minutes_interval': self.minutes_interval,
            'notification_type': self.notification_type,
            'status': self.status,
            'tray_menu_placement': self.tray_menu_placement,
            'menu_placement': self.menu_placement,
            'slideshow_config_json': self.slideshow_config_json,
            'folder_open_targets': self.folder_open_targets,
            'sticky_note_color': self.sticky_note_color,
            'sticky_note_font_color': self.sticky_note_font_color,
            'sticky_note_font_family': self.sticky_note_font_family,
            'sticky_note_font_size': self.sticky_note_font_size,
            'sticky_note_pinned': self.sticky_note_pinned,
            'event_automation_config_json': self.event_automation_config_json,
            'web_service_config_json': self.web_service_config_json,
            'terminals_config_json': self.terminals_config_json,
            'server_config_json': self.server_config_json,
            'whiteboard_config_json': self.whiteboard_config_json,
            'whiteboard_search_text': self.whiteboard_search_text,
            'spreadsheet_config_json': self.spreadsheet_config_json,
            'spreadsheet_search_text': self.spreadsheet_search_text,
            'local_id': self.local_id,
            'sync_version': self.sync_version,
        }
        if include_tags and self.link_tags:
            result['tags'] = [lt.tag.to_dict() for lt in self.link_tags if lt.tag]
        else:
            result['tags'] = []
        if include_children:
            result['children'] = [c.to_dict(include_children=True) for c in 
                                  self.children.order_by(Link.sort_order).all()]
        return result
