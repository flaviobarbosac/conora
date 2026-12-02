WITH active_users AS (
  SELECT
    u."Id",
    u."Email",
    u."IsTrainingStudent",
    u."TrialEndsAtUtc",
    u."ComplimentaryAccessIndefinite",
    u."ComplimentaryAccessUntilUtc",
    GREATEST(u."CreatedAt", TIMESTAMPTZ '2026-10-15 00:00:00+00') AS trial_start
  FROM users u
  WHERE u."DeletedAt" IS NULL
),
subs AS (
  SELECT DISTINCT ON (s."UsuarioId")
    s."UsuarioId",
    CASE
      WHEN s."Status" = 'Active' AND s."ExpiresAt" > now() THEN 'Active'
      ELSE 'NotWritable'
    END AS effective
  FROM workspace_subscriptions s
  WHERE s."DeletedAt" IS NULL
  ORDER BY s."UsuarioId", s."ExpiresAt" DESC
),
classified AS (
  SELECT
    CASE
      WHEN s.effective = 'Active' THEN 'Pagantes'
      WHEN a."ComplimentaryAccessIndefinite"
        OR (a."ComplimentaryAccessUntilUtc" IS NOT NULL AND a."ComplimentaryAccessUntilUtc" > now())
        THEN 'Concessão do console'
      WHEN s."UsuarioId" IS NOT NULL THEN 'Plano vencido'
      WHEN now() < COALESCE(
        a."TrialEndsAtUtc",
        a.trial_start + CASE WHEN a."IsTrainingStudent" THEN INTERVAL '90 days' ELSE INTERVAL '7 days' END
      ) THEN 'Degustação'
      WHEN now() < COALESCE(
        a."TrialEndsAtUtc",
        a.trial_start + CASE WHEN a."IsTrainingStudent" THEN INTERVAL '90 days' ELSE INTERVAL '7 days' END
      ) + INTERVAL '10 days' THEN 'Degustação vencida'
      ELSE 'Degustação encerrada'
    END AS status
  FROM active_users a
  LEFT JOIN subs s ON s."UsuarioId" = a."Id"
)
SELECT status, count(*) AS quantidade
FROM classified
GROUP BY status
ORDER BY status;
