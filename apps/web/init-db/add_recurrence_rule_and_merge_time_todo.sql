-- Add Outlook-style recurrence rule column to the links table and merge the
-- legacy Time type (9) into the unified ToDo type (10).
-- Run this on existing databases. db.create_all() does NOT add columns to
-- existing tables, so this manual upgrade is required for older deployments.

ALTER TABLE links ADD COLUMN recurrence_rule_json TEXT NULL;

-- Merge legacy Time items into ToDo. Idempotent; harmless when zero rows match.
UPDATE links SET type = 10 WHERE type = 9;

-- Normalize legacy Time statuses to valid ToDo statuses for the migrated rows.
UPDATE links SET status = 'Completed'   WHERE type = 10 AND status = 'Dismissed';
UPDATE links SET status = 'Not Started' WHERE type = 10 AND status = 'Active';
