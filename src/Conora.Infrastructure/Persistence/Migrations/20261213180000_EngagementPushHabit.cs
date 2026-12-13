using System;
using Conora.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Conora.Infrastructure.Persistence.Migrations
{
    [DbContext(typeof(AppDbContext))]
    [Migration("20261213180000_EngagementPushHabit")]
    public partial class EngagementPushHabit : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "TimeZoneId",
                table: "users",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "LastOpenedAtUtc",
                table: "users",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "DailyReminderHour",
                table: "users",
                type: "integer",
                nullable: false,
                defaultValue: 18);

            migrationBuilder.AddColumn<bool>(
                name: "PushDailyReminderEnabled",
                table: "users",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "PushSummariesEnabled",
                table: "users",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "PushTipsEnabled",
                table: "users",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "PushNewsEnabled",
                table: "users",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "RestartFromUtc",
                table: "users",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PriorTrackingAnswer",
                table: "users",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "PushPermissionExplained",
                table: "users",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTime>(
                name: "DailyReminderSnoozeUntilUtc",
                table: "users",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "engagement_dispatches",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UsuarioId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<int>(type: "integer", nullable: false),
                    VariantKey = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    JourneyStep = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    SentAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Channel = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Action = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    ActionAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table => table.PrimaryKey("PK_engagement_dispatches", x => x.Id));

            migrationBuilder.CreateIndex(
                name: "IX_engagement_dispatches_UsuarioId_SentAtUtc",
                table: "engagement_dispatches",
                columns: new[] { "UsuarioId", "SentAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_engagement_dispatches_UsuarioId_Kind_SentAtUtc",
                table: "engagement_dispatches",
                columns: new[] { "UsuarioId", "Kind", "SentAtUtc" });

            migrationBuilder.CreateTable(
                name: "day_zero_marks",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UsuarioId = table.Column<Guid>(type: "uuid", nullable: false),
                    LocalDate = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    MarkedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<long>(type: "bigint", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    DeletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table => table.PrimaryKey("PK_day_zero_marks", x => x.Id));

            migrationBuilder.CreateIndex(
                name: "IX_day_zero_marks_User_Date",
                table: "day_zero_marks",
                columns: new[] { "UsuarioId", "LocalDate" },
                unique: true,
                filter: "\"DeletedAt\" IS NULL");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "engagement_dispatches");
            migrationBuilder.DropTable(name: "day_zero_marks");
            migrationBuilder.DropColumn(name: "TimeZoneId", table: "users");
            migrationBuilder.DropColumn(name: "LastOpenedAtUtc", table: "users");
            migrationBuilder.DropColumn(name: "DailyReminderHour", table: "users");
            migrationBuilder.DropColumn(name: "PushDailyReminderEnabled", table: "users");
            migrationBuilder.DropColumn(name: "PushSummariesEnabled", table: "users");
            migrationBuilder.DropColumn(name: "PushTipsEnabled", table: "users");
            migrationBuilder.DropColumn(name: "PushNewsEnabled", table: "users");
            migrationBuilder.DropColumn(name: "RestartFromUtc", table: "users");
            migrationBuilder.DropColumn(name: "PriorTrackingAnswer", table: "users");
            migrationBuilder.DropColumn(name: "PushPermissionExplained", table: "users");
            migrationBuilder.DropColumn(name: "DailyReminderSnoozeUntilUtc", table: "users");
        }
    }
}
