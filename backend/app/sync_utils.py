"""Shared sync tracking utility — creates SyncMetadata records when entities
are created, updated or deleted through the regular web-app CRUD routes so
that desktop clients can discover the changes via ``POST /api/sync/pull``.

Usage in any route file::

    from app.sync_utils import track_sync_change

    # After db.session.flush() or db.session.commit():
    track_sync_change(user_id, 'link', link.id, 'create')
"""
from datetime import datetime, timezone
from app.database import db
from app.models.sync_metadata import SyncMetadata


def track_sync_change(user_id: int, entity_type: str, entity_id: int,
                      action: str, client_id: str = 'web') -> None:
    """Record a sync metadata entry so desktop clients pick up the change.

    Parameters
    ----------
    user_id : int
        Owning user.
    entity_type : str
        Snake-case entity name (``link``, ``tag``, ``app``, …).
    entity_id : int
        Server-side primary key of the entity.
    action : str
        One of ``create``, ``update``, ``delete``.
    client_id : str
        Identifier showing *who* made the change.  Defaults to ``'web'``
        so desktop clients (whose client_id is different) will see it.
    """
    try:
        # Get next sync_version for this user + entity_type
        max_version = db.session.query(
            db.func.max(SyncMetadata.sync_version)
        ).filter_by(user_id=user_id, entity_type=entity_type).scalar() or 0

        meta = SyncMetadata(
            user_id=user_id,
            entity_type=entity_type,
            entity_id=entity_id,
            client_id=client_id,
            action=action,
            sync_version=max_version + 1,
            changed_at=datetime.now(timezone.utc),
        )
        db.session.add(meta)
        # Don't commit — let the caller's commit cover it.
    except Exception:
        # Never break the CRUD operation because of sync bookkeeping.
        pass
