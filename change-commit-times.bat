@echo off
REM Windows batch script to randomize git commit times using Python
REM Requires Python to be installed

setlocal enabledelayedexpansion

cd /d "%~dp0"

python.exe << 'PYTHON_SCRIPT'
import subprocess
import random
import os
from datetime import datetime

os.chdir(os.getcwd())

# Get all commits
result = subprocess.run(['git', 'rev-list', '--all', '--reverse'], capture_output=True, text=True)
commits = result.stdout.strip().split('\n')

print(f"Total commits to process: {len(commits)}")

# Create backup
print("Creating backup branch...")
subprocess.run(['git', 'update-ref', 'refs/heads/backup-before-timestamp-change', 'HEAD'])

# Create mapping file
import tempfile
with tempfile.NamedTemporaryFile(mode='w', suffix='.txt', delete=False) as f:
    mapfile = f.name
    for i, commit in enumerate(commits):
        # Get original date
        result = subprocess.run(['git', 'log', '-1', '--format=%ai', commit], capture_output=True, text=True)
        original_date = result.stdout.strip()
        date_part = original_date[:10]  # YYYY-MM-DD
        
        # Generate random time between 18:00 and 23:59
        random_hour = random.randint(18, 23)
        random_minute = random.randint(0, 59)
        random_second = random.randint(0, 59)
        
        new_timestamp = f"{date_part} {random_hour:02d}:{random_minute:02d}:{random_second:02d} -0600"
        
        f.write(f"{commit}|{new_timestamp}\n")
        
        if (i + 1) % 10 == 0 or (i + 1) == len(commits):
            print(f"Generated timestamps for {i + 1}/{len(commits)} commits")

print(f"\nMapping file: {mapfile}")
print("Rewriting commits...")

# Create and run filter script
filter_script = f'''
if [ -f "{mapfile}" ]; then
    NEW_DATE=$(grep "^$GIT_COMMIT|" "{mapfile}" | cut -d'|' -f2)
    if [ ! -z "$NEW_DATE" ]; then
        export GIT_AUTHOR_DATE="$NEW_DATE"
        export GIT_COMMITTER_DATE="$NEW_DATE"
    fi
fi
'''

with tempfile.NamedTemporaryFile(mode='w', suffix='.sh', delete=False) as f:
    script_file = f.name
    f.write(filter_script)

os.environ['FILTER_BRANCH_SQUELCH_WARNING'] = '1'

# Run filter-branch
os.system(f'git filter-branch -f --env-filter ". {script_file}" -- --all')

print("\nDone! Verifying changes...")
result = subprocess.run(['git', 'log', '--oneline', '-5', '--format=%h %ai %s'], capture_output=True, text=True)
print("Last 5 commits:")
print(result.stdout)

# Cleanup
os.unlink(mapfile)
os.unlink(script_file)

PYTHON_SCRIPT

echo.
echo Commit times have been randomized!
pause
