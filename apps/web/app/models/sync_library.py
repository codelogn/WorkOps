"""What the server knows about a user's library for syncing with several PCs.

New tables only, without changes to existing ones, so ``create_all`` is the whole upgrade. They have no foreign
keys: they describe items that may be gone, and must never keep a user or an item from being deleted.
"""
from app.database import db

LONG_TEXT = db.Text(2 ** 32 - 1)  # LONGTEXT on MySQL


class SyncLibrary(db.Model):
    """One row per user. ``library_id`` changes whenever everything is replaced, so no PC keeps using old ids."""
    __tablename__ = 'sync_libraries'

    user_id = db.Column(db.Integer, primary_key=True, autoincrement=False)
    library_id = db.Column(db.String(36), nullable=False)
    clock = db.Column(db.BigInteger, nullable=False, default=0)


class SyncItem(db.Model):
    """The version of each item. It stays after a deletion, which is how the other PCs hear of that."""
    __tablename__ = 'sync_items'

    user_id = db.Column(db.Integer, primary_key=True, autoincrement=False)
    entity_type = db.Column(db.String(50), primary_key=True)
    entity_id = db.Column(db.Integer, primary_key=True, autoincrement=False)
    version = db.Column(db.BigInteger, nullable=False)
    deleted = db.Column(db.Boolean, nullable=False, default=False)
    extra = db.Column(LONG_TEXT, nullable=True)  # JSON of fields the desktop app has and this server has no column for
    history = db.Column(db.Text, nullable=False, default='[]')  # JSON [[version, content hash], ...], newest last

    __table_args__ = (db.Index('ix_sync_items_version', 'user_id', 'entity_type', 'version'),)


class SyncClientItem(db.Model):
    """Which item on the server a PC's own number stands for. Every PC numbers its items itself."""
    __tablename__ = 'sync_client_items'

    user_id = db.Column(db.Integer, primary_key=True, autoincrement=False)
    client_id = db.Column(db.String(100), primary_key=True)
    entity_type = db.Column(db.String(50), primary_key=True)
    local_id = db.Column(db.Integer, primary_key=True, autoincrement=False)
    entity_id = db.Column(db.Integer, nullable=False)

    __table_args__ = (db.Index('ix_sync_client_items_entity', 'user_id', 'client_id', 'entity_type', 'entity_id'),)
