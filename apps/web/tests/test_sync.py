"""The server's side of syncing, over HTTP. Run in apps/web: python -m unittest discover -s tests

Two real desktop libraries against this server are in tests/WinWork.Core.Tests/Remote/RemoteServerTests.cs.
"""
import os
import tempfile
import unittest

_folder = tempfile.TemporaryDirectory()
os.environ['DATABASE_URL'] = 'sqlite:///' + os.path.join(_folder.name, 'import.db')
os.environ['ADMIN_PASSWORD'] = 'test-password'

from app import create_app  # noqa: E402
from app.config import Config  # noqa: E402
from app.database import db  # noqa: E402
from app.models.app import App  # noqa: E402
from app.models.app_step import AppStep  # noqa: E402
from app.models.link import Link  # noqa: E402
from app.models.sync_library import SyncItem, SyncLibrary  # noqa: E402
from app.models.sync_metadata import SyncMetadata  # noqa: E402
from app.models.tag import LinkTag, Tag  # noqa: E402

V2 = {'protocol': 2}


class SyncTests(unittest.TestCase):
    def setUp(self):
        folder = tempfile.TemporaryDirectory()
        self.addCleanup(folder.cleanup)

        class TestConfig(Config):
            SQLALCHEMY_DATABASE_URI = 'sqlite:///' + os.path.join(folder.name, 'test.db')

        self.app = create_app(TestConfig)
        self.http = self.app.test_client()
        login = self.http.post('/api/auth/login', json={'username': 'admin', 'password': 'test-password'}).get_json()
        self.headers = {'Authorization': 'Bearer ' + login['access_token']}
        context = self.app.app_context()
        context.push()
        self.addCleanup(context.pop)
        self.addCleanup(db.engine.dispose)
        self.addCleanup(db.session.remove)

    def post(self, path, body, status=200):
        db.session.remove()
        answer = self.http.post('/api/' + path, json=body, headers=self.headers)
        self.assertEqual(status, answer.status_code, answer.get_data(as_text=True))
        return answer.get_json()

    def lock(self, pc='one', **more):
        return self.post('sync/lock', {**V2, 'client_id': pc, 'ttl_seconds': 60, **more})

    def unlock(self, pc='one'):
        self.http.delete('/api/sync/lock?client_id=' + pc, headers=self.headers)

    def push(self, *changes, pc='one', first_sync=False, seen_version=0):
        """Changes as (action, local id, server id, version, data). Returns the results."""
        library = self.lock(pc, seen_version=seen_version)['library']
        body = [dict(entity_type='link', action=a, local_id=n, server_id=s, client_sync_version=v, data=d, first_sync=first_sync)
                for a, n, s, v, d in changes]
        try:
            return self.post('sync/push', {**V2, 'client_id': pc, 'library': library, 'changes': body})['results']
        finally:
            self.unlock(pc)

    def pull(self, pc='one', since=0):
        library = self.lock(pc)['library']
        self.unlock(pc)
        return self.post('sync/pull', {**V2, 'client_id': pc, 'library': library, 'last_sync_versions': {'link': since}})['changes']['link']

    def names(self):
        db.session.remove()
        return sorted(link.name for link in Link.query)

    def test_app_from_before_the_update_is_refused_and_changes_nothing(self):
        self.push(('create', 1, 0, 0, {'name': 'a', 'type': 1}))
        change = {'entity_type': 'link', 'action': 'update', 'local_id': 1, 'server_id': 1, 'data': {'name': 'x'}}
        for path, body in {'lock': {}, 'push': {'changes': [change]}, 'pull': {'last_sync_versions': {}},
                           'full-import': {'entities': {'link': [{'id': 1, 'name': 'x'}]}}}.items():
            with self.subTest(path):
                answer = self.post('sync/' + path, {'client_id': 'old', **body}, 426)
                self.assertIn('Update WorkOps on this PC too', answer['error'])
        self.assertEqual(['a'], self.names())

    def test_two_pcs_with_the_same_number_get_two_items(self):
        one = self.push(('create', 7, 0, 0, {'name': 'one', 'type': 1}))[0]
        two = self.push(('create', 7, 0, 0, {'name': 'two', 'type': 1}), pc='two')[0]
        self.assertNotEqual(one['server_id'], two['server_id'])
        self.assertEqual(['one', 'two'], self.names())

    def test_change_of_an_older_version_is_a_conflict_and_changes_nothing(self):
        first = self.push(('create', 1, 0, 0, {'name': 'a', 'type': 1}))[0]
        self.push(('update', 1, first['server_id'], first['server_sync_version'], {'name': 'b', 'type': 1}))
        late = self.push(('update', 9, first['server_id'], first['server_sync_version'], {'name': 'c', 'type': 1}), pc='two')[0]
        self.assertEqual(('conflict', 'b'), (late['status'], late['conflict_data']['name']))
        late = self.push(('delete', 9, first['server_id'], first['server_sync_version'], None), pc='two')[0]
        self.assertEqual('conflict', late['status'])
        self.assertEqual(['b'], self.names())

    def test_change_on_the_web_page_reaches_the_pcs(self):
        first = self.push(('create', 1, 0, 0, {'name': 'a', 'type': 1}))[0]
        answer = self.http.put(f"/api/links/{first['server_id']}", json={'name': 'from the web'}, headers=self.headers)
        self.assertEqual(200, answer.status_code)
        changes = self.pull(since=first['server_sync_version'])
        self.assertEqual(['from the web'], [c['data']['name'] for c in changes])
        self.http.delete(f"/api/links/{first['server_id']}", headers=self.headers)
        self.assertEqual(['delete'], [c['action'] for c in self.pull(since=changes[0]['sync_version'])])

    def test_items_from_before_the_update_are_linked_by_who_wrote_them(self):
        """What the older server stored has no version. Its notes say which PC wrote an item last."""
        link = Link(user_id=1, name='a', type=1)
        other = Link(user_id=1, name='b', type=1)
        db.session.add_all([link, other])
        db.session.flush()
        for entity, pc, number in ((link, 'one', 5), (other, 'two', 5)):
            db.session.add(SyncMetadata(user_id=1, entity_type='link', entity_id=entity.id, local_id=number, client_id=pc, action='create'))
        db.session.commit()
        ids = link.id, other.id
        mine = self.push(('update', 5, 0, 0, {'name': 'a, edited', 'type': 1}), first_sync=True)[0]
        self.assertEqual(('applied', ids[0]), (mine['status'], mine['server_id']))
        theirs = self.push(('update', 5, 0, 0, {'name': 'b', 'type': 1}), pc='two', first_sync=True)[0]
        self.assertEqual(('applied', ids[1]), (theirs['status'], theirs['server_id']))
        self.assertEqual(['a, edited', 'b'], self.names())

    def stored(self, entity, pc, number, version, action='create'):
        """As the older server did it."""
        db.session.add(entity)
        db.session.flush()
        self.note(entity, pc, number, version, action)
        return entity

    def note(self, entity, pc, number, version, action='create', entity_id=None):
        db.session.add(SyncMetadata(user_id=1, entity_type=type(entity).__name__.lower().replace('appstep', 'app_step'), entity_id=entity_id or entity.id,
                                    local_id=number, client_id=pc, sync_version=version, action=action))
        db.session.commit()

    def paths(self):
        db.session.remove()
        links = {link.id: link for link in Link.query}

        def path(link):
            return (path(links[link.parent_id]) + '/' if link.parent_id else '') + link.name
        return sorted(map(path, links.values()))

    def test_update_items_the_older_server_stored_twice_are_there_once(self):
        """Everything uploaded, then sent again with the PC's own numbers, then one renamed, one deleted, one tagged."""
        db.session.add_all([Link(user_id=1, name='filler %d' % n, type=1) for n in range(3)])  # Ids differ from the PC's numbers.
        folder = self.stored(Link(user_id=1, name='folder', type=0), 'one', 1, 1)
        inside = self.stored(Link(user_id=1, name='inside', type=1, parent_id=folder.id), 'one', 2, 1)
        self.stored(Link(user_id=1, name='renamed', type=1), 'one', 3, 8, 'update')
        gone = self.stored(Link(user_id=1, name='deleted', type=1), 'one', 4, 1)
        tag = Tag(user_id=1, name='tag', color='#000000')
        db.session.add(tag)
        db.session.flush()
        db.session.add(LinkTag(link_id=inside.id, tag_id=tag.id))
        self.stored(Link(user_id=1, name='folder', type=0), 'one', 1, 2)
        self.stored(Link(user_id=1, name='inside', type=1, parent_id=1), 'one', 2, 3)
        self.stored(Link(user_id=1, name='before the rename', type=1), 'one', 3, 4)
        self.stored(Link(user_id=1, name='deleted', type=1), 'one', 4, 5)
        meta = SyncMetadata.query.filter_by(entity_id=gone.id).one()
        meta.sync_version, meta.action = 9, 'delete'
        db.session.delete(gone)
        db.session.commit()
        self.stored(Link(user_id=1, name='new in the folder', type=1, parent_id=1), 'one', 5, 10)
        app = self.stored(App(user_id=1, name='app'), 'one', 1, 1)
        self.stored(AppStep(user_id=1, app_id=app.id, step_name='step', step_order=1), 'one', 1, 1)
        again = self.stored(App(user_id=1, name='app'), 'one', 1, 2)
        self.stored(AppStep(user_id=1, app_id=again.id, step_name='step', step_order=1), 'one', 1, 2)
        self.lock()
        self.assertEqual(['filler 0', 'filler 1', 'filler 2', 'folder', 'folder/inside', 'folder/new in the folder', 'renamed'], self.paths())
        self.assertEqual((1, 1), (App.query.count(), AppStep.query.count()))
        self.assertEqual(AppStep.query.one().app_id, App.query.one().id)
        self.assertEqual(['inside'], [Link.query.filter_by(id=t.link_id).one().name for t in LinkTag.query])

    def test_update_equal_items_of_two_pcs_become_one_but_two_of_one_pc_stay(self):
        for number, pc in enumerate(('one', 'two')):
            folder = self.stored(Link(user_id=1, name='Bookmarks', type=0), pc, 1, 1 + number)
            self.stored(Link(user_id=1, name='only ' + pc, type=1, parent_id=folder.id), pc, 2, 1)
            self.stored(Link(user_id=1, name='same', type=1, parent_id=folder.id), pc, 3, 1)
        self.stored(Link(user_id=1, name='same', type=1, parent_id=1), 'one', 4, 1)
        db.session.add_all([Link(user_id=1, name='web', type=1), Link(user_id=1, name='web', type=1)])
        db.session.commit()
        self.lock()
        self.assertEqual(['Bookmarks', 'Bookmarks/only one', 'Bookmarks/only two', 'Bookmarks/same', 'Bookmarks/same', 'web', 'web'], self.paths())

    def test_update_item_that_someone_else_changed_since_stays(self):
        first = self.stored(Link(user_id=1, name='a, from the web page', type=1), 'one', 1, 1)
        self.note(first, 'web', None, 7, 'update')
        self.stored(Link(user_id=1, name='a', type=1), 'one', 1, 2)
        self.stored(Link(user_id=1, name='b', type=1), 'one', 2, 3)
        theirs = self.stored(Link(user_id=1, name='c', type=1), 'two', 2, 4)
        self.assertIsNotNone(theirs)
        self.lock()
        self.assertEqual(['a, from the web page', 'b', 'c'], self.names())

    def test_update_folders_in_a_loop_can_still_be_opened(self):
        one = self.stored(Link(user_id=1, name='one', type=0), 'one', 9, 1)
        two = self.stored(Link(user_id=1, name='two', type=0, parent_id=one.id), 'one', 8, 1)
        one.parent_id = two.id
        db.session.commit()
        self.lock()
        self.assertEqual(['one', 'one/two'], self.paths())

    def test_server_restored_from_a_backup_starts_over(self):
        first = self.push(('create', 1, 0, 0, {'name': 'a', 'type': 1}))[0]
        library = self.lock(seen_version=first['server_sync_version'])['library']
        self.unlock()
        self.assertNotEqual(library, self.lock(seen_version=first['server_sync_version'] + 50)['library'])
        self.assertEqual(['a'], self.names())

    def test_everything_replaced_or_wiped_starts_over(self):
        self.push(('create', 1, 0, 0, {'name': 'a', 'type': 1}))
        before = self.lock()['library']
        self.post('sync/full-import', {**V2, 'client_id': 'one', 'entities': {'link': [{'id': 3, 'name': 'b', 'type': 1, 'priority': 2}]}})
        self.assertEqual(['b'], self.names())
        self.assertEqual(2, self.pull()[0]['data']['priority'])  # The server has no column for it, but keeps it.
        after = self.lock()['library']
        self.assertNotEqual(before, after)
        self.unlock()
        self.assertEqual(200, self.http.delete('/api/sync/wipe-all-data', headers=self.headers).status_code)
        self.assertNotEqual(after, self.lock()['library'])
        body = {**V2, 'client_id': 'one', 'library': after, 'changes': [], 'last_sync_versions': {}}
        self.post('sync/push', body, 412)
        self.post('sync/pull', body, 412)

    def test_another_pc_waits_while_one_syncs(self):
        library = self.lock('one')['library']
        self.post('sync/push', {**V2, 'client_id': 'two', 'library': library, 'changes': []}, 409)

    def test_every_write_gets_its_own_version(self):
        self.push(*[('create', n, 0, 0, {'name': str(n), 'type': 1}) for n in range(1, 6)])
        versions = [i.version for i in SyncItem.query.filter_by(entity_type='link')]
        self.assertEqual(5, len(set(versions)))
        self.assertGreaterEqual(db.session.get(SyncLibrary, 1).clock, max(versions))


if __name__ == '__main__':
    unittest.main()
