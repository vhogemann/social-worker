CREATE TABLE IF NOT EXISTS "BackgroundTasks" (
    "Id" uuid PRIMARY KEY,
    "TaskType" character varying(100) NOT NULL,
    "PayloadJson" text NOT NULL DEFAULT '{}',
    "Status" integer NOT NULL DEFAULT 0,
    "Priority" integer NOT NULL DEFAULT 0,
    "AttemptCount" integer NOT NULL DEFAULT 0,
    "MaxAttempts" integer NOT NULL DEFAULT 3,
    "NextAttemptAt" timestamp with time zone NOT NULL DEFAULT now(),
    "LockedUntil" timestamp with time zone NULL,
    "LockedByWorker" character varying(150) NULL,
    "LastError" text NULL,
    "DeduplicationKey" character varying(300) NULL,
    "CreatedAt" timestamp with time zone NOT NULL DEFAULT now(),
    "UpdatedAt" timestamp with time zone NOT NULL DEFAULT now(),
    "CompletedAt" timestamp with time zone NULL
);

CREATE INDEX IF NOT EXISTS "IX_BackgroundTasks_Status_NextAttemptAt" ON "BackgroundTasks" ("Status", "NextAttemptAt");
CREATE INDEX IF NOT EXISTS "IX_BackgroundTasks_LockedUntil" ON "BackgroundTasks" ("LockedUntil");
CREATE INDEX IF NOT EXISTS "IX_BackgroundTasks_TaskType_CreatedAt" ON "BackgroundTasks" ("TaskType", "CreatedAt");
CREATE INDEX IF NOT EXISTS "IX_BackgroundTasks_DeduplicationKey" ON "BackgroundTasks" ("DeduplicationKey");
CREATE UNIQUE INDEX IF NOT EXISTS "IX_BackgroundTasks_Active_DeduplicationKey"
    ON "BackgroundTasks" ("DeduplicationKey")
    WHERE "DeduplicationKey" IS NOT NULL AND "Status" IN (0, 1);

CREATE TABLE IF NOT EXISTS "VideoProjects" (
    "Id" uuid PRIMARY KEY,
    "UserId" uuid NOT NULL,
    "Title" character varying(200) NOT NULL,
    "GoalPrompt" text NULL,
    "AspectRatio" integer NOT NULL DEFAULT 0,
    "FramingMode" integer NOT NULL DEFAULT 0,
    "TargetDurationSeconds" integer NOT NULL DEFAULT 600,
    "Language" character varying(16) NULL,
    "Status" integer NOT NULL DEFAULT 0,
    "StatusMessage" character varying(1000) NULL,
    "ErrorMessage" text NULL,
    "RawVideoPath" character varying(500) NULL,
    "AudioPath" character varying(500) NULL,
    "ProxyVideoPath" character varying(500) NULL,
    "TranscriptPath" character varying(500) NULL,
    "SourceDurationSeconds" double precision NULL,
    "SourceWidth" integer NULL,
    "SourceHeight" integer NULL,
    "SourceFps" double precision NULL,
    "OutputDurationSeconds" double precision NULL,
    "OutputVideoPath" character varying(500) NULL,
    "CurrentRenderJobId" character varying(100) NULL,
    "RenderProgressPercent" integer NOT NULL DEFAULT 0,
    "RenderEncoder" character varying(64) NULL,
    "SilenceIntervalsJson" text NOT NULL DEFAULT '[]',
    "WaveformPeaksJson" text NOT NULL DEFAULT '[]',
    "CurrentEdlJson" text NULL,
    "CurrentEdlRevision" integer NOT NULL DEFAULT 0,
    "TagsJson" text NOT NULL DEFAULT '[]',
    "AgentMessagesJson" text NOT NULL DEFAULT '[]',
    "PendingQuestionsJson" text NOT NULL DEFAULT '[]',
    "CreatedAt" timestamp with time zone NOT NULL DEFAULT now(),
    "UpdatedAt" timestamp with time zone NOT NULL DEFAULT now(),
    "CompletedAt" timestamp with time zone NULL
);

CREATE INDEX IF NOT EXISTS "IX_VideoProjects_UserId_CreatedAt" ON "VideoProjects" ("UserId", "CreatedAt");
CREATE INDEX IF NOT EXISTS "IX_VideoProjects_Status" ON "VideoProjects" ("Status");

CREATE TABLE IF NOT EXISTS "VideoUploadSessions" (
    "Id" uuid PRIMARY KEY,
    "ProjectId" uuid NOT NULL REFERENCES "VideoProjects" ("Id") ON DELETE CASCADE,
    "UserId" uuid NOT NULL,
    "FileName" character varying(255) NOT NULL,
    "ContentType" character varying(100) NULL,
    "TotalSizeBytes" bigint NOT NULL,
    "ChunkSizeBytes" integer NOT NULL,
    "TotalChunks" integer NOT NULL,
    "ReceivedChunksJson" text NOT NULL DEFAULT '[]',
    "Status" integer NOT NULL DEFAULT 0,
    "TempDirectory" character varying(500) NOT NULL,
    "ErrorMessage" text NULL,
    "CreatedAt" timestamp with time zone NOT NULL DEFAULT now(),
    "UpdatedAt" timestamp with time zone NOT NULL DEFAULT now(),
    "ExpiresAt" timestamp with time zone NOT NULL
);

CREATE INDEX IF NOT EXISTS "IX_VideoUploadSessions_ProjectId" ON "VideoUploadSessions" ("ProjectId");
CREATE INDEX IF NOT EXISTS "IX_VideoUploadSessions_Status_ExpiresAt" ON "VideoUploadSessions" ("Status", "ExpiresAt");

CREATE TABLE IF NOT EXISTS "VideoEdlRevisions" (
    "Id" uuid PRIMARY KEY,
    "ProjectId" uuid NOT NULL REFERENCES "VideoProjects" ("Id") ON DELETE CASCADE,
    "RevisionNumber" integer NOT NULL,
    "Author" integer NOT NULL DEFAULT 0,
    "Summary" character varying(500) NULL,
    "EdlJson" text NOT NULL,
    "EstimatedDurationSeconds" double precision NOT NULL DEFAULT 0,
    "CreatedAt" timestamp with time zone NOT NULL DEFAULT now()
);

CREATE UNIQUE INDEX IF NOT EXISTS "IX_VideoEdlRevisions_ProjectId_RevisionNumber"
    ON "VideoEdlRevisions" ("ProjectId", "RevisionNumber");

CREATE TABLE IF NOT EXISTS "VideoVisualAssets" (
    "Id" uuid PRIMARY KEY,
    "ProjectId" uuid NOT NULL REFERENCES "VideoProjects" ("Id") ON DELETE CASCADE,
    "Kind" integer NOT NULL DEFAULT 0,
    "Title" character varying(200) NOT NULL,
    "PromptOrSpecJson" text NULL,
    "FilePath" character varying(500) NOT NULL,
    "Width" integer NOT NULL DEFAULT 0,
    "Height" integer NOT NULL DEFAULT 0,
    "CreatedAt" timestamp with time zone NOT NULL DEFAULT now()
);

CREATE INDEX IF NOT EXISTS "IX_VideoVisualAssets_ProjectId" ON "VideoVisualAssets" ("ProjectId");
