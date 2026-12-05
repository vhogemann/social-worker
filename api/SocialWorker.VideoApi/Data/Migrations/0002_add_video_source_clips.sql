CREATE TABLE IF NOT EXISTS "VideoSourceClips" (
    "Id" uuid PRIMARY KEY,
    "ProjectId" uuid NOT NULL REFERENCES "VideoProjects" ("Id") ON DELETE CASCADE,
    "ClipIndex" integer NOT NULL DEFAULT 1,
    "Title" character varying(200) NOT NULL,
    "Status" integer NOT NULL DEFAULT 0,
    "StatusMessage" character varying(1000) NULL,
    "ErrorMessage" text NULL,
    "RawVideoPath" character varying(500) NULL,
    "AudioPath" character varying(500) NULL,
    "ProxyVideoPath" character varying(500) NULL,
    "TranscriptPath" character varying(500) NULL,
    "DurationSeconds" double precision NULL,
    "Width" integer NULL,
    "Height" integer NULL,
    "Fps" double precision NULL,
    "SilenceIntervalsJson" text NOT NULL DEFAULT '[]',
    "WaveformPeaksJson" text NOT NULL DEFAULT '[]',
    "CreatedAt" timestamp with time zone NOT NULL DEFAULT now(),
    "UpdatedAt" timestamp with time zone NOT NULL DEFAULT now()
);

CREATE INDEX IF NOT EXISTS "IX_VideoSourceClips_ProjectId_ClipIndex"
    ON "VideoSourceClips" ("ProjectId", "ClipIndex");

ALTER TABLE "VideoUploadSessions"
    ADD COLUMN IF NOT EXISTS "ClipId" uuid NULL REFERENCES "VideoSourceClips" ("Id") ON DELETE SET NULL;

CREATE INDEX IF NOT EXISTS "IX_VideoUploadSessions_ClipId"
    ON "VideoUploadSessions" ("ClipId");

INSERT INTO "VideoSourceClips" (
    "Id",
    "ProjectId",
    "ClipIndex",
    "Title",
    "Status",
    "StatusMessage",
    "ErrorMessage",
    "RawVideoPath",
    "AudioPath",
    "ProxyVideoPath",
    "TranscriptPath",
    "DurationSeconds",
    "Width",
    "Height",
    "Fps",
    "SilenceIntervalsJson",
    "WaveformPeaksJson",
    "CreatedAt",
    "UpdatedAt"
)
SELECT
    p."Id",
    p."Id",
    1,
    p."Title",
    CASE
        WHEN p."TranscriptPath" IS NOT NULL THEN 2
        WHEN p."Status" = 7 THEN 3
        ELSE 1
    END,
    p."StatusMessage",
    p."ErrorMessage",
    p."RawVideoPath",
    p."AudioPath",
    p."ProxyVideoPath",
    p."TranscriptPath",
    p."SourceDurationSeconds",
    p."SourceWidth",
    p."SourceHeight",
    p."SourceFps",
    p."SilenceIntervalsJson",
    p."WaveformPeaksJson",
    p."CreatedAt",
    p."UpdatedAt"
FROM "VideoProjects" p
WHERE p."RawVideoPath" IS NOT NULL
ON CONFLICT ("Id") DO NOTHING;
