using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SDS.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class UniqueCourseCodePerTermAndDepartment : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Courses_AcademicYearId_Code",
                table: "Courses");

            migrationBuilder.CreateIndex(
                name: "IX_Courses_AcademicYearId",
                table: "Courses",
                column: "AcademicYearId");

            migrationBuilder.CreateIndex(
                name: "IX_Courses_TermId_DepartmentId_Code",
                table: "Courses",
                columns: new[] { "TermId", "DepartmentId", "Code" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Courses_AcademicYearId",
                table: "Courses");

            migrationBuilder.DropIndex(
                name: "IX_Courses_TermId_DepartmentId_Code",
                table: "Courses");

            migrationBuilder.CreateIndex(
                name: "IX_Courses_AcademicYearId_Code",
                table: "Courses",
                columns: new[] { "AcademicYearId", "Code" },
                unique: true);
        }
    }
}
