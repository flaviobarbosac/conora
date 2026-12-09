using Conora.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Conora.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Idempotent copy of legacy feedback rows into the thread tables.
    /// Does not update or delete user_feedbacks. Safe to run after FeedbackThread.
    /// </summary>
    [DbContext(typeof(AppDbContext))]
    [Migration("20261209223000_FeedbackThreadBackfill")]
    public partial class FeedbackThreadBackfill : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                INSERT INTO user_feedback_messages (
                    "Id", "UsuarioId", "UserFeedbackId", "Autor", "Texto", "AutorUsuarioId", "AutorNome",
                    "LidaEm", "LidoPorUsuarioId", "LidoPorUsuarioNome",
                    "Version", "CreatedAt", "UpdatedAt", "DeletedAt")
                SELECT gen_random_uuid(), f."UsuarioId", f."Id", 1, f."Comentario", f."UsuarioId", f."UsuarioNome",
                    CASE WHEN f."LidoEm" IS NOT NULL AND f."CreatedAt" <= f."LidoEm" THEN f."LidoEm" ELSE NULL END,
                    CASE WHEN f."LidoEm" IS NOT NULL AND f."CreatedAt" <= f."LidoEm" THEN f."LidoPorUsuarioId" ELSE NULL END,
                    CASE WHEN f."LidoEm" IS NOT NULL AND f."CreatedAt" <= f."LidoEm" THEN f."LidoPorUsuarioNome" ELSE NULL END,
                    1, f."CreatedAt", f."CreatedAt", f."DeletedAt"
                FROM user_feedbacks f
                WHERE NOT EXISTS (
                    SELECT 1 FROM user_feedback_messages m
                    WHERE m."UserFeedbackId" = f."Id" AND m."Autor" = 1);

                INSERT INTO user_feedback_messages (
                    "Id", "UsuarioId", "UserFeedbackId", "Autor", "Texto", "AutorUsuarioId", "AutorNome",
                    "LidaEm", "LidoPorUsuarioId", "LidoPorUsuarioNome",
                    "Version", "CreatedAt", "UpdatedAt", "DeletedAt")
                SELECT gen_random_uuid(), f."UsuarioId", f."Id", 2, f."Resposta", f."RespondidoPorUsuarioId",
                    COALESCE(NULLIF(btrim(f."RespondidoPorUsuarioNome"), ''), 'Suporte'),
                    f."RespostaLidaEm",
                    CASE WHEN f."RespostaLidaEm" IS NOT NULL THEN f."UsuarioId" ELSE NULL END,
                    CASE WHEN f."RespostaLidaEm" IS NOT NULL THEN f."UsuarioNome" ELSE NULL END,
                    1, COALESCE(f."RespondidoEm", f."UpdatedAt"), COALESCE(f."RespondidoEm", f."UpdatedAt"), f."DeletedAt"
                FROM user_feedbacks f
                WHERE f."Resposta" IS NOT NULL
                  AND btrim(f."Resposta") <> ''
                  AND NOT EXISTS (
                    SELECT 1 FROM user_feedback_messages m
                    WHERE m."UserFeedbackId" = f."Id" AND m."Autor" = 2);

                UPDATE user_feedback_messages m
                SET "LidoPorUsuarioId" = f."LidoPorUsuarioId",
                    "LidoPorUsuarioNome" = f."LidoPorUsuarioNome",
                    "LidaEm" = f."LidoEm"
                FROM user_feedbacks f
                WHERE m."UserFeedbackId" = f."Id"
                  AND m."Autor" = 1
                  AND m."LidaEm" IS NULL
                  AND f."LidoEm" IS NOT NULL
                  AND m."CreatedAt" <= f."LidoEm";

                UPDATE user_feedback_messages m
                SET "LidoPorUsuarioId" = f."UsuarioId",
                    "LidoPorUsuarioNome" = f."UsuarioNome"
                FROM user_feedbacks f
                WHERE m."UserFeedbackId" = f."Id"
                  AND m."Autor" = 2
                  AND m."LidaEm" IS NOT NULL
                  AND m."LidoPorUsuarioNome" IS NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Data copy only. Down does not delete messages: the thread rows stay.
        }
    }
}
