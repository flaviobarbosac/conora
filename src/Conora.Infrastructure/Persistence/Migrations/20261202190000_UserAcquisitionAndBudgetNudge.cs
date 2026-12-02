using System;
using Conora.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Conora.Infrastructure.Persistence.Migrations
{
    [DbContext(typeof(AppDbContext))]
    [Migration("20261202190000_UserAcquisitionAndBudgetNudge")]
    public partial class UserAcquisitionAndBudgetNudge : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "AcquisitionChannel",
                table: "users",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AcquisitionDetail",
                table: "users",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "AcquisitionCapturedAtUtc",
                table: "users",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "BudgetNudgeDay1SentAtUtc",
                table: "users",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "BudgetNudgeDay3SentAtUtc",
                table: "users",
                type: "timestamp with time zone",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(name: "AcquisitionChannel", table: "users");
            migrationBuilder.DropColumn(name: "AcquisitionDetail", table: "users");
            migrationBuilder.DropColumn(name: "AcquisitionCapturedAtUtc", table: "users");
            migrationBuilder.DropColumn(name: "BudgetNudgeDay1SentAtUtc", table: "users");
            migrationBuilder.DropColumn(name: "BudgetNudgeDay3SentAtUtc", table: "users");
        }
    }
}
