using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SDS.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSystemAdminRole : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_RoleAssignments_UserId",
                table: "RoleAssignments");

            migrationBuilder.CreateIndex(
                name: "IX_RoleAssignments_UserId_SystemAdmin",
                table: "RoleAssignments",
                column: "UserId",
                unique: true,
                filter: "\"Role\" = 'SystemAdmin'");

            migrationBuilder.AddCheckConstraint(
                name: "CK_RoleAssignments_SystemAdminUnscoped",
                table: "RoleAssignments",
                sql: "\"Role\" <> 'SystemAdmin' OR (\"FacultyId\" IS NULL AND \"DepartmentId\" IS NULL)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_RoleAssignments_UserId_SystemAdmin",
                table: "RoleAssignments");

            migrationBuilder.DropCheckConstraint(
                name: "CK_RoleAssignments_SystemAdminUnscoped",
                table: "RoleAssignments");

            migrationBuilder.CreateIndex(
                name: "IX_RoleAssignments_UserId",
                table: "RoleAssignments",
                column: "UserId");
        }
    }
}
