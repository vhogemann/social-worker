ALTER TABLE "VideoProjects"
    ADD COLUMN IF NOT EXISTS "Description" text NULL;

ALTER TABLE "VideoProjectVersions"
    ADD COLUMN IF NOT EXISTS "Description" text NULL;
