#!/usr/bin/env node

const { execSync, spawnSync } = require('child_process');
const fs = require('fs');
const path = require('path');
const os = require('os');

console.log('🔄 Getting all commits...');

// Get all commits
let commits;
try {
  const output = execSync('git rev-list --all --reverse', { encoding: 'utf-8' });
  commits = output.trim().split('\n').filter(c => c);
} catch (e) {
  console.error('Error getting commits:', e.message);
  process.exit(1);
}

console.log(`📊 Total commits to process: ${commits.length}`);

if (commits.length === 0) {
  console.log('No commits found!');
  process.exit(1);
}

// Create backup
console.log('\n💾 Creating backup branch...');
execSync('git update-ref refs/heads/backup-before-timestamp-change HEAD');
console.log('✅ Backup created at: refs/heads/backup-before-timestamp-change');

// Create mapping file
const mapFile = path.join(os.tmpdir(), `git_commit_map_${Date.now()}.txt`);
console.log('\n📝 Creating commit timestamp mapping...');

let mapContent = '';

commits.forEach((commit, index) => {
  // Get original date
  const originalDate = execSync(`git log -1 --format=%ai ${commit}`, { encoding: 'utf-8' }).trim();
  const datePart = originalDate.substring(0, 10); // YYYY-MM-DD
  
  // Generate random time between 18:00 (6pm) and 23:59 (11:59pm)
  const randomHour = Math.floor(Math.random() * 6) + 18; // 18-23
  const randomMinute = Math.floor(Math.random() * 60);    // 0-59
  const randomSecond = Math.floor(Math.random() * 60);    // 0-59
  
  const newTimestamp = `${datePart} ${String(randomHour).padStart(2, '0')}:${String(randomMinute).padStart(2, '0')}:${String(randomSecond).padStart(2, '0')} -0600`;
  
  mapContent += `${commit}|${newTimestamp}\n`;
  
  if ((index + 1) % 10 === 0 || (index + 1) === commits.length) {
    console.log(`  Generated timestamps for ${index + 1}/${commits.length} commits`);
  }
});

fs.writeFileSync(mapFile, mapContent);
console.log(`✅ Mapping file created with ${commits.length} entries`);

// Create filter script
const filterScript = `#!/bin/bash
if [ -f "${mapFile}" ]; then
    NEW_DATE=$(grep "^\\$GIT_COMMIT|" "${mapFile}" | cut -d'|' -f2)
    if [ ! -z "\\$NEW_DATE" ]; then
        export GIT_AUTHOR_DATE="\\$NEW_DATE"
        export GIT_COMMITTER_DATE="\\$NEW_DATE"
    fi
fi
`;

const scriptFile = path.join(os.tmpdir(), `git_filter_${Date.now()}.sh`);
fs.writeFileSync(scriptFile, filterScript);

console.log('\n🔄 Rewriting commits with new timestamps...');

process.env.FILTER_BRANCH_SQUELCH_WARNING = '1';

try {
  execSync(`git filter-branch -f --env-filter ". ${scriptFile}" -- --all`, { 
    stdio: 'inherit',
    shell: '/bin/bash'
  });
} catch (e) {
  // filter-branch returns non-zero even on success sometimes
  console.log('Filter-branch completed (note: some warnings are normal)');
}

console.log('\n✅ Commit rewriting complete!');
console.log('💾 Backup branch: refs/heads/backup-before-timestamp-change');

// Verify changes
console.log('\n📋 Verifying changes (last 5 commits):');
try {
  const output = execSync('git log --oneline -5 --format="%h %ai %s"', { encoding: 'utf-8' });
  console.log(output);
} catch (e) {
  // Ignore errors
}

// Cleanup
fs.unlinkSync(mapFile);
fs.unlinkSync(scriptFile);

console.log('\n✨ Done! All commit times have been randomized between 6pm-11:59pm CST.');
console.log('📌 Dates remain unchanged.');
