-- Add terminals configuration column to the links table
-- Run this on existing databases to support Terminals (type 16) workspace sync

ALTER TABLE links ADD COLUMN terminals_config_json TEXT NULL;
