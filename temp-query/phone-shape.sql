SELECT length(regexp_replace("Phone", '\D', '', 'g')) AS digitos,
       left(regexp_replace("Phone", '\D', '', 'g'), 2) AS inicio,
       count(*) AS quantidade
FROM users
WHERE "DeletedAt" IS NULL AND "Phone" IS NOT NULL AND "Phone" <> ''
GROUP BY 1, 2;
