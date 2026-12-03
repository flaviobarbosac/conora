using System;
using Conora.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Conora.Infrastructure.Persistence.Migrations
{
    [DbContext(typeof(AppDbContext))]
    [Migration("20261203150000_UserMilestoneNotified")]
    public partial class UserMilestoneNotified : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "NotifiedAtUtc",
                table: "user_milestones",
                type: "timestamp with time zone",
                nullable: true);

            // Milestones granted before notices existed are treated as already told: no backlog burst on deploy.
            migrationBuilder.Sql(
                "UPDATE user_milestones SET \"NotifiedAtUtc\" = \"GrantedAt\" WHERE \"NotifiedAtUtc\" IS NULL;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(name: "NotifiedAtUtc", table: "user_milestones");
        }
    }
}
