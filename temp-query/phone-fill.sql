SELECT count(*) AS usuarios,
       count("Phone") AS com_celular,
       count("Municipio") AS com_municipio,
       count("Uf") AS com_uf
FROM users
WHERE "DeletedAt" IS NULL;
