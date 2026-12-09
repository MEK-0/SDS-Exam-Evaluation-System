using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SDS.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddAssessmentPlanGroups : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "FinalGroupWeight",
                table: "CourseAssessmentPlanVersions",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "FinalSubWeight",
                table: "CourseAssessmentPlanVersions",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "HomeworkGroup",
                table: "CourseAssessmentPlanVersions",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "HomeworkSubWeight",
                table: "CourseAssessmentPlanVersions",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "MidtermGroupWeight",
                table: "CourseAssessmentPlanVersions",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "MidtermSubWeight",
                table: "CourseAssessmentPlanVersions",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PracticeGroup",
                table: "CourseAssessmentPlanVersions",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PracticeSubWeight",
                table: "CourseAssessmentPlanVersions",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ProjectGroup",
                table: "CourseAssessmentPlanVersions",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ProjectSubWeight",
                table: "CourseAssessmentPlanVersions",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "QuizGroup",
                table: "CourseAssessmentPlanVersions",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "QuizSubWeight",
                table: "CourseAssessmentPlanVersions",
                type: "integer",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "FinalGroupWeight",
                table: "CourseAssessmentPlanVersions");

            migrationBuilder.DropColumn(
                name: "FinalSubWeight",
                table: "CourseAssessmentPlanVersions");

            migrationBuilder.DropColumn(
                name: "HomeworkGroup",
                table: "CourseAssessmentPlanVersions");

            migrationBuilder.DropColumn(
                name: "HomeworkSubWeight",
                table: "CourseAssessmentPlanVersions");

            migrationBuilder.DropColumn(
                name: "MidtermGroupWeight",
                table: "CourseAssessmentPlanVersions");

            migrationBuilder.DropColumn(
                name: "MidtermSubWeight",
                table: "CourseAssessmentPlanVersions");

            migrationBuilder.DropColumn(
                name: "PracticeGroup",
                table: "CourseAssessmentPlanVersions");

            migrationBuilder.DropColumn(
                name: "PracticeSubWeight",
                table: "CourseAssessmentPlanVersions");

            migrationBuilder.DropColumn(
                name: "ProjectGroup",
                table: "CourseAssessmentPlanVersions");

            migrationBuilder.DropColumn(
                name: "ProjectSubWeight",
                table: "CourseAssessmentPlanVersions");

            migrationBuilder.DropColumn(
                name: "QuizGroup",
                table: "CourseAssessmentPlanVersions");

            migrationBuilder.DropColumn(
                name: "QuizSubWeight",
                table: "CourseAssessmentPlanVersions");
        }
    }
}
