"""Once per user, when the first PC syncs after the update to protocol 2: tidies what the older server stored.

It kept two kinds of leftovers. An item that a PC uploaded with everything else and then sent again was stored twice.
And a folder, app or step that an item belongs to was stored as the number it had on the PC. The older server also
noted who wrote what (``sync_metadata``), and only what those notes prove is changed here.
"""
from collections import Counter, defaultdict

from app.database import db
from app.models.sync_metadata import SyncMetadata

# Two equal ones are two events, not one item stored twice.
EVENTS = {'notification', 'app_execution_log'}


def tidy(user_id, types, references, owned, content_hash):
    """Doesn't commit. Must run before the items get their versions, so no PC hears of what goes away here."""
    notes = defaultdict(list)  # By item, oldest first.
    for note in SyncMetadata.query.filter_by(user_id=user_id).order_by(SyncMetadata.sync_version, SyncMetadata.id):
        if note.entity_type in types:
            notes[note.entity_type, note.entity_id].append(note)
    if not notes:
        return
    numbers = _numbers(user_id, types, references, owned, notes)
    _drop_second_copies(user_id, types, owned, notes)
    _use_own_ids(user_id, types, owned, numbers, notes)
    db.session.expire_all()
    _link_equal_items(user_id, types, owned, notes, content_hash)
    db.session.expire_all()


def _numbers(user_id, types, references, owned, notes):
    """References that hold a PC's number: (type, id, field, the type it points to, PC, number)."""
    found = []
    for entity_type, fields in references.items():
        for entity in owned(user_id, entity_type):
            last = (notes.get((entity_type, entity.id)) or [None])[-1]
            # Version 1 came with everything else, and there the references were right.
            if last is None or last.local_id is None or last.sync_version <= 1:
                continue
            found += [(entity_type, entity.id, field, target, last.client_id, getattr(entity, field))
                      for field, target in fields.items() if getattr(entity, field)]
    return found


def _drop_second_copies(user_id, types, owned, notes):
    """One item of one PC that is here more than once: the one written last stays, or none if that was a deletion."""
    copies = defaultdict(set)
    for (entity_type, entity_id), written in notes.items():
        for note in written:
            if note.local_id is not None:
                copies[entity_type, note.client_id, note.local_id].add(entity_id)
    for entity_type in reversed(list(types)):  # Children first, so a folder or app takes over only what is left.
        present = {i for (i,) in owned(user_id, entity_type).with_entities(types[entity_type].id)}
        for (of_type, client_id, local_id), ids in copies.items():
            if of_type != entity_type or len(ids) < 2:
                continue
            newest = max(ids, key=lambda i: (notes[entity_type, i][-1].sync_version, notes[entity_type, i][-1].id))
            kept = None if notes[entity_type, newest][-1].action == 'delete' else newest
            if kept is not None and kept not in present:
                continue
            for entity_id in ids - {newest}:
                last = notes[entity_type, entity_id][-1]
                if entity_id in present and (last.client_id, last.local_id) == (client_id, local_id):  # Nobody else wrote it.
                    _replace(types[entity_type].__table__, entity_id, kept)
                    present.discard(entity_id)
                    del notes[entity_type, entity_id]


def _use_own_ids(user_id, types, owned, numbers, notes):
    """The number is that PC's name for the folder, app or step. Its own note tells which item that is."""
    ids = {}
    for (entity_type, entity_id), written in notes.items():
        if written[-1].action != 'delete':
            ids.update({(entity_type, n.client_id, n.local_id): entity_id for n in written if n.local_id is not None})
    present = {t: {i for (i,) in owned(user_id, t).with_entities(model.id)} for t, model in types.items()}
    for entity_type, entity_id, field, target, client_id, number in numbers:
        here = ids.get((target, client_id, number))
        if here in present[target]:
            table = types[entity_type].__table__
            db.session.execute(table.update().where(table.c.id == entity_id).values({field: here}))

    # Numbers of several PCs can also have made a loop, or point to another person's item. Those move to the top.
    links = types['link'].__table__
    parents = dict(owned(user_id, 'link').with_entities(links.c.id, links.c.parent_id).order_by(links.c.id).all())
    for link_id in parents:
        seen, at = {link_id}, parents[link_id]
        while at in parents and at not in seen:
            seen.add(at)
            at = parents[at]
        if parents[link_id] is not None and (parents[link_id] not in parents or at == link_id):
            parents[link_id] = None
            db.session.execute(links.update().where(links.c.id == link_id).values(parent_id=None))


def _link_equal_items(user_id, types, owned, notes, content_hash):
    """The same item sent by several PCs, such as the folders that every library starts with. As many stay as the PC
    with the most of them has, so two equal items of one PC remain two."""
    for entity_type, model in types.items():
        if entity_type in EVENTS:
            continue
        done = set()
        while True:  # Folders before what is in them.
            left = {e.id: e for e in owned(user_id, entity_type).order_by(model.id).populate_existing() if e.id not in done}
            if not left:
                break
            groups = defaultdict(list)
            for entity in [e for e in left.values() if getattr(e, 'parent_id', None) not in left]:
                done.add(entity.id)
                writer = (notes.get((entity_type, entity.id)) or [None])[-1]
                if writer is not None and writer.local_id is not None:
                    groups[content_hash(entity)].append((entity.id, writer.client_id))
            for equal in groups.values():
                stay = max(Counter(client_id for _, client_id in equal).values())
                for entity_id, _ in equal[stay:]:
                    _replace(model.__table__, entity_id, equal[0][0])
                    SyncMetadata.query.filter_by(user_id=user_id, entity_type=entity_type, entity_id=entity_id)\
                        .update({'entity_id': equal[0][0]}, synchronize_session=False)


def _replace(table, gone, kept):
    """Deletes a row. What belonged to it belongs to ``kept`` then, or with None to nothing."""
    for other in db.metadata.tables.values():
        for key in other.foreign_keys:
            if key.column.table is not table:
                continue
            column = key.parent
            if kept is None:
                if column.nullable:
                    db.session.execute(other.update().where(column == gone).values({column.name: None}))
                elif 'id' in other.c:
                    for (child,) in db.session.execute(db.select(other.c.id).where(column == gone)).all():
                        _replace(other, child, None)
                else:
                    db.session.execute(other.delete().where(column == gone))
            elif column.primary_key:  # The tags of an item: each only once.
                rest = [c for c in other.primary_key.columns if c is not column]
                for row in db.session.execute(db.select(*rest).where(column == gone)).all():
                    same = db.and_(*[c == v for c, v in zip(rest, row)])
                    if db.session.execute(db.select(rest[0]).where(column == kept, same)).first() is None:
                        db.session.execute(other.update().where(column == gone, same).values({column.name: kept}))
                db.session.execute(other.delete().where(column == gone))
            else:
                db.session.execute(other.update().where(column == gone).values({column.name: kept}))
    if table.name == 'links':
        # Not a foreign key, but a notification without its item is better than one that opens another.
        notifications = db.metadata.tables['notifications']
        db.session.execute(notifications.update().where(notifications.c.link_id == gone).values(link_id=kept))
    db.session.execute(table.delete().where(table.c.id == gone))
