ALTER TABLE import_batches ADD COLUMN IF NOT EXISTS "CompetenceYm" character varying(7) NOT NULL DEFAULT '';
ALTER TABLE import_batches ADD COLUMN IF NOT EXISTS "AccountId" uuid NULL;
ALTER TABLE import_batches ADD COLUMN IF NOT EXISTS "DetectedBankCode" character varying(3) NULL;
ALTER TABLE import_batches ADD COLUMN IF NOT EXISTS "DetectedAgency" character varying(20) NULL;
ALTER TABLE import_batches ADD COLUMN IF NOT EXISTS "DetectedAccountNumber" character varying(20) NULL;
ALTER TABLE import_batches ADD COLUMN IF NOT EXISTS "DetectedCheckDigit" character varying(3) NULL;
CREATE INDEX IF NOT EXISTS "IX_import_batches_UsuarioId_CompetenceYm_Status" ON import_batches ("UsuarioId", "CompetenceYm", "Status");
ALTER TABLE import_preview_rows ADD COLUMN IF NOT EXISTS "RowStatus" character varying(20) NOT NULL DEFAULT 'Pending';
ALTER TABLE import_preview_rows ADD COLUMN IF NOT EXISTS "SuggestedCategoryId" uuid NULL;
ALTER TABLE import_preview_rows ADD COLUMN IF NOT EXISTS "EntryId" uuid NULL;
ALTER TABLE import_preview_rows ADD COLUMN IF NOT EXISTS "SortIndex" integer NOT NULL DEFAULT 0;
UPDATE import_preview_rows SET "RowStatus" = CASE WHEN "WillImport" THEN 'Pending' ELSE 'Ignored' END;
CREATE INDEX IF NOT EXISTS "IX_import_preview_rows_BatchId_RowStatus_SortIndex" ON import_preview_rows ("BatchId", "RowStatus", "SortIndex");
INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
SELECT '20261115010000_ImportStatementClassify', '10.0.0'
WHERE NOT EXISTS (SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261115010000_ImportStatementClassify');
