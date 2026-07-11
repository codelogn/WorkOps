-- Link type parity columns for Folder Open-with, sticky pin, Server / Whiteboard / Spreadsheet
-- Run on existing MySQL databases after deploy

ALTER TABLE links ADD COLUMN folder_open_targets TEXT NULL;
ALTER TABLE links ADD COLUMN sticky_note_pinned BOOLEAN DEFAULT 0;
ALTER TABLE links ADD COLUMN sticky_note_font_color VARCHAR(20) NULL;
ALTER TABLE links ADD COLUMN server_config_json TEXT NULL;
ALTER TABLE links ADD COLUMN whiteboard_config_json TEXT NULL;
ALTER TABLE links ADD COLUMN whiteboard_search_text TEXT NULL;
ALTER TABLE links ADD COLUMN spreadsheet_config_json LONGTEXT NULL;
ALTER TABLE links ADD COLUMN spreadsheet_search_text TEXT NULL;
