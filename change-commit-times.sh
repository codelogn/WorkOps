#!/bin/bash
# Script to randomize commit times between 6pm-11:30pm CST
# Keeps dates the same, only changes times

set -e

cd "$(git rev-parse --show-toplevel)"

echo "Creating backup branch..."
git update-ref refs/heads/backup-before-timestamp-change HEAD
echo "Backup created"

# Create temp directory for mapping
TMPDIR=$(mktemp -d)
MAPFILE="$TMPDIR/commit_map.txt"

echo "Generating random timestamps for all commits..."

# Generate mapping of commit hash to new timestamp
git rev-list --all --reverse | while read commit; do
    # Get the original date
    original_date=$(git log -1 --format="%ai" "$commit")
    date_part="${original_date:0:10}"  # YYYY-MM-DD
    
    # Generate random time between 18:00 and 23:59
    random_hour=$((RANDOM % 6 + 18))  # 18-23
    random_minute=$((RANDOM % 60))     # 0-59
    random_second=$((RANDOM % 60))     # 0-59
    
    # Format: YYYY-MM-DD HH:MM:SS -0600
    new_timestamp="$date_part $(printf '%02d' $random_hour):$(printf '%02d' $random_minute):$(printf '%02d' $random_second) -0600"
    
    echo "$commit|$new_timestamp" >> "$MAPFILE"
    echo "[$commit] $date_part -> $new_timestamp"
done

echo ""
echo "Rewriting commits..."

export MAPFILE

git filter-branch -f --env-filter '
    if [ -f "$MAPFILE" ]; then
        NEW_DATE=$(grep "^$GIT_COMMIT|" "$MAPFILE" | cut -d"|" -f2)
        if [ ! -z "$NEW_DATE" ]; then
            export GIT_AUTHOR_DATE="$NEW_DATE"
            export GIT_COMMITTER_DATE="$NEW_DATE"
        fi
    fi
' -- --all

echo ""
echo "Complete! Backup at refs/heads/backup-before-timestamp-change"
echo "Verify with: git log --format='%h %ai %s'"

# Cleanup
rm -rf "$TMPDIR"
