-- Add sticky note columns to the links table
-- Run this on existing databases to support sticky note configuration sync

ALTER TABLE links ADD COLUMN sticky_note_color VARCHAR(20) NULL;
ALTER TABLE links ADD COLUMN sticky_note_font_family VARCHAR(100) NULL;
ALTER TABLE links ADD COLUMN sticky_note_font_size FLOAT NULL;
