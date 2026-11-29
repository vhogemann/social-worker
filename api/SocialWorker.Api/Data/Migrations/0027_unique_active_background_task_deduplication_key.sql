DELETE FROM "BackgroundTasks"
WHERE "Id" IN (
    SELECT "Id"
    FROM (
        SELECT "Id",
               ROW_NUMBER() OVER (
                   PARTITION BY "DeduplicationKey"
                   ORDER BY "CreatedAt" ASC, "Id" ASC
               ) AS rn
        FROM "BackgroundTasks"
        WHERE "DeduplicationKey" IS NOT NULL
          AND "Status" IN (0, 1)
    ) sub
    WHERE sub.rn > 1
);

CREATE UNIQUE INDEX IF NOT EXISTS "IX_BackgroundTasks_Active_DeduplicationKey"
ON "BackgroundTasks" ("DeduplicationKey")
WHERE "DeduplicationKey" IS NOT NULL AND "Status" IN (0, 1);
