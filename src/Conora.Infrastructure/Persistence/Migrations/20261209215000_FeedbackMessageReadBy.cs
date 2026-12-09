using System;
using Conora.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Conora.Infrastructure.Persistence.Migrations
{
    [DbContext(typeof(AppDbContext))]
    [Migration("20261209215000_FeedbackMessageReadBy")]
    public partial class FeedbackMessageReadBy : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "LidoPorUsuarioId",
                table: "user_feedback_messages",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LidoPorUsuarioNome",
                table: "user_feedback_messages",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.Sql(
                """
                UPDATE user_feedback_messages m
                SET "LidoPorUsuarioId" = f."LidoPorUsuarioId",
                    "LidoPorUsuarioNome" = f."LidoPorUsuarioNome",
                    "LidaEm" = f."LidoEm"
                FROM user_feedbacks f
                WHERE m."UserFeedbackId" = f."Id"
                  AND m."Autor" = 1
                  AND m."DeletedAt" IS NULL
                  AND m."LidaEm" IS NULL
                  AND f."LidoEm" IS NOT NULL
                  AND m."CreatedAt" <= f."LidoEm";

                UPDATE user_feedback_messages m
                SET "LidoPorUsuarioId" = f."UsuarioId",
                    "LidoPorUsuarioNome" = f."UsuarioNome"
                FROM user_feedbacks f
                WHERE m."UserFeedbackId" = f."Id"
                  AND m."Autor" = 2
                  AND m."DeletedAt" IS NULL
                  AND m."LidaEm" IS NOT NULL
                  AND m."LidoPorUsuarioNome" IS NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(name: "LidoPorUsuarioNome", table: "user_feedback_messages");
            migrationBuilder.DropColumn(name: "LidoPorUsuarioId", table: "user_feedback_messages");
        }
    }
}
