using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SDS.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCourseAssessmentPlans : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "AssessmentPlanVersionId",
                table: "TermResults",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "HomeworkScore",
                table: "TermResults",
                type: "numeric(8,2)",
                precision: 8,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "HomeworkWeight",
                table: "TermResults",
                type: "numeric(5,2)",
                precision: 5,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<bool>(
                name: "NeverAttended",
                table: "TermResults",
                type: "boolean",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "PracticeScore",
                table: "TermResults",
                type: "numeric(8,2)",
                precision: 8,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "PracticeWeight",
                table: "TermResults",
                type: "numeric(5,2)",
                precision: 5,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "ProjectScore",
                table: "TermResults",
                type: "numeric(8,2)",
                precision: 8,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ProjectWeight",
                table: "TermResults",
                type: "numeric(5,2)",
                precision: 5,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "QuizScore",
                table: "TermResults",
                type: "numeric(8,2)",
                precision: 8,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "QuizWeight",
                table: "TermResults",
                type: "numeric(5,2)",
                precision: 5,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.CreateTable(
                name: "CourseAssessmentPlanVersions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CourseId = table.Column<Guid>(type: "uuid", nullable: false),
                    VersionNo = table.Column<int>(type: "integer", nullable: false),
                    MidtermWeight = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    FinalWeight = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    ProjectWeight = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    HomeworkWeight = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    PracticeWeight = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    QuizWeight = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    MakeUpRule = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    CombineRule = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CourseAssessmentPlanVersions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CourseAssessmentPlanVersions_Courses_CourseId",
                        column: x => x.CourseId,
                        principalTable: "Courses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CourseAssessmentPlanVersions_CourseId_VersionNo",
                table: "CourseAssessmentPlanVersions",
                columns: new[] { "CourseId", "VersionNo" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CourseAssessmentPlanVersions");

            migrationBuilder.DropColumn(
                name: "AssessmentPlanVersionId",
                table: "TermResults");

            migrationBuilder.DropColumn(
                name: "HomeworkScore",
                table: "TermResults");

            migrationBuilder.DropColumn(
                name: "HomeworkWeight",
                table: "TermResults");

            migrationBuilder.DropColumn(
                name: "NeverAttended",
                table: "TermResults");

            migrationBuilder.DropColumn(
                name: "PracticeScore",
                table: "TermResults");

            migrationBuilder.DropColumn(
                name: "PracticeWeight",
                table: "TermResults");

            migrationBuilder.DropColumn(
                name: "ProjectScore",
                table: "TermResults");

            migrationBuilder.DropColumn(
                name: "ProjectWeight",
                table: "TermResults");

            migrationBuilder.DropColumn(
                name: "QuizScore",
                table: "TermResults");

            migrationBuilder.DropColumn(
                name: "QuizWeight",
                table: "TermResults");
        }
    }
}
