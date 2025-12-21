# PowerShell script to randomize commit times between 6pm-11:59pm CST
# Uses git's native commit rewriting

$ErrorActionPreference = "Stop"

Write-Host "Getting all commits..." -ForegroundColor Cyan

# Get all commits
$commits = @(git rev-list --all --reverse)
$totalCommits = $commits.Count

Write-Host "Total commits to process: $totalCommits" -ForegroundColor Green

if ($totalCommits -eq 0) {
    Write-Host "No commits found!"
    exit 1
}

# Create backup branch
Write-Host "`nCreating backup branch..." -ForegroundColor Cyan
git update-ref refs/heads/backup-before-timestamp-change HEAD
Write-Host "Backup created at: refs/heads/backup-before-timestamp-change" -ForegroundColor Green

# Create mapping file
$mapFile = Join-Path $env:TEMP "git_commit_map_$(Get-Random).txt"
Write-Host "`nCreating commit timestamp mapping..." -ForegroundColor Cyan

$mapContent = @()

foreach ($i in 0..($commits.Count - 1)) {
    $commit = $commits[$i]
    
    # Get original commit info
    $authorDate = & git log -1 --format="%ai" $commit
    
    # Extract date part (YYYY-MM-DD)
    $datePart = $authorDate.Substring(0, 10)
    
    # Generate random time between 18:00 (6pm) and 23:59 (11:59pm)
    $randomHour = Get-Random -Minimum 18 -Maximum 24
    $randomMinute = Get-Random -Minimum 0 -Maximum 60
    $randomSecond = Get-Random -Minimum 0 -Maximum 60
    
    # Format: "YYYY-MM-DD HH:MM:SS -0600" (CST is UTC-6)
    $newTimestamp = "{0} {1:D2}:{2:D2}:{3:D2} -0600" -f $datePart, $randomHour, $randomMinute, $randomSecond
    
    $mapContent += "$commit|$newTimestamp"
    
    if (($i + 1) % 10 -eq 0 -or ($i + 1) -eq $totalCommits) {
        Write-Host "  Generated timestamps for $($i + 1)/$totalCommits commits" -ForegroundColor Yellow
    }
}

$mapContent | Set-Content $mapFile
Write-Host "Mapping file created with $totalCommits entries" -ForegroundColor Green

# Create bash script for git filter
$bashMapFile = $mapFile.Replace('\', '/')
$filterScript = @'
MAPFILE='$mapFile'
if [ -f "$MAPFILE" ]; then
    NEWDATE=$(grep "^$GIT_COMMIT|" "$MAPFILE" | cut -d'|' -f2)
    if [ ! -z "$NEWDATE" ]; then
        export GIT_AUTHOR_DATE="$NEWDATE"
        export GIT_COMMITTER_DATE="$NEWDATE"
    fi
fi
'@

$scriptFile = Join-Path $env:TEMP "git_filter_$(Get-Random).sh"
$filterScript = $filterScript.Replace('$mapFile', $mapFile)
Set-Content -Path $scriptFile -Value $filterScript -Encoding ASCII

Write-Host "`nRewriting commits with new timestamps..." -ForegroundColor Cyan
Write-Host "This will take a moment..." -ForegroundColor Yellow

# Suppress git-filter-branch warning
$env:FILTER_BRANCH_SQUELCH_WARNING = "1"

# Run filter-branch using bash
$bashCmd = ". '$scriptFile'"
& bash.exe -c $bashCmd
& git filter-branch -f --env-filter (". '$scriptFile'") -- --all 2>&1 | Select-String -Pattern "WARNING" -NotMatch | Write-Host

Write-Host "`nCommit rewriting complete!" -ForegroundColor Green
Write-Host "Backup branch: refs/heads/backup-before-timestamp-change" -ForegroundColor Yellow

# Verify changes
Write-Host "`nVerifying changes (last 5 commits):" -ForegroundColor Cyan
& git log --oneline -5 --reverse --format="%h %ai %s"

Write-Host "`nDone! All commit times have been randomized between 6pm-11:59pm CST." -ForegroundColor Green
Write-Host "Dates remain unchanged." -ForegroundColor Green

# Cleanup
Remove-Item $mapFile -Force -ErrorAction SilentlyContinue
Remove-Item $scriptFile -Force -ErrorAction SilentlyContinue
