-- Add NotificationType column to Links table
ALTER TABLE Links ADD COLUMN NotificationType INTEGER NOT NULL DEFAULT 0;