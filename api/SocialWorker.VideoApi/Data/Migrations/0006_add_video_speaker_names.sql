ALTER TABLE "VideoProjects"
    ADD COLUMN IF NOT EXISTS "SpeakerNamesJson" text NOT NULL DEFAULT '{}';
