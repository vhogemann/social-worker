CREATE TABLE IF NOT EXISTS "VideoProjectVersions" (
    "Id" uuid PRIMARY KEY,
    "ProjectId" uuid NOT NULL REFERENCES "VideoProjects" ("Id") ON DELETE CASCADE,
    "SourceVersionId" uuid NULL REFERENCES "VideoProjectVersions" ("Id") ON DELETE SET NULL,
    "SourceEdlRevision" integer NULL,
    "IsPrimary" boolean NOT NULL DEFAULT false,
    "VersionIndex" integer NOT NULL DEFAULT 1,
    "Title" character varying(200) NOT NULL,
    "Kind" integer NOT NULL DEFAULT 0,
    "GoalPrompt" text NULL,
    "AspectRatio" integer NOT NULL DEFAULT 0,
    "FramingMode" integer NOT NULL DEFAULT 0,
    "TargetDurationSeconds" integer NOT NULL DEFAULT 600,
    "Status" integer NOT NULL DEFAULT 0,
    "StatusMessage" character varying(1000) NULL,
    "ErrorMessage" text NULL,
    "CurrentEdlJson" text NULL,
    "CurrentEdlRevision" integer NOT NULL DEFAULT 0,
    "RenderedEdlRevision" integer NULL,
    "OutputVideoPath" character varying(500) NULL,
    "OutputDurationSeconds" double precision NULL,
    "CurrentRenderJobId" character varying(100) NULL,
    "RenderProgressPercent" integer NOT NULL DEFAULT 0,
    "RenderEncoder" character varying(64) NULL,
    "TagsJson" text NOT NULL DEFAULT '[]',
    "AgentMessagesJson" text NOT NULL DEFAULT '[]',
    "PendingQuestionsJson" text NOT NULL DEFAULT '[]',
    "CreatedAt" timestamp with time zone NOT NULL DEFAULT now(),
    "UpdatedAt" timestamp with time zone NOT NULL DEFAULT now(),
    "CompletedAt" timestamp with time zone NULL
);

CREATE INDEX IF NOT EXISTS "IX_VideoProjectVersions_ProjectId_VersionIndex"
    ON "VideoProjectVersions" ("ProjectId", "VersionIndex");

CREATE UNIQUE INDEX IF NOT EXISTS "IX_VideoProjectVersions_ProjectId_IsPrimary"
    ON "VideoProjectVersions" ("ProjectId")
    WHERE "IsPrimary" = true;

ALTER TABLE "VideoEdlRevisions"
    ADD COLUMN IF NOT EXISTS "VersionId" uuid NULL REFERENCES "VideoProjectVersions" ("Id") ON DELETE CASCADE;

INSERT INTO "VideoProjectVersions" (
    "Id",
    "ProjectId",
    "SourceVersionId",
    "SourceEdlRevision",
    "IsPrimary",
    "VersionIndex",
    "Title",
    "Kind",
    "GoalPrompt",
    "AspectRatio",
    "FramingMode",
    "TargetDurationSeconds",
    "Status",
    "StatusMessage",
    "ErrorMessage",
    "CurrentEdlJson",
    "CurrentEdlRevision",
    "RenderedEdlRevision",
    "OutputVideoPath",
    "OutputDurationSeconds",
    "CurrentRenderJobId",
    "RenderProgressPercent",
    "RenderEncoder",
    "TagsJson",
    "AgentMessagesJson",
    "PendingQuestionsJson",
    "CreatedAt",
    "UpdatedAt",
    "CompletedAt"
)
SELECT
    p."Id",
    p."Id",
    NULL,
    NULL,
    true,
    1,
    'Main Edit',
    0,
    p."GoalPrompt",
    p."AspectRatio",
    p."FramingMode",
    p."TargetDurationSeconds",
    CASE p."Status"
        WHEN 3 THEN 1
        WHEN 4 THEN 2
        WHEN 5 THEN 3
        WHEN 6 THEN 4
        WHEN 7 THEN 5
        ELSE CASE WHEN p."CurrentEdlJson" IS NOT NULL THEN 2 ELSE 0 END
    END,
    p."StatusMessage",
    p."ErrorMessage",
    p."CurrentEdlJson",
    p."CurrentEdlRevision",
    CASE WHEN p."OutputVideoPath" IS NOT NULL AND p."CurrentEdlRevision" > 0 THEN p."CurrentEdlRevision" ELSE NULL END,
    p."OutputVideoPath",
    p."OutputDurationSeconds",
    p."CurrentRenderJobId",
    p."RenderProgressPercent",
    p."RenderEncoder",
    p."TagsJson",
    p."AgentMessagesJson",
    p."PendingQuestionsJson",
    p."CreatedAt",
    p."UpdatedAt",
    p."CompletedAt"
FROM "VideoProjects" p
ON CONFLICT ("Id") DO NOTHING;

UPDATE "VideoEdlRevisions"
SET "VersionId" = "ProjectId"
WHERE "VersionId" IS NULL;

DROP INDEX IF EXISTS "IX_VideoEdlRevisions_ProjectId_RevisionNumber";

CREATE INDEX IF NOT EXISTS "IX_VideoEdlRevisions_ProjectId"
    ON "VideoEdlRevisions" ("ProjectId");

CREATE UNIQUE INDEX IF NOT EXISTS "IX_VideoEdlRevisions_VersionId_RevisionNumber"
    ON "VideoEdlRevisions" ("VersionId", "RevisionNumber")
    WHERE "VersionId" IS NOT NULL;
