using System;
using Conora.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Conora.Infrastructure.Persistence.Migrations
{
    [DbContext(typeof(AppDbContext))]
    [Migration("20261130122000_MonthResultAnchor")]
    public partial class MonthResultAnchor : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "month_result_anchors",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UsuarioId = table.Column<Guid>(type: "uuid", nullable: false),
                    CompetenceYm = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: false),
                    Scope = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_month_result_anchors", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_month_result_anchors_Usuario_Scope_Competence",
                table: "month_result_anchors",
                columns: new[] { "UsuarioId", "Scope", "CompetenceYm" },
                unique: true,
                filter: "\"DeletedAt\" IS NULL");

            // One-shot. Stores each month's final balance from 2026-09.
            // The next month reads that row as its reference. It is not an opening balance.
            // November is stored only when the month is closed, which is December's reference.
            // Entries are not updated.
            migrationBuilder.Sql(
                """
                CREATE TABLE IF NOT EXISTS month_result_anchor_backfill (
                    "Id" character varying(64) NOT NULL,
                    "AppliedAt" timestamp with time zone NOT NULL,
                    CONSTRAINT "PK_month_result_anchor_backfill" PRIMARY KEY ("Id")
                );

                WITH claim AS (
                    INSERT INTO month_result_anchor_backfill ("Id", "AppliedAt")
                    VALUES ('20261130122000', timezone('utc', now()))
                    ON CONFLICT ("Id") DO NOTHING
                    RETURNING "Id"
                ),
                viewers AS (
                    SELECT "Id" AS viewer
                    FROM users
                    WHERE "DeletedAt" IS NULL
                ),
                scope_members AS (
                    SELECT viewer, viewer AS member, 'Personal'::varchar(16) AS scope
                    FROM viewers
                    UNION ALL
                    SELECT v.viewer, v.viewer, 'Family'::varchar(16)
                    FROM viewers v
                    WHERE NOT EXISTS (
                        SELECT 1 FROM family_group_members m
                        WHERE m."UsuarioId" = v.viewer AND m."DeletedAt" IS NULL
                    )
                    UNION ALL
                    SELECT v.viewer, peer."UsuarioId", 'Family'::varchar(16)
                    FROM viewers v
                    JOIN family_group_members selfm
                      ON selfm."UsuarioId" = v.viewer AND selfm."DeletedAt" IS NULL
                    JOIN family_group_members peer
                      ON peer."FamilyGroupId" = selfm."FamilyGroupId" AND peer."DeletedAt" IS NULL
                ),
                closed_nov AS (
                    SELECT "UsuarioId" AS viewer
                    FROM month_locks
                    WHERE "CompetenceYm" = '2026-11'
                      AND "IsClosed"
                      AND "DeletedAt" IS NULL
                ),
                entry_bits AS (
                    SELECT e."UsuarioId" AS member,
                           e."CompetenceYm" AS ym,
                           CASE
                               WHEN e."Type" = 'Income'
                                AND c."Id" IS NOT NULL
                                AND c."DeletedAt" IS NULL
                                AND c."Level" = 'Analytical'
                                AND c."IsPendingReview" = FALSE
                                AND c."Section" = 'Income'
                               THEN e."Amount" ELSE 0
                           END AS categorized_income,
                           CASE
                               WHEN e."Type" = 'Income' AND e."CategoryId" IS NULL
                               THEN e."Amount" ELSE 0
                           END AS open_income,
                           CASE
                               WHEN e."Type" IN ('Income', 'Expense', 'Contribution', 'ProjectContribution')
                                AND c."DeletedAt" IS NULL
                                AND c."Level" = 'Analytical'
                                AND c."IsPendingReview" = FALSE
                                AND c."Section" = 'Discount'
                               THEN e."Amount" ELSE 0
                           END AS discount,
                           CASE
                               WHEN e."Type" IN ('Income', 'Expense', 'Contribution', 'ProjectContribution')
                                AND c."DeletedAt" IS NULL
                                AND c."Level" = 'Analytical'
                                AND c."IsPendingReview" = FALSE
                                AND c."Section" = 'LifeProject'
                               THEN e."Amount" ELSE 0
                           END AS life,
                           CASE
                               WHEN e."Type" IN ('Income', 'Expense', 'Contribution', 'ProjectContribution')
                                AND c."DeletedAt" IS NULL
                                AND c."Level" = 'Analytical'
                                AND c."IsPendingReview" = FALSE
                                AND c."Section" = 'Essential'
                               THEN e."Amount" ELSE 0
                           END AS essential,
                           CASE
                               WHEN e."Type" IN ('Income', 'Expense', 'Contribution', 'ProjectContribution')
                                AND c."DeletedAt" IS NULL
                                AND c."Level" = 'Analytical'
                                AND c."IsPendingReview" = FALSE
                                AND c."Section" = 'Social'
                               THEN e."Amount" ELSE 0
                           END AS social
                    FROM entries e
                    LEFT JOIN categories c ON c."Id" = e."CategoryId"
                    WHERE e."DeletedAt" IS NULL
                      AND e."CompetenceYm" IN ('2026-09', '2026-10', '2026-11')
                ),
                card_bits AS (
                    SELECT p."UsuarioId" AS member,
                           to_char((to_date(p."FirstInvoiceYm" || '-01', 'YYYY-MM-DD') + make_interval(months => gs.i))::date, 'YYYY-MM') AS ym,
                           0::numeric AS categorized_income,
                           0::numeric AS open_income,
                           CASE WHEN c."Section" = 'Discount' THEN
                               CASE WHEN gs.i = p."Installments" - 1
                                    THEN p."Amount" - round(p."Amount" / p."Installments", 2) * (p."Installments" - 1)
                                    ELSE round(p."Amount" / p."Installments", 2) END
                               ELSE 0 END AS discount,
                           CASE WHEN c."Section" = 'LifeProject' THEN
                               CASE WHEN gs.i = p."Installments" - 1
                                    THEN p."Amount" - round(p."Amount" / p."Installments", 2) * (p."Installments" - 1)
                                    ELSE round(p."Amount" / p."Installments", 2) END
                               ELSE 0 END AS life,
                           CASE WHEN c."Section" = 'Essential' THEN
                               CASE WHEN gs.i = p."Installments" - 1
                                    THEN p."Amount" - round(p."Amount" / p."Installments", 2) * (p."Installments" - 1)
                                    ELSE round(p."Amount" / p."Installments", 2) END
                               ELSE 0 END AS essential,
                           CASE WHEN c."Section" = 'Social' THEN
                               CASE WHEN gs.i = p."Installments" - 1
                                    THEN p."Amount" - round(p."Amount" / p."Installments", 2) * (p."Installments" - 1)
                                    ELSE round(p."Amount" / p."Installments", 2) END
                               ELSE 0 END AS social
                    FROM card_purchases p
                    JOIN categories c ON c."Id" = p."CategoryId"
                    CROSS JOIN LATERAL generate_series(0, p."Installments" - 1) AS gs(i)
                    WHERE p."DeletedAt" IS NULL
                      AND c."DeletedAt" IS NULL
                      AND c."Level" = 'Analytical'
                      AND c."IsPendingReview" = FALSE
                      AND p."Installments" BETWEEN 1 AND 60
                      AND c."Section" IN ('Discount', 'LifeProject', 'Essential', 'Social')
                ),
                bits AS (
                    SELECT * FROM entry_bits
                    UNION ALL
                    SELECT * FROM card_bits
                ),
                computed AS (
                    SELECT s.viewer,
                           s.scope,
                           b.ym,
                           round(
                               SUM(b.categorized_income)
                               + SUM(CASE WHEN s.member = s.viewer THEN b.open_income ELSE 0 END)
                               - SUM(b.discount) - SUM(b.life) - SUM(b.essential) - SUM(b.social),
                               2) AS amount
                    FROM scope_members s
                    JOIN bits b ON b.member = s.member
                    WHERE b.ym IN ('2026-09', '2026-10', '2026-11')
                    GROUP BY s.viewer, s.scope, b.ym
                ),
                finals AS (
                    SELECT viewer, scope, ym, amount
                    FROM computed
                    WHERE ym IN ('2026-09', '2026-10', '2026-11')
                    UNION ALL
                    SELECT DISTINCT s.viewer, s.scope, '2026-11', 0::numeric
                    FROM scope_members s
                    JOIN closed_nov c ON c.viewer = s.viewer
                    WHERE NOT EXISTS (
                        SELECT 1 FROM computed x
                        WHERE x.viewer = s.viewer AND x.scope = s.scope AND x.ym = '2026-11'
                    )
                )
                INSERT INTO month_result_anchors (
                    "Id", "UsuarioId", "CompetenceYm", "Scope", "Amount", "Version", "CreatedAt", "UpdatedAt", "DeletedAt")
                SELECT gen_random_uuid(),
                       f.viewer,
                       f.ym,
                       f.scope,
                       f.amount,
                       0,
                       timezone('utc', now()),
                       timezone('utc', now()),
                       NULL
                FROM finals f
                WHERE EXISTS (SELECT 1 FROM claim)
                  AND NOT EXISTS (
                      SELECT 1 FROM month_result_anchors a
                      WHERE a."UsuarioId" = f.viewer
                        AND a."Scope" = f.scope
                        AND a."CompetenceYm" = f.ym
                        AND a."DeletedAt" IS NULL
                  );
                """);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TABLE IF EXISTS month_result_anchor_backfill;");
            migrationBuilder.DropTable(name: "month_result_anchors");
        }
    }
}
