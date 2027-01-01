using System.Text.Json;
using Microsoft.Data.Sqlite;
using WinWork.Core.PeerSync;

namespace WinWork.Core.FileSharing;

/// <summary>
/// The chat on this disk: conversations, what still has to go out, and on the sharing device what it passes on for
/// others. A database of its own, so messages are never part of LAN sync or of a backup of the library, and every
/// change is on disk before anything is confirmed to another computer. Trouble with the disk surfaces as IOException.
/// </summary>
internal sealed class ChatStore : IDisposable
{
    private const int KeepSeen = 20000;
    private readonly object _gate = new();
    private readonly SqliteConnection _db;
    private SqliteTransaction? _open;
    private bool _disposed;

    public ChatStore(string file)
    {
        PrivateFolders.Create(Path.GetDirectoryName(file)!);
        try { _db = Open(file); }
        catch (SqliteException ex) when (ex.SqliteErrorCode is not (11 or 26)) { throw new IOException("The chat history can't be opened: " + ex.Message, ex); }
        catch (SqliteException ex) // Damaged, or not a database.
        {
            PeerSyncLog.Error("chat", "The chat history is damaged and was put aside", ex);
            var aside = $"{file}.damaged-{DateTime.Now:yyyyMMdd-HHmmss}";
            foreach (var part in new[] { "", "-wal", "-shm" }) if (File.Exists(file + part)) File.Move(file + part, aside + part, overwrite: true);
            _db = Open(file);
        }
    }

    private static SqliteConnection Open(string file)
    {
        var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = file, Pooling = false }.ToString());
        try
        {
            db.Open();
            using var make = db.CreateCommand();
            // secure_delete: a deleted conversation is really gone from the file, not only from the list.
            make.CommandText = """
                PRAGMA journal_mode=WAL; PRAGMA synchronous=FULL; PRAGMA secure_delete=ON;
                CREATE TABLE IF NOT EXISTS messages(seq INTEGER PRIMARY KEY AUTOINCREMENT, id TEXT NOT NULL UNIQUE, conversation TEXT NOT NULL, unread INTEGER NOT NULL, body TEXT NOT NULL);
                CREATE INDEX IF NOT EXISTS messages_conversation ON messages(conversation, seq);
                CREATE INDEX IF NOT EXISTS messages_unread ON messages(conversation) WHERE unread=1;
                CREATE TABLE IF NOT EXISTS links(key TEXT PRIMARY KEY, message TEXT NOT NULL) WITHOUT ROWID;
                CREATE INDEX IF NOT EXISTS links_message ON links(message);
                CREATE TABLE IF NOT EXISTS outbox(seq INTEGER PRIMARY KEY AUTOINCREMENT, id TEXT NOT NULL UNIQUE, peer TEXT NOT NULL, body TEXT NOT NULL);
                CREATE TABLE IF NOT EXISTS passing(seq INTEGER PRIMARY KEY AUTOINCREMENT, id TEXT NOT NULL UNIQUE, sender TEXT NOT NULL, peer TEXT NOT NULL, body TEXT NOT NULL);
                CREATE TABLE IF NOT EXISTS receipts(key TEXT PRIMARY KEY, sender TEXT NOT NULL, arrived INTEGER NOT NULL, failed INTEGER NOT NULL, error TEXT, changed INTEGER NOT NULL) WITHOUT ROWID;
                CREATE TABLE IF NOT EXISTS seen(seq INTEGER PRIMARY KEY AUTOINCREMENT, id TEXT NOT NULL UNIQUE);
                CREATE TABLE IF NOT EXISTS names(peer TEXT PRIMARY KEY, name TEXT NOT NULL, given INTEGER NOT NULL) WITHOUT ROWID;
                CREATE TABLE IF NOT EXISTS blocked(peer TEXT PRIMARY KEY) WITHOUT ROWID;
                CREATE TABLE IF NOT EXISTS muted(conversation TEXT PRIMARY KEY) WITHOUT ROWID;
                CREATE TABLE IF NOT EXISTS groups(seq INTEGER PRIMARY KEY AUTOINCREMENT, id TEXT NOT NULL UNIQUE, body TEXT NOT NULL);
                CREATE TABLE IF NOT EXISTS pins(seq INTEGER PRIMARY KEY AUTOINCREMENT, message TEXT NOT NULL UNIQUE);
                """;
            make.ExecuteNonQuery();
            return db;
        }
        catch { db.Dispose(); throw; }
    }

    /// <summary>Runs changes that belong together: all of them happen, or none.</summary>
    public T Together<T>(Func<T> changes)
    {
        lock (_gate)
        {
            if (_open != null) return changes();
            ObjectDisposedException.ThrowIf(_disposed, this);
            try
            {
                using var transaction = _open = _db.BeginTransaction();
                var result = changes();
                transaction.Commit();
                return result;
            }
            catch (SqliteException ex) { throw new IOException("The chat could not be saved: " + ex.Message, ex); }
            finally { _open = null; }
        }
    }
    public void Together(Action changes) => Together(() => { changes(); return true; });

    private int Run(string sql, params object?[] values)
    {
        lock (_gate)
        {
            if (_open == null) return Together(() => Run(sql, values));
            using var command = Command(sql, values);
            return command.ExecuteNonQuery();
        }
    }

    private List<T> Read<T>(string sql, Func<SqliteDataReader, T> row, params object?[] values)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            try
            {
                using var command = Command(sql, values); using var reader = command.ExecuteReader();
                var rows = new List<T>();
                while (reader.Read()) rows.Add(row(reader));
                return rows;
            }
            catch (SqliteException ex) { throw new IOException("The chat could not be read: " + ex.Message, ex); }
        }
    }

    private SqliteCommand Command(string sql, object?[] values)
    {
        var command = _db.CreateCommand();
        command.CommandText = sql; command.Transaction = _open;
        for (var i = 0; i < values.Length; i++) command.Parameters.AddWithValue("$" + (i + 1), values[i] ?? DBNull.Value);
        return command;
    }

    private static T From<T>(string body) => JsonSerializer.Deserialize<T>(body) ?? throw new IOException("A chat message is damaged.");

    // ---- Messages -------------------------------------------------------------------------------------

    public void Add(ChatMessage message, bool unread)
    {
        Run("INSERT INTO messages(id, conversation, unread, body) VALUES($1,$2,$3,$4)", message.Id, message.Conversation, unread ? 1 : 0, JsonSerializer.Serialize(message));
        Link(message);
    }
    public void Save(ChatMessage message) { Run("UPDATE messages SET body=$2 WHERE id=$1", message.Id, JsonSerializer.Serialize(message)); Link(message); }

    /// <summary>Remembers which message a post or transfer belongs to.</summary>
    private void Link(ChatMessage message)
    {
        foreach (var key in message.To.SelectMany(d => new[] { d.PostId, d.Key }).Append(message.Key).Append(message.Origin).OfType<string>())
            Run("INSERT OR IGNORE INTO links(key, message) VALUES($1,$2)", key, message.Id);
    }

    public ChatMessage? Message(string id) => Read("SELECT body FROM messages WHERE id=$1", r => From<ChatMessage>(r.GetString(0)), id).FirstOrDefault();
    public ChatMessage? MessageFor(string key) => Read("SELECT m.body FROM links l JOIN messages m ON m.id=l.message WHERE l.key=$1", r => From<ChatMessage>(r.GetString(0)), key).FirstOrDefault();
    /// <summary>The newest messages of a conversation, oldest first.</summary>
    public IReadOnlyList<ChatMessage> Messages(string conversation, int newest) =>
        Read("SELECT body FROM messages WHERE conversation=$1 ORDER BY seq DESC LIMIT $2", r => From<ChatMessage>(r.GetString(0)), conversation, newest).AsEnumerable().Reverse().ToArray();
    /// <summary>The messages around one, oldest first, and whether there are more on either side.</summary>
    public (IReadOnlyList<ChatMessage> Messages, bool Earlier, bool Later) Around(string conversation, long seq, int before, int after)
    {
        var up = Read("SELECT body FROM messages WHERE conversation=$1 AND seq<$2 ORDER BY seq DESC LIMIT $3", r => From<ChatMessage>(r.GetString(0)), conversation, seq, before + 1);
        var down = Read("SELECT body FROM messages WHERE conversation=$1 AND seq>=$2 ORDER BY seq LIMIT $3", r => From<ChatMessage>(r.GetString(0)), conversation, seq, after + 2);
        return ([.. up.Take(before).Reverse(), .. down.Take(after + 1)], up.Count > before, down.Count > after + 1);
    }
    /// <summary>Where a message stands: its number, and how many came after it in its conversation.</summary>
    public (long Seq, int Newer)? Place(string message) => Read("SELECT m.seq, (SELECT COUNT(*) FROM messages n WHERE n.conversation=m.conversation AND n.seq>m.seq) FROM messages m WHERE m.id=$1",
        r => ((long, int)?)(r.GetInt64(0), r.GetInt32(1)), message).FirstOrDefault();
    /// <summary>The newest messages whose text or file name has all these words, newest first.</summary>
    public IReadOnlyList<ChatMessage> Find(IReadOnlyList<string> words, int most)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            // Compared here, not by SQLite, which only knows A to Z as upper and lower case.
            _db.CreateFunction("has_words", (string? text, string? file) => words.All(w => ChatText.IndexOf(text, w) >= 0 || ChatText.IndexOf(file, w) >= 0));
            return Read("SELECT body FROM messages WHERE has_words(json_extract(body,'$.Text'), json_extract(body,'$.FileName')) ORDER BY seq DESC LIMIT $1", r => From<ChatMessage>(r.GetString(0)), most);
        }
    }
    public int Count(string conversation) => Read("SELECT COUNT(*) FROM messages WHERE conversation=$1", r => r.GetInt32(0), conversation)[0];
    /// <summary>Every conversation with its unread count and newest message, newest first.</summary>
    public IReadOnlyList<(string Id, int Unread, ChatMessage Last)> Conversations() => Read("""
        SELECT c.conversation, (SELECT COUNT(*) FROM messages u WHERE u.conversation=c.conversation AND u.unread=1), m.body
        FROM (SELECT conversation, MAX(seq) AS last FROM messages GROUP BY conversation) c JOIN messages m ON m.seq=c.last ORDER BY c.last DESC
        """, r => (r.GetString(0), r.GetInt32(1), From<ChatMessage>(r.GetString(2))));
    public int Unread() => Read("SELECT COUNT(*) FROM messages WHERE unread=1", r => r.GetInt32(0))[0];
    public IReadOnlyList<(string Conversation, int Count)> UnreadByConversation() => Read("SELECT conversation, COUNT(*) FROM messages WHERE unread=1 GROUP BY conversation", r => (r.GetString(0), r.GetInt32(1)));
    public int Unread(string conversation) => Read("SELECT COUNT(*) FROM messages WHERE conversation=$1 AND unread=1", r => r.GetInt32(0), conversation)[0];
    public bool MarkRead(string conversation) => Run("UPDATE messages SET unread=0 WHERE conversation=$1 AND unread=1", conversation) > 0;
    /// <summary>File messages that weren't finished when they were last saved.</summary>
    public IReadOnlyList<ChatMessage> UnfinishedFiles() => Read("""
        SELECT body FROM messages WHERE json_extract(body,'$.FileName') IS NOT NULL AND (json_extract(body,'$.Incoming')=1 AND json_extract(body,'$.State')=0
        OR EXISTS(SELECT 1 FROM json_each(body,'$.To') t WHERE json_extract(t.value,'$.State')=0))
        """, r => From<ChatMessage>(r.GetString(0)));
    public void Delete(string message) { Run("DELETE FROM links WHERE message=$1", message); Run("DELETE FROM pins WHERE message=$1", message); Run("DELETE FROM messages WHERE id=$1", message); }
    /// <summary>Deleted text also leaves the write-ahead file, not only the database.</summary>
    public void Forget() => Read("PRAGMA wal_checkpoint(TRUNCATE)", r => 0);
    public IReadOnlyList<ChatMessage> All(string conversation) => Read("SELECT body FROM messages WHERE conversation=$1 ORDER BY seq", r => From<ChatMessage>(r.GetString(0)), conversation);

    // ---- Groups and pins --------------------------------------------------------------------------------

    public IReadOnlyList<ChatGroup> Groups() => Read("SELECT body FROM groups ORDER BY seq", r => From<ChatGroup>(r.GetString(0)));
    public ChatGroup? Group(string id) => Read("SELECT body FROM groups WHERE id=$1", r => From<ChatGroup>(r.GetString(0)), id).FirstOrDefault();
    public void Save(ChatGroup group) => Run("INSERT INTO groups(id, body) VALUES($1,$2) ON CONFLICT(id) DO UPDATE SET body=$2", group.Id, JsonSerializer.Serialize(group));

    public void Pin(string message, bool pinned) => Run(pinned ? "INSERT OR IGNORE INTO pins(message) SELECT id FROM messages WHERE id=$1" : "DELETE FROM pins WHERE message=$1", message);
    /// <summary>The pinned messages of a conversation, the last pinned first.</summary>
    public IReadOnlyList<ChatMessage> Pinned(string conversation) =>
        Read("SELECT m.body FROM pins p JOIN messages m ON m.id=p.message WHERE m.conversation=$1 ORDER BY p.seq DESC", r => From<ChatMessage>(r.GetString(0)), conversation);

    // ---- Waiting to go out, and seen before ------------------------------------------------------------

    public void Queue(ChatPost post) => Run("INSERT OR IGNORE INTO outbox(id, peer, body) VALUES($1,$2,$3)", post.Id, post.ToId, JsonSerializer.Serialize(post));
    public IReadOnlyList<ChatPost> Outbox() => Read("SELECT body FROM outbox ORDER BY seq", r => From<ChatPost>(r.GetString(0)));
    public ChatPost? Queued(string post) => Read("SELECT body FROM outbox WHERE id=$1", r => From<ChatPost>(r.GetString(0)), post).FirstOrDefault();
    public IReadOnlyList<ChatPost> OutboxFor(string peer, int most) => Read("SELECT body FROM outbox WHERE peer=$1 ORDER BY seq LIMIT $2", r => From<ChatPost>(r.GetString(0)), peer, most);
    public IReadOnlyList<string> OutboxPeers() => Read("SELECT peer FROM outbox GROUP BY peer ORDER BY MIN(seq)", r => r.GetString(0));
    public bool Unqueue(string post) => Run("DELETE FROM outbox WHERE id=$1", post) > 0;

    /// <summary>True the first time. A post that comes again, because our "I have it" got lost, is not a new message.</summary>
    public bool SeeFirst(string post)
    {
        if (Run("INSERT OR IGNORE INTO seen(id) VALUES($1)", post) == 0) return false;
        Run("DELETE FROM seen WHERE seq <= (SELECT MAX(seq) FROM seen) - $1", KeepSeen);
        return true;
    }

    // ---- Names ----------------------------------------------------------------------------------------

    /// <summary>The names of computers: what they called themselves last, or the name the person here gave them.</summary>
    public IReadOnlyDictionary<string, (string Name, bool Given)> Names() =>
        Read("SELECT peer, name, given FROM names", r => (Peer: r.GetString(0), Name: r.GetString(1), Given: r.GetInt32(2) == 1)).ToDictionary(n => n.Peer, n => (n.Name, n.Given));
    public bool Heard(string peer, string name) => Run("INSERT INTO names(peer, name, given) VALUES($1,$2,0) ON CONFLICT(peer) DO UPDATE SET name=$2 WHERE given=0 AND name<>$2", peer, name) > 0;
    public void Name(string peer, string? name)
    {
        if (name == null) Run("DELETE FROM names WHERE peer=$1", peer);
        else Run("INSERT OR REPLACE INTO names(peer, name, given) VALUES($1,$2,1)", peer, name);
    }

    public IReadOnlyList<string> Blocked() => Read("SELECT peer FROM blocked", r => r.GetString(0));
    public void Block(string peer, bool blocked) => Run(blocked ? "INSERT OR IGNORE INTO blocked(peer) VALUES($1)" : "DELETE FROM blocked WHERE peer=$1", peer);

    public IReadOnlyList<string> Muted() => Read("SELECT conversation FROM muted", r => r.GetString(0));
    public void Mute(string conversation, bool muted) => Run(muted ? "INSERT OR IGNORE INTO muted(conversation) VALUES($1)" : "DELETE FROM muted WHERE conversation=$1", conversation);

    // ---- What the sharing device passes on -------------------------------------------------------------

    public bool PassOn(ChatPost post) => Run("INSERT OR IGNORE INTO passing(id, sender, peer, body) VALUES($1,$2,$3,$4)", post.Id, post.FromId, post.ToId, JsonSerializer.Serialize(post)) > 0;
    public int PassingCount(string peer) => Read("SELECT COUNT(*) FROM passing WHERE peer=$1", r => r.GetInt32(0), peer)[0];
    public IReadOnlyList<ChatPost> PassingFor(string peer, int most) => Read("SELECT body FROM passing WHERE peer=$1 ORDER BY seq LIMIT $2", r => From<ChatPost>(r.GetString(0)), peer, most);
    public IReadOnlyList<string> PassingPeers() => Read("SELECT DISTINCT peer FROM passing", r => r.GetString(0));
    /// <summary>The post that waits here for this computer, taken off the list.</summary>
    public ChatPost? TakePassing(string id, string peer)
    {
        var post = Read("SELECT body FROM passing WHERE id=$1 AND peer=$2", r => From<ChatPost>(r.GetString(0)), id, peer).FirstOrDefault();
        if (post != null) Run("DELETE FROM passing WHERE id=$1", id);
        return post;
    }

    public void AddReceipt(string sender, string key, bool arrived, string? error) => Run("""
        INSERT INTO receipts(key, sender, arrived, failed, error, changed) VALUES($1,$2,$3,$4,$5,$6)
        ON CONFLICT(key) DO UPDATE SET arrived=arrived+$3, failed=failed+$4, error=COALESCE(error,$5), changed=$6 WHERE sender=$2
        """, key, sender, arrived ? 1 : 0, arrived ? 0 : 1, error, DateTimeOffset.UtcNow.ToUnixTimeSeconds());
    public IReadOnlyList<ChatReceipt> ReceiptsFor(string sender, int most) =>
        Read("SELECT key, arrived, failed, error FROM receipts WHERE sender=$1 ORDER BY changed LIMIT $2", r => new ChatReceipt(r.GetString(0), r.GetInt32(1), r.GetInt32(2), r.IsDBNull(3) ? null : r.GetString(3)), sender, most);
    /// <summary>The sender has read it. One that changed since then stays.</summary>
    public void DropReceipt(string sender, ChatReceipt receipt) => Run("DELETE FROM receipts WHERE key=$1 AND sender=$2 AND arrived=$3 AND failed=$4", receipt.Key, sender, receipt.Arrived, receipt.Failed);
    public void DropOldReceipts(DateTimeOffset before) => Run("DELETE FROM receipts WHERE changed<$1", before.ToUnixTimeSeconds());

    public void Dispose()
    {
        lock (_gate) { if (_disposed) return; _disposed = true; _db.Dispose(); }
    }
}
