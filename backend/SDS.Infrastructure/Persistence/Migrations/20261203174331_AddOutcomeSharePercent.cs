using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SDS.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddOutcomeSharePercent : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "SharePercent",
                table: "QuestionLearningOutcomes",
                type: "numeric(5,2)",
                precision: 5,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.Sql("""
                UPDATE "QuestionLearningOutcomes"
                SET "SharePercent" = CASE WHEN ranked.position = 1
                        THEN (10000 - (10000 / ranked.total) * (ranked.total - 1)) / 100.0
                        ELSE (10000 / ranked.total) / 100.0 END
                FROM (
                    SELECT link."Id" AS link_id,
                           row_number() OVER (PARTITION BY link."ExamId", link."ExamQuestionId" ORDER BY outcome."DisplayOrder", outcome."Code", link."Id") AS position,
                           count(*) OVER (PARTITION BY link."ExamId", link."ExamQuestionId") AS total
                    FROM "QuestionLearningOutcomes" AS link
                    JOIN "LearningOutcomes" AS outcome ON outcome."Id" = link."LearningOutcomeId"
                ) AS ranked
                WHERE ranked.link_id = "QuestionLearningOutcomes"."Id";
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "SharePercent",
                table: "QuestionLearningOutcomes");
        }
    }
}
