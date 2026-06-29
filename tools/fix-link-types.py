"""
One-time migration script to fix link types in MySQL.
Reads correct type values from the desktop SQLite database and updates MySQL.
"""
import sqlite3
import sys
import os

# Add backend to path
sys.path.insert(0, os.path.join(os.path.dirname(__file__), '..', 'apps', 'web'))

SQLITE_PATH = os.path.join(os.environ['APPDATA'], 'WinWork', 'winwork.db')

def main():
    # 1. Read correct types from SQLite
    print(f"Reading from SQLite: {SQLITE_PATH}")
    sconn = sqlite3.connect(SQLITE_PATH)
    rows = sconn.execute('SELECT Id, Name, Type FROM Links ORDER BY Id').fetchall()
    sconn.close()
    
    # Build a name->type mapping (using name since IDs differ between SQLite and MySQL)
    sqlite_types = {}
    for r in rows:
        local_id, name, link_type = r
        sqlite_types[name] = link_type
        if link_type != 0:
            print(f"  SQLite: {name} -> type={link_type}")
    
    print(f"\nTotal links in SQLite: {len(rows)}")
    non_folder = sum(1 for _, _, t in rows if t != 0)
    print(f"Non-folder types: {non_folder}")
    
    if non_folder == 0:
        print("All links are Folder type in SQLite too. Nothing to fix.")
        return
    
    # 2. Read MySQL links via local_id mapping
    # Actually, MySQL links have a local_id column that maps to SQLite Id
    import pymysql
    # Connection settings come from environment variables (see apps/web/.env.example).
    mconn = pymysql.connect(
        host=os.environ.get('MYSQL_HOST', '127.0.0.1'),
        port=int(os.environ.get('MYSQL_PORT', '3306')),
        user=os.environ.get('MYSQL_USER', 'winwork_user'),
        password=os.environ.get('MYSQL_PASSWORD', ''),
        database=os.environ.get('MYSQL_DATABASE', 'winwork'),
    )
    cur = mconn.cursor()
    cur.execute('SELECT id, name, type, local_id FROM links ORDER BY id')
    mysql_rows = cur.fetchall()
    
    updates = []
    for mysql_id, mysql_name, mysql_type, local_id in mysql_rows:
        # Try matching by local_id first, then by name
        correct_type = None
        if local_id:
            for sid, sname, stype in rows:
                if sid == local_id:
                    correct_type = stype
                    break
        if correct_type is None and mysql_name in sqlite_types:
            correct_type = sqlite_types[mysql_name]
        
        if correct_type is not None and correct_type != mysql_type:
            updates.append((correct_type, mysql_id, mysql_name))
    
    if not updates:
        print("\nNo updates needed - all types already match.")
        mconn.close()
        return
    
    print(f"\n{len(updates)} links need type updates:")
    for new_type, mid, name in updates:
        print(f"  MySQL id={mid} '{name}': 0 -> {new_type}")
    
    # 3. Apply updates
    for new_type, mid, name in updates:
        cur.execute('UPDATE links SET type = %s WHERE id = %s', (new_type, mid))
    
    mconn.commit()
    cur.close()
    mconn.close()
    print(f"\nDone! Updated {len(updates)} links.")

if __name__ == '__main__':
    main()
