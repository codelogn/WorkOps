"""Syncing one library between several PCs.

Every item has one identity, its id on this server, and a version from one counter per user. A PC sends its own
number once and uses the server's id from then on (``sync_client_items``), so equal numbers on two PCs never meet.
Versions are kept by a session listener: whatever writes an item, sync or web page, moves its version.
"""
import hashlib
import json
import uuid
from datetime import datetime, timedelta, timezone

from sqlalchemy import event, inspect

from app import sync_adopt
from app.database import db
from app.models.app import App, AppExecutionLog, AppVersion
from app.models.app_step import AppStep, StepConnection
from app.models.app_trigger import AppTrigger
from app.models.component import ComponentInstance, ComponentType, InstanceVersion
from app.models.hotnav import HotNav, HotNavRoot
from app.models.link import Link
from app.models.notification import Notification
from app.models.settings import AppSetting
from app.models.sync_library import SyncClientItem, SyncItem, SyncLibrary
from app.models.sync_metadata import SyncMetadata
from app.models.tag import Tag

# What a PC must say it speaks. Older apps match items by their own numbers, which loses changes.
PROTOCOL = 2

# Parents before children. Settings are left out: window places, program paths and hotkeys belong to one PC.
TYPES = {
    'tag': Tag, 'component_type': ComponentType, 'component_instance': ComponentInstance, 'app': App, 'link': Link,
    'notification': Notification, 'hot_nav': HotNav, 'hot_nav_root': HotNavRoot, 'app_version': AppVersion,
    'app_execution_log': AppExecutionLog, 'app_step': AppStep, 'step_connection': StepConnection,
    'app_trigger': AppTrigger, 'instance_version': InstanceVersion, 'app_setting': AppSetting,
}
TYPE_OF = {model: name for name, model in TYPES.items()}

REFERENCES = {
    'link': {'parent_id': 'link'}, 'component_instance': {'component_type_id': 'component_type'},
    'hot_nav_root': {'hot_nav_id': 'hot_nav'}, 'app_version': {'app_id': 'app'}, 'app_trigger': {'app_id': 'app'},
    'app_setting': {'app_id': 'app'}, 'instance_version': {'component_instance_id': 'component_instance'},
    'app_execution_log': {'app_id': 'app', 'parent_execution_id': 'app_execution_log'},
    'app_step': {'app_id': 'app', 'component_type_id': 'component_type', 'component_instance_id': 'component_instance',
                 'invoked_app_id': 'app'},
    'step_connection': {'app_id': 'app', 'from_step_id': 'app_step', 'to_step_id': 'app_step'},
}
# Not a foreign key on either side. A notification without its item is better than one that opens another item.
LOOSE_REFERENCES = {'notification': {'link_id': 'link'}}

# Types without their own user: the parent has it.
OWNERS = {'hot_nav_root': (HotNavRoot.hot_nav_id, HotNav), 'instance_version': (InstanceVersion.component_instance_id, ComponentInstance)}

BOOKKEEPING = {'id', 'user_id', 'local_id', 'sync_version', 'last_synced_at'}
# Changes by just using or viewing an item. Two PCs that differ only in these have the same item.
VOLATILE = BOOKKEEPING | {
    'created_at', 'updated_at', 'last_accessed_at', 'access_count', 'is_expanded', 'is_selected', 'sort_order',
    'notes_search_text', 'whiteboard_search_text', 'spreadsheet_search_text', 'published_at', 'started_at', 'completed_at',
}
# What makes an item of one PC the same as one that is already here when they first meet.
# Links that aren't folders are left out: only an equal one is the same, otherwise both stay.
NATURAL_KEYS = {
    'tag': ['name'], 'component_type': ['name'], 'component_instance': ['name'], 'app': ['name'], 'hot_nav': ['name'],
    'hot_nav_root': ['hot_nav_id', 'path'], 'app_version': ['app_id', 'version_number'], 'app_setting': ['app_id', 'key'],
    'app_step': ['app_id', 'step_name', 'step_order'], 'step_connection': ['app_id', 'from_step_id', 'to_step_id'],
    'instance_version': ['component_instance_id', 'version_number'],
}
UNIQUE = {'tag', 'component_type', 'component_instance', 'app_setting'}  # Can't exist twice, so they always meet.
SEEDED = {'tag', 'component_type'}  # On every PC from the start. Asking about each would bury real conflicts.
FOLDER = 0  # LinkType.Folder in the desktop app.
HISTORY = 20


class SyncError(Exception):
    """Something the person can act on. The text is shown to them."""


# ─── Versions ──────────────────────────────────────────────────

def _next_version(conn, user_id):
    """The next version, or None when this user never synced. Holds the user's row until the transaction ends, so
    versions become visible in order and a pull can't step over one that is still being written."""
    table = SyncLibrary.__table__
    if conn.execute(table.update().where(table.c.user_id == user_id).values(clock=table.c.clock + 1)).rowcount == 0:
        return None
    return conn.execute(db.select(table.c.clock).where(table.c.user_id == user_id)).scalar()


def _plain(value):
    if isinstance(value, datetime):
        if value.tzinfo is not None:
            value = value.astimezone(timezone.utc).replace(tzinfo=None)
        return (value + timedelta(milliseconds=500)).replace(microsecond=0).isoformat()  # As MySQL rounds it.
    return value


def content_hash(obj, extra=None):
    """The same for equal items on any PC, whether an empty field is null, 0 or ''."""
    values = {c.name: getattr(obj, c.name) for c in obj.__table__.columns if c.name not in VOLATILE}
    values.update({k: v for k, v in (extra or {}).items() if k not in VOLATILE})
    return hashlib.sha1(json.dumps({k: _plain(v) for k, v in values.items() if v}, sort_keys=True, default=str).encode()).hexdigest()


def _record(conn, user_id, entity_type, entity_id, obj):
    """Gives an item its next version. ``obj`` is None when it was deleted."""
    version = _next_version(conn, user_id)
    if version is None:
        return
    table = SyncItem.__table__
    where = (table.c.user_id == user_id) & (table.c.entity_type == entity_type) & (table.c.entity_id == entity_id)
    row = conn.execute(db.select(table.c.extra, table.c.history).where(where)).first()
    if obj is None:
        if row is not None:  # Nobody else ever heard of it otherwise.
            conn.execute(table.update().where(where).values(version=version, deleted=True))
        return
    extra = row.extra if row else None
    if extra and entity_type == 'link' and not db.session.info.get('from_pc') and 'notes_search_text' in extra \
            and inspect(obj).attrs.notes.history.has_changes():
        kept = json.loads(extra)
        kept.pop('notes_search_text', None)  # Text of the notes as they were before the web page changed them.
        extra = json.dumps(kept)
    history = (json.loads(row.history) if row else []) + [[version, content_hash(obj, json.loads(extra) if extra else None)]]
    values = dict(version=version, deleted=False, extra=extra, history=json.dumps(history[-HISTORY:]))
    if row:
        conn.execute(table.update().where(where).values(**values))
    else:
        conn.execute(table.insert().values(user_id=user_id, entity_type=entity_type, entity_id=entity_id, **values))


def _owner(conn, entity_type, obj):
    if entity_type not in OWNERS:
        return obj.user_id
    column, parent = OWNERS[entity_type]
    owner = conn.execute(db.select(parent.__table__.c.user_id).where(parent.__table__.c.id == getattr(obj, column.key))).scalar()
    if owner is None:  # Deleted together with its parent.
        items = SyncItem.__table__
        owner = conn.execute(db.select(items.c.user_id).where(items.c.entity_type == entity_type, items.c.entity_id == obj.id)).scalar()
    return owner


@event.listens_for(db.session, 'after_flush')
def _after_flush(session, _context):
    if session.info.get('replacing'):
        return
    conn = session.connection()
    touched = [(o, False) for o in session.new] + [(o, False) for o in session.dirty if session.is_modified(o, include_collections=False)] + [(o, True) for o in session.deleted]
    for obj, gone in touched:
        entity_type = TYPE_OF.get(type(obj))
        if entity_type is None:
            continue
        owner = _owner(conn, entity_type, obj)
        if owner is not None:
            _record(conn, owner, entity_type, obj.id, None if gone else obj)


def _owned(user_id, entity_type):
    model = TYPES[entity_type]
    if entity_type not in OWNERS:
        return model.query.filter_by(user_id=user_id)
    column, parent = OWNERS[entity_type]
    return model.query.join(parent, parent.id == column).filter(parent.user_id == user_id)


def _find(user_id, entity_type, entity_id):
    return _owned(user_id, entity_type).filter(TYPES[entity_type].id == entity_id).first() if entity_id else None


# ─── The library ───────────────────────────────────────────────

def open_library(user_id, seen_version=0):
    """The user's library with every item in it versioned. Commits."""
    library = db.session.get(SyncLibrary, user_id)
    if library is not None and seen_version > library.clock:
        # This PC saw a later state than the server has, so the server went back to a backup. Its versions would
        # repeat numbers that this PC skips.
        start_over(user_id)
        library = db.session.get(SyncLibrary, user_id)
    elif library is None:
        library = SyncLibrary(user_id=user_id, library_id=str(uuid.uuid4()), clock=0)
        db.session.add(library)
        db.session.flush()
        sync_adopt.tidy(user_id, TYPES, REFERENCES, _owned, content_hash)
    _catch_up(user_id)
    db.session.commit()
    return library


def start_over(user_id):
    """Everything was replaced: every PC compares its items with the new ones as if they met for the first time.
    Nobody deletes anything because of it. Doesn't commit."""
    SyncItem.query.filter_by(user_id=user_id).delete(synchronize_session=False)
    SyncClientItem.query.filter_by(user_id=user_id).delete(synchronize_session=False)
    library = db.session.get(SyncLibrary, user_id)
    if library is not None:
        library.library_id = str(uuid.uuid4())
        db.session.flush()


def _catch_up(user_id):
    """Versions what no listener saw: data from before this table, and rows changed by bulk statements."""
    conn = db.session.connection()
    for entity_type, model in TYPES.items():
        present = {i for (i,) in _owned(user_id, entity_type).with_entities(model.id)}
        known = {i for (i,) in db.session.query(SyncItem.entity_id).filter_by(user_id=user_id, entity_type=entity_type, deleted=False)}
        for entity_id in sorted(known - present):
            _record(conn, user_id, entity_type, entity_id, None)
        missing = present - known
        if missing:
            for obj in _owned(user_id, entity_type).order_by(model.id):
                if obj.id in missing:
                    _record(conn, user_id, entity_type, obj.id, obj)


# ─── Pull ──────────────────────────────────────────────────────

def pull(user_id, since):
    """Everything newer than the versions in ``since`` (per type)."""
    # Read first: what is written meanwhile gets a higher version and comes with the next pull.
    clock = db.session.query(SyncLibrary.clock).filter_by(user_id=user_id).scalar()
    changes = {}
    for entity_type, model in TYPES.items():
        items = SyncItem.query.filter(SyncItem.user_id == user_id, SyncItem.entity_type == entity_type,
                                      SyncItem.version > int(since.get(entity_type) or 0)).order_by(SyncItem.version).all()
        ids = [i.entity_id for i in items if not i.deleted]
        entities = {}
        for start in range(0, len(ids), 500):
            entities.update({e.id: e for e in model.query.filter(model.id.in_(ids[start:start + 500]))})
        rows = []
        for item in items:
            entity = None if item.deleted else entities.get(item.entity_id)
            if entity is None and not item.deleted:
                continue  # Deleted this very moment; its new version comes next time.
            rows.append({'server_id': item.entity_id, 'local_id': item.entity_id, 'action': 'delete' if item.deleted else 'update',
                         'sync_version': item.version, 'data': None if entity is None else payload(entity, item)})
        changes[entity_type] = rows
    return {'changes': changes, 'current_versions': {t: clock for t in TYPES}}


def payload(entity, item):
    """An item as the desktop app reads it. References are ids on this server; each PC turns them into its own."""
    data = {}
    for column in entity.__table__.columns:
        if column.name in BOOKKEEPING:
            continue
        value = getattr(entity, column.name)
        data[column.name] = value.isoformat() if isinstance(value, datetime) else value
    if item is not None and item.extra:
        data.update(json.loads(item.extra))
    return data


# ─── Push ──────────────────────────────────────────────────────

def push(user_id, client_id, change, apply_data):
    """Stores one change of a PC. The caller commits, or rolls back when this raises."""
    entity_type, action, local_id = change.get('entity_type'), change.get('action'), change.get('local_id')
    if entity_type not in TYPES or action not in ('create', 'update', 'delete') or not isinstance(local_id, int):
        raise SyncError('This kind of change is unknown here.')
    db.session.query(SyncLibrary).filter_by(user_id=user_id).with_for_update().one()  # One writer at a time.

    entity_id = change.get('server_id') or 0
    if not entity_id:
        entity_id = _mapped(user_id, client_id, entity_type, local_id)
        if entity_id and action == 'create' and _item(user_id, entity_type, entity_id, deleted=True):
            entity_id = 0  # Deleted by another PC, and this one decided to keep it.
    entity = _find(user_id, entity_type, entity_id)
    item = _item(user_id, entity_type, entity_id) if entity_id else None
    expected = change.get('client_sync_version') or 0
    stale = entity_id and (item is None or item.version != expected)
    history = json.loads(item.history) if item else []
    before = next((h for v, h in reversed(history) if v <= expected), None)

    def answer(status, version, server_id=None):
        return {'entity_type': entity_type, 'local_id': local_id, 'server_id': server_id or entity_id,
                'status': status, 'server_sync_version': version}

    def conflict():
        return {**answer('conflict', item.version if item else 0), 'conflict_action': 'delete' if entity is None else 'update',
                'conflict_data': None if entity is None else payload(entity, item)}

    if action == 'delete':
        if entity is None:
            return answer('applied', item.version if item else 0)
        if stale and before != history[-1][1]:
            return conflict()
        db.session.delete(entity)
        db.session.flush()
        return answer('applied', _item(user_id, entity_type, entity_id).version)

    data = _own_references(user_id, client_id, entity_type, change)
    extra = _extra(TYPES[entity_type], data)
    incoming = TYPES[entity_type]()  # Never added to the session: only to compare it as this server would store it.
    apply_data(incoming, data, exclude=BOOKKEEPING)
    if hasattr(incoming, 'user_id'):
        incoming.user_id = user_id
    new_hash = content_hash(incoming, extra)

    if entity_id:
        if stale:
            if entity is not None and new_hash == history[-1][1]:
                return answer('applied', item.version)
            if before is not None and new_hash == before:
                # This PC only opened or viewed the item. The next pull brings what really changed.
                return answer('applied', expected)
            return conflict()
        if entity is None:
            return conflict()
    else:
        entity, known_newest = _meet(user_id, client_id, entity_type, incoming, extra, new_hash, local_id, change.get('first_sync'))
        if entity is not None:
            entity_id = entity.id
            item = _item(user_id, entity_type, entity_id)
            _map(user_id, client_id, entity_type, local_id, entity_id)
            if json.loads(item.history)[-1][1] == new_hash or (entity_type in SEEDED and not known_newest):
                return answer('applied', item.version)
            here = json.loads(item.extra) if item.extra else {}
            if change.get('first_sync') and _only_gaps(entity, here, incoming, extra):
                filled = {**extra, **{k: v for k, v in here.items() if v}}
                if filled != here:
                    _record(db.session.connection(), user_id, entity_type, entity_id, entity)
                    _keep_extra(_item(user_id, entity_type, entity_id), filled, content_hash(entity, filled))
                return answer('applied', 0)  # The next pull brings the PC what it lacked.
            if not known_newest:
                return conflict()

    if entity is None:
        entity = TYPES[entity_type]()
        if hasattr(entity, 'user_id'):
            entity.user_id = user_id
        db.session.add(entity)
    apply_data(entity, data, exclude=BOOKKEEPING)
    db.session.info['from_pc'] = True
    try:
        db.session.flush()
    finally:
        db.session.info.pop('from_pc', None)
    entity_id = entity.id
    known_version = item.version if item else 0
    item = _item(user_id, entity_type, entity_id)
    if item.version == known_version and json.loads(item.history)[-1][1] != new_hash:
        # Only a field changed that has no column here, so nothing was written that the listener could see.
        _record(db.session.connection(), user_id, entity_type, entity_id, entity)
        item = _item(user_id, entity_type, entity_id)
    _keep_extra(item, extra, new_hash)
    _map(user_id, client_id, entity_type, local_id, entity_id)
    return answer('applied', item.version, entity_id)


def _extra(model, data):
    columns = {c.name for c in model.__table__.columns}
    return {k: v for k, v in data.items() if k not in columns and k not in BOOKKEEPING}


def _keep_extra(item, extra, new_hash):
    item.extra = json.dumps(extra) if extra else None
    history = json.loads(item.history)
    history[-1][1] = new_hash
    item.history = json.dumps(history)


def _only_gaps(entity, extra, incoming, incoming_extra):
    """Whether two items differ only in fields that one of them lacks because this server had no place for them before
    this protocol, such as a priority. An older app lost these on every PC but the one that wrote them."""
    if content_hash(entity) != content_hash(incoming):
        return False
    return all(not extra.get(k) or not v or extra[k] == v for k, v in incoming_extra.items() if k not in VOLATILE)


def _item(user_id, entity_type, entity_id, **where):
    # The listener writes these rows past the session, so what the session remembers may be old.
    return SyncItem.query.filter_by(user_id=user_id, entity_type=entity_type, entity_id=entity_id, **where).populate_existing().first()


def _mapped(user_id, client_id, entity_type, local_id):
    row = db.session.get(SyncClientItem, (user_id, client_id, entity_type, local_id))
    return row.entity_id if row else 0


def _map(user_id, client_id, entity_type, local_id, entity_id):
    db.session.merge(SyncClientItem(user_id=user_id, client_id=client_id, entity_type=entity_type, local_id=local_id, entity_id=entity_id))


def _own_references(user_id, client_id, entity_type, change):
    """The change's data with this server's ids in place of the PC's numbers."""
    data = dict(change.get('data') or {})
    known = change.get('references') or {}
    columns = TYPES[entity_type].__table__.columns
    for fields, required in ((REFERENCES, True), (LOOSE_REFERENCES, False)):
        for field, target in fields.get(entity_type, {}).items():
            number = data.get(field)
            if not number:
                data[field] = None
                continue
            target_id = known.get(field) or _mapped(user_id, client_id, target, number)
            if target_id and _find(user_id, target, target_id) is None:
                target_id = 0
                if columns[field].nullable:
                    required = False  # The folder was deleted meanwhile: the item stays, at the top.
            elif not target_id and required:
                raise SyncError(f'Sync parent {target} before child {entity_type}.')
            if not target_id and required:
                raise SyncError(f'The {target} that this {entity_type} belongs to was deleted.')
            data[field] = target_id or None
    return data


def _meet(user_id, client_id, entity_type, incoming, extra, new_hash, local_id, first_sync):
    """The item here that a PC's item without a known id stands for, and whether the PC's version is surely newer."""
    if not first_sync and entity_type not in UNIQUE:
        return None, False
    model = TYPES[entity_type]
    taken = db.session.query(SyncClientItem.entity_id).filter_by(user_id=user_id, client_id=client_id, entity_type=entity_type)
    free = _owned(user_id, entity_type).filter(~model.id.in_(taken))

    if first_sync:
        # An app from before this protocol: the server noted which PC wrote an item last, and that PC's number for it.
        # When nobody wrote it since, the PC's version is the same or newer.
        for note in SyncMetadata.query.filter_by(user_id=user_id, entity_type=entity_type, client_id=client_id, local_id=local_id):
            entity = free.filter(model.id == note.entity_id).first()
            if entity is not None:
                notes = SyncMetadata.query.filter_by(user_id=user_id, entity_type=entity_type, entity_id=note.entity_id).all()
                last = max(notes, key=lambda n: (max(filter(None, (n.changed_at, n.synced_at)), default=datetime.min), n.id))
                return entity, last.id == note.id

    if entity_type == 'link':
        same = free.filter(Link.name == incoming.name, Link.type == incoming.type, Link.parent_id.is_(None) if incoming.parent_id is None
                           else Link.parent_id == incoming.parent_id).order_by(Link.id).all()
        same = [e for e in same if e.name == incoming.name]  # MySQL ignores capitals.
        if incoming.type == FOLDER and same:
            return same[0], False
    elif entity_type in NATURAL_KEYS:
        keys = NATURAL_KEYS[entity_type]
        same = _owned(user_id, entity_type) if entity_type in UNIQUE else free
        same = same.filter(*[getattr(model, k) == getattr(incoming, k) for k in keys]).order_by(model.id).all()
        if same and entity_type in UNIQUE and db.session.query(taken.filter(SyncClientItem.entity_id == same[0].id).exists()).scalar():
            raise SyncError(f'Another {entity_type} has the same name apart from capital letters. Rename one.')
        if same:
            return same[0], False
    else:
        same = free.order_by(model.id).all()
    items = [(e, _item(user_id, entity_type, e.id)) for e in same]
    items = [(e, i) for e, i in items if i is not None]
    equal = next((e for e, i in items if json.loads(i.history)[-1][1] == new_hash), None)
    if equal is None and first_sync:
        equal = next((e for e, i in items if _only_gaps(e, json.loads(i.extra) if i.extra else {}, incoming, extra)), None)
    return equal, False


# ─── Conflicts ─────────────────────────────────────────────────

def resolve(user_id, entity_type, entity_id, expected, resolution, merged, apply_data):
    """Checks that the person decided about the newest version. ``keepclient`` changes nothing here: the PC sends its
    version next. Returns what is here now. The caller commits."""
    if entity_type not in TYPES or resolution not in ('keepserver', 'keepclient', 'merge'):
        raise SyncError('This choice is unknown here.')
    db.session.query(SyncLibrary).filter_by(user_id=user_id).with_for_update().one()
    item, entity = _item(user_id, entity_type, entity_id), _find(user_id, entity_type, entity_id)
    if (item.version if item else 0) != expected:
        raise SyncError('The item changed again on the server. Sync, then look at the newest version before you choose.')
    if resolution == 'merge':
        if entity is None:
            raise SyncError('The item was deleted, so there is nothing to merge with.')
        merged = {k: v for k, v in (merged or {}).items() if k not in REFERENCES.get(entity_type, {})}
        apply_data(entity, merged, exclude=BOOKKEEPING)
        db.session.flush()
        item = _item(user_id, entity_type, entity_id)
    return {'sync_version': item.version if item else 0, 'action': 'delete' if entity is None else 'update',
            'data': None if entity is None else payload(entity, item)}


def record_upload(user_id, client_id, ids, entities):
    """After one PC replaced everything: versions the new items and tells that PC which is which.
    ``ids`` is {type: {local id: server id}} and ``entities`` what the PC sent. Doesn't commit."""
    if db.session.get(SyncLibrary, user_id) is None:
        db.session.add(SyncLibrary(user_id=user_id, library_id='', clock=0))
        db.session.flush()
    start_over(user_id)
    _catch_up(user_id)
    items = {(i.entity_type, i.entity_id): i for i in SyncItem.query.filter_by(user_id=user_id).populate_existing()}
    result = {}
    for entity_type, model in TYPES.items():
        sent = {data.get('id'): data for data in entities.get(entity_type, [])}
        for local_id, entity_id in ids.get(entity_type, {}).items():
            item = items[(entity_type, entity_id)]
            extra = _extra(model, sent.get(local_id, {}))
            if extra:
                _keep_extra(item, extra, content_hash(db.session.get(model, entity_id), extra))
            db.session.add(SyncClientItem(user_id=user_id, client_id=client_id, entity_type=entity_type, local_id=local_id, entity_id=entity_id))
            result.setdefault(entity_type, {})[str(local_id)] = [entity_id, item.version]
    return {'library': db.session.get(SyncLibrary, user_id).library_id, 'ids': result,
            'version': db.session.query(SyncLibrary.clock).filter_by(user_id=user_id).scalar()}
