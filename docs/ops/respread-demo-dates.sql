-- One-off: spread the 40 seeded claims over the last 30 days on a database that was seeded
-- before Day 7 (the seeder only runs on an empty database). Safe to run twice.
-- Same formula as ClaimsSeed.cs: index = claim number - 1000.
BEGIN;

UPDATE claims.claims c
SET "CreatedAt" = now() - make_interval(days => (i % 30), hours => ((i * 5) % 20)),
    "UpdatedAt" = now() - make_interval(days => (i % 30), hours => ((i * 5) % 20)) + interval '2 hours'
FROM (SELECT "Id", (substring("ClaimNumber" from 10)::int - 1000) AS i
      FROM claims.claims
      WHERE "ClaimNumber" ~ '^CLM-2026-[0-9]{5}$'
        AND substring("ClaimNumber" from 10)::int BETWEEN 1000 AND 1039) s
WHERE c."Id" = s."Id" AND c."SourceDocumentId" IS NULL;

UPDATE claims.claim_status_history h
SET "ChangedAt" = c."CreatedAt"
    + CASE WHEN h."FromStatus" IS NULL THEN interval '0'
           WHEN h."FromStatus" = 'Submitted' THEN interval '1 hour'
           ELSE interval '2 hours' END
FROM claims.claims c
WHERE h."ClaimId" = c."Id" AND h."ChangedBy" = 'seed' AND c."SourceDocumentId" IS NULL;

-- check: expect about 30 distinct days
SELECT count(DISTINCT "CreatedAt"::date) AS days, min("CreatedAt")::date AS first_day, max("CreatedAt")::date AS last_day
FROM claims.claims WHERE "SourceDocumentId" IS NULL;

COMMIT;
