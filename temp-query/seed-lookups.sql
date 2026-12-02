\set ON_ERROR_STOP on

SELECT 'accounts' AS kind, "Id"::text, "Name", "Balance"::text
FROM accounts
WHERE "UsuarioId" = '01a19029-09b7-73b6-8994-fa8a61097014' AND "DeletedAt" IS NULL
ORDER BY "Name";

SELECT "Code", "Id", "Name", "Level"::text, "Section"::text
FROM categories
WHERE "UsuarioId" = '01a19029-09b7-73b6-8994-fa8a61097014'
  AND "DeletedAt" IS NULL
  AND "Code" IN (
    'INC_SALARY','ESS_RENT','ESS_MARKET','ESS_SCHOOL','ESS_HEALTH_PLAN',
    'ESS_POWER','ESS_WATER','ESS_INTERNET','ESS_MOBILE','ESS_CONDO',
    'DISC_INSS','DISC_IR','SOC_LEISURE','SOC_RESTAURANT'
  )
ORDER BY "Code";

SELECT "CompetenceYm", "Id", "Mode"
FROM budgets
WHERE "UsuarioId" = '01a19029-09b7-73b6-8994-fa8a61097014'
  AND "DeletedAt" IS NULL
  AND "CompetenceYm" IN ('2026-10','2026-11','2026-12')
ORDER BY "CompetenceYm";
