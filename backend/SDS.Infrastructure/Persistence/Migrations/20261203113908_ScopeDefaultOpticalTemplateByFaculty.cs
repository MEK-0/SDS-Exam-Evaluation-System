using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SDS.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ScopeDefaultOpticalTemplateByFaculty : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_OpticalTemplates_IsDefault",
                table: "OpticalTemplates");

            migrationBuilder.CreateIndex(
                name: "IX_OpticalTemplates_FacultyId_Default",
                table: "OpticalTemplates",
                column: "FacultyId",
                unique: true,
                filter: "\"IsDefault\" = TRUE AND \"FacultyId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_OpticalTemplates_IsDefault",
                table: "OpticalTemplates",
                column: "IsDefault",
                unique: true,
                filter: "\"IsDefault\" = TRUE AND \"FacultyId\" IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_OpticalTemplates_FacultyId_Default",
                table: "OpticalTemplates");

            migrationBuilder.DropIndex(
                name: "IX_OpticalTemplates_IsDefault",
                table: "OpticalTemplates");

            migrationBuilder.CreateIndex(
                name: "IX_OpticalTemplates_IsDefault",
                table: "OpticalTemplates",
                column: "IsDefault",
                unique: true,
                filter: "\"IsDefault\" = TRUE");
        }
    }
}
