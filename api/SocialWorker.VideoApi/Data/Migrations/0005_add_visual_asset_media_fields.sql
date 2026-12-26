ALTER TABLE "VideoVisualAssets"
    ADD COLUMN IF NOT EXISTS "MimeType" character varying(100) NOT NULL DEFAULT 'image/png',
    ADD COLUMN IF NOT EXISTS "DurationSeconds" double precision NULL,
    ADD COLUMN IF NOT EXISTS "PosterFilePath" character varying(500) NULL;
