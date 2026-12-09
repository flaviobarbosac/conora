using System;
using Conora.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Conora.Infrastructure.Persistence.Migrations
{
    [DbContext(typeof(AppDbContext))]
    [Migration("20261209180000_FeedbackThread")]
    public partial class FeedbackThread : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Contexto",
                table: "user_feedbacks",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "user_feedback_messages",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UsuarioId = table.Column<Guid>(type: "uuid", nullable: false),
                    UserFeedbackId = table.Column<Guid>(type: "uuid", nullable: false),
                    Autor = table.Column<int>(type: "integer", nullable: false),
                    Texto = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    AutorUsuarioId = table.Column<Guid>(type: "uuid", nullable: true),
                    AutorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    LidaEm = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_user_feedback_messages", x => x.Id);
                    table.ForeignKey(
                        name: "FK_user_feedback_messages_user_feedbacks_UserFeedbackId",
                        column: x => x.UserFeedbackId,
                        principalTable: "user_feedbacks",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "user_feedback_message_ratings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UsuarioId = table.Column<Guid>(type: "uuid", nullable: false),
                    MessageId = table.Column<Guid>(type: "uuid", nullable: false),
                    Nota = table.Column<int>(type: "integer", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_user_feedback_message_ratings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_user_feedback_message_ratings_user_feedback_messages_MessageId",
                        column: x => x.MessageId,
                        principalTable: "user_feedback_messages",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_user_feedback_messages_UserFeedbackId_CreatedAt",
                table: "user_feedback_messages",
                columns: new[] { "UserFeedbackId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_user_feedback_message_ratings_Message_User",
                table: "user_feedback_message_ratings",
                columns: new[] { "MessageId", "UsuarioId" },
                unique: true,
                filter: "\"DeletedAt\" IS NULL");

            migrationBuilder.Sql(
                """
                INSERT INTO user_feedback_messages (
                    "Id", "UsuarioId", "UserFeedbackId", "Autor", "Texto", "AutorUsuarioId", "AutorNome",
                    "LidaEm", "Version", "CreatedAt", "UpdatedAt", "DeletedAt")
                SELECT gen_random_uuid(), f."UsuarioId", f."Id", 1, f."Comentario", f."UsuarioId", f."UsuarioNome",
                    NULL, 1, f."CreatedAt", f."CreatedAt", NULL
                FROM user_feedbacks f
                WHERE f."DeletedAt" IS NULL
                  AND NOT EXISTS (
                    SELECT 1 FROM user_feedback_messages m WHERE m."UserFeedbackId" = f."Id" AND m."Autor" = 1);

                INSERT INTO user_feedback_messages (
                    "Id", "UsuarioId", "UserFeedbackId", "Autor", "Texto", "AutorUsuarioId", "AutorNome",
                    "LidaEm", "Version", "CreatedAt", "UpdatedAt", "DeletedAt")
                SELECT gen_random_uuid(), f."UsuarioId", f."Id", 2, f."Resposta", f."RespondidoPorUsuarioId",
                    COALESCE(f."RespondidoPorUsuarioNome", 'Suporte'),
                    f."RespostaLidaEm", 1, COALESCE(f."RespondidoEm", f."UpdatedAt"), COALESCE(f."RespondidoEm", f."UpdatedAt"), NULL
                FROM user_feedbacks f
                WHERE f."DeletedAt" IS NULL
                  AND f."Resposta" IS NOT NULL
                  AND NOT EXISTS (
                    SELECT 1 FROM user_feedback_messages m WHERE m."UserFeedbackId" = f."Id" AND m."Autor" = 2);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "user_feedback_message_ratings");
            migrationBuilder.DropTable(name: "user_feedback_messages");
            migrationBuilder.DropColumn(name: "Contexto", table: "user_feedbacks");
        }
    }
}
