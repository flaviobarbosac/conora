\set ON_ERROR_STOP on

-- Seed Q4/2026: planned + realized for flaviobarbosa.vix@gmail.com
-- 4 categories > 100k; remaining seeded categories < 100k

DO $$
DECLARE
  uid uuid := '01a19029-09b7-73b6-8994-fa8a61097014';
  acc uuid := '01a19029-6772-755a-bf43-6a2e68992558';
  ym text;
  bid uuid;
  now_ts timestamptz := NOW() AT TIME ZONE 'utc';
  day_ts timestamptz;
  cat_code text;
  cat_id uuid;
  planned numeric(18,2);
  actual numeric(18,2);
  etype text;
  eday int;
  income_delta numeric(18,2) := 0;
BEGIN
  -- Idempotent: remove previous seed entries for this user
  DELETE FROM entries
  WHERE "UsuarioId" = uid
    AND "ImportHash" LIKE 'seed-q4-2026-%';

  FOREACH ym IN ARRAY ARRAY['2026-10','2026-11','2026-12']
  LOOP
    -- Budget header
    SELECT "Id" INTO bid
    FROM budgets
    WHERE "UsuarioId" = uid AND "CompetenceYm" = ym AND "DeletedAt" IS NULL;

    IF bid IS NULL THEN
      bid := gen_random_uuid();
      INSERT INTO budgets (
        "Id", "UsuarioId", "CompetenceYm", "Mode",
        "Version", "CreatedAt", "UpdatedAt", "DeletedAt"
      ) VALUES (
        bid, uid, ym, 'Detailed',
        0, now_ts, now_ts, NULL
      );
    ELSE
      UPDATE budgets SET "Mode" = 'Detailed', "UpdatedAt" = now_ts WHERE "Id" = bid;
    END IF;

    day_ts := (ym || '-15')::timestamptz;

    -- Categories: code, planned, actual, entry type, expense day
    FOR cat_code, planned, actual, etype, eday IN
      SELECT * FROM (VALUES
        -- above 100k
        ('INC_SALARY',      150000.00, 148500.00, 'Income',  NULL::int),
        ('ESS_RENT',        120000.00, 120000.00, 'Expense', 5),
        ('ESS_MARKET',      110000.00, 112350.00, 'Expense', 10),
        ('ESS_SCHOOL',      105000.00, 105000.00, 'Expense', 8),
        -- below 100k
        ('ESS_HEALTH_PLAN',  80000.00,  80000.00, 'Expense', 12),
        ('ESS_CONDO',        45000.00,  45000.00, 'Expense', 10),
        ('DISC_INSS',        35000.00,  34800.00, 'Expense', NULL),
        ('DISC_IR',          28000.00,  27500.00, 'Expense', NULL),
        ('ESS_POWER',        25000.00,  26100.00, 'Expense', 15),
        ('SOC_RESTAURANT',   22000.00,  19850.00, 'Expense', NULL),
        ('SOC_LEISURE',      18000.00,  17200.00, 'Expense', NULL),
        ('ESS_WATER',        15000.00,  14800.00, 'Expense', 15),
        ('ESS_INTERNET',     12000.00,  12000.00, 'Expense', 20),
        ('ESS_MOBILE',        8000.00,   7900.00, 'Expense', 20)
      ) AS t(code, p, a, typ, d)
    LOOP
      SELECT "Id" INTO cat_id
      FROM categories
      WHERE "UsuarioId" = uid AND "Code" = cat_code AND "DeletedAt" IS NULL;

      IF cat_id IS NULL THEN
        RAISE EXCEPTION 'Category % not found for user', cat_code;
      END IF;

      -- Upsert budget line
      INSERT INTO budget_lines (
        "Id", "UsuarioId", "BudgetId", "CategoryId", "PlannedAmount", "ExpenseDay",
        "Version", "CreatedAt", "UpdatedAt", "DeletedAt"
      ) VALUES (
        gen_random_uuid(), uid, bid, cat_id, planned, eday,
        0, now_ts, now_ts, NULL
      )
      ON CONFLICT ("BudgetId", "CategoryId") WHERE ("DeletedAt" IS NULL)
      DO UPDATE SET
        "PlannedAmount" = EXCLUDED."PlannedAmount",
        "ExpenseDay" = EXCLUDED."ExpenseDay",
        "UpdatedAt" = now_ts,
        "DeletedAt" = NULL;

      -- Realized entry
      INSERT INTO entries (
        "Id", "UsuarioId", "Type", "Amount", "OccurredAt", "CompetenceYm",
        "AccountId", "ContraAccountId", "CategoryId", "IncomeSourceId",
        "CreditCardId", "LifeProjectId", "MemberId",
        "Description", "RecurrenceKey", "InstallmentNumber", "InstallmentCount",
        "ImportHash", "Version", "CreatedAt", "UpdatedAt", "DeletedAt"
      ) VALUES (
        gen_random_uuid(), uid, etype, actual, day_ts, ym,
        acc, NULL, cat_id, NULL,
        NULL, NULL, NULL,
        'Seed Q4 2026 · ' || cat_code, NULL, NULL, NULL,
        'seed-q4-2026-' || ym || '-' || cat_code,
        0, now_ts, now_ts, NULL
      );

      IF etype = 'Income' THEN
        income_delta := income_delta + actual;
      ELSE
        income_delta := income_delta - actual;
      END IF;
    END LOOP;
  END LOOP;

  UPDATE accounts
  SET "Balance" = "Balance" + income_delta,
      "UpdatedAt" = now_ts
  WHERE "Id" = acc;
END $$;

-- Report what was inserted
SELECT b."CompetenceYm",
       c."Code",
       c."Name",
       bl."PlannedAmount" AS orcado,
       e."Amount" AS realizado,
       e."Type" AS tipo,
       CASE WHEN bl."PlannedAmount" > 100000 THEN 'acima_100k' ELSE 'abaixo_100k' END AS faixa
FROM budgets b
JOIN budget_lines bl ON bl."BudgetId" = b."Id" AND bl."DeletedAt" IS NULL
JOIN categories c ON c."Id" = bl."CategoryId"
JOIN entries e ON e."UsuarioId" = b."UsuarioId"
  AND e."CompetenceYm" = b."CompetenceYm"
  AND e."CategoryId" = bl."CategoryId"
  AND e."ImportHash" LIKE 'seed-q4-2026-%'
  AND e."DeletedAt" IS NULL
WHERE b."UsuarioId" = '01a19029-09b7-73b6-8994-fa8a61097014'
  AND b."CompetenceYm" IN ('2026-10','2026-11','2026-12')
  AND b."DeletedAt" IS NULL
ORDER BY b."CompetenceYm", faixa DESC, bl."PlannedAmount" DESC;

SELECT "Name", "Balance" FROM accounts WHERE "Id" = '01a19029-6772-755a-bf43-6a2e68992558';
