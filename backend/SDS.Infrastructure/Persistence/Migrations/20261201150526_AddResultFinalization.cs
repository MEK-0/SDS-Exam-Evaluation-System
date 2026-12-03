using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SDS.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddResultFinalization : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "AnswerKeyVersionId",
                table: "ExamResults",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "FinalizedAt",
                table: "ExamResults",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "FinalizedLetterGrade",
                table: "ExamResults",
                type: "character varying(8)",
                maxLength: 8,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "FinalizedScore",
                table: "ExamResults",
                type: "numeric(8,2)",
                precision: 8,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "GradingPolicyVersionId",
                table: "ExamResults",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "TermResults",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CourseId = table.Column<Guid>(type: "uuid", nullable: false),
                    TermId = table.Column<Guid>(type: "uuid", nullable: false),
                    StudentNumber = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    StudentName = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    MidtermScore = table.Column<decimal>(type: "numeric(8,2)", precision: 8, scale: 2, nullable: true),
                    FinalScore = table.Column<decimal>(type: "numeric(8,2)", precision: 8, scale: 2, nullable: true),
                    MakeUpScore = table.Column<decimal>(type: "numeric(8,2)", precision: 8, scale: 2, nullable: true),
                    EffectiveExamScore = table.Column<decimal>(type: "numeric(8,2)", precision: 8, scale: 2, nullable: true),
                    WeightedScore = table.Column<decimal>(type: "numeric(8,2)", precision: 8, scale: 2, nullable: true),
                    LetterGrade = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: true),
                    MidtermWeight = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    FinalWeight = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    GradingPolicyVersionId = table.Column<Guid>(type: "uuid", nullable: true),
                    FinalizedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TermResults", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TermResults_Courses_CourseId",
                        column: x => x.CourseId,
                        principalTable: "Courses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ExamResults_AnswerKeyVersionId",
                table: "ExamResults",
                column: "AnswerKeyVersionId");

            migrationBuilder.CreateIndex(
                name: "IX_ExamResults_GradingPolicyVersionId",
                table: "ExamResults",
                column: "GradingPolicyVersionId");

            migrationBuilder.CreateIndex(
                name: "IX_TermResults_CourseId_StudentNumber",
                table: "TermResults",
                columns: new[] { "CourseId", "StudentNumber" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_ExamResults_ExamAnswerKeyVersions_AnswerKeyVersionId",
                table: "ExamResults",
                column: "AnswerKeyVersionId",
                principalTable: "ExamAnswerKeyVersions",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_ExamResults_GradingPolicyVersions_GradingPolicyVersionId",
                table: "ExamResults",
                column: "GradingPolicyVersionId",
                principalTable: "GradingPolicyVersions",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            // Veri taşıma (EF üretemez): Tamamlanmış sınavların mevcut hesaplanmış sonuçları sabitlenir.
            // Varsayım: nihai puan = düzeltilmiş puan (yoksa ham puan), yalnızca "Graded" sonuçlar için; harf notu, sınav dersinin fakültesi ve dönemi için
            // geçerli not kuralı sürümünün eşikleriyle hesaplanır (sürüm yoksa varsayılan 88/80/73/66/60/50); cevap anahtarı sürümü = sınavın en yeni sürümü.
            migrationBuilder.Sql("""
                UPDATE "ExamResults" r
                SET "FinalizedScore" = CASE WHEN r."Status" = 'Graded' THEN COALESCE(r."AdjustedScore", r."RawScore") END,
                    "FinalizedLetterGrade" = CASE
                        WHEN r."Status" <> 'Graded' OR COALESCE(r."AdjustedScore", r."RawScore") IS NULL THEN NULL
                        WHEN COALESCE(r."AdjustedScore", r."RawScore") >= COALESCE(v."AaMinimum", 88) THEN 'AA'
                        WHEN COALESCE(r."AdjustedScore", r."RawScore") >= COALESCE(v."BaMinimum", 80) THEN 'BA'
                        WHEN COALESCE(r."AdjustedScore", r."RawScore") >= COALESCE(v."BbMinimum", 73) THEN 'BB'
                        WHEN COALESCE(r."AdjustedScore", r."RawScore") >= COALESCE(v."CbMinimum", 66) THEN 'CB'
                        WHEN COALESCE(r."AdjustedScore", r."RawScore") >= COALESCE(v."CcMinimum", 60) THEN 'CC'
                        WHEN COALESCE(r."AdjustedScore", r."RawScore") >= COALESCE(v."DcMinimum", 50) THEN 'DC'
                        ELSE 'FF' END,
                    "GradingPolicyVersionId" = v."Id",
                    "AnswerKeyVersionId" = (
                        SELECT kv."Id" FROM "ExamAnswerKeyVersions" kv
                        WHERE kv."ExamId" = r."ExamId" ORDER BY kv."VersionNo" DESC LIMIT 1),
                    "FinalizedAt" = now()
                FROM "Exams" e
                JOIN "Courses" c ON c."Id" = e."CourseId"
                JOIN "Departments" d ON d."Id" = c."DepartmentId"
                JOIN "Terms" ct ON ct."Id" = c."TermId"
                JOIN "AcademicYears" cy ON cy."Id" = ct."AcademicYearId"
                LEFT JOIN LATERAL (
                    SELECT pv.*
                    FROM "GradingPolicyVersions" pv
                    JOIN "Terms" et ON et."Id" = pv."EffectiveTermId"
                    JOIN "AcademicYears" ey ON ey."Id" = et."AcademicYearId"
                    WHERE pv."FacultyId" = d."FacultyId"
                      AND (ey."Name", CASE et."Season" WHEN 'Fall' THEN 0 ELSE 1 END) <= (cy."Name", CASE ct."Season" WHEN 'Fall' THEN 0 ELSE 1 END)
                    ORDER BY ey."Name" DESC, CASE et."Season" WHEN 'Fall' THEN 0 ELSE 1 END DESC, pv."VersionNo" DESC
                    LIMIT 1) v ON TRUE
                WHERE e."Id" = r."ExamId" AND e."Status" = 'Completed';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ExamResults_ExamAnswerKeyVersions_AnswerKeyVersionId",
                table: "ExamResults");

            migrationBuilder.DropForeignKey(
                name: "FK_ExamResults_GradingPolicyVersions_GradingPolicyVersionId",
                table: "ExamResults");

            migrationBuilder.DropTable(
                name: "TermResults");

            migrationBuilder.DropIndex(
                name: "IX_ExamResults_AnswerKeyVersionId",
                table: "ExamResults");

            migrationBuilder.DropIndex(
                name: "IX_ExamResults_GradingPolicyVersionId",
                table: "ExamResults");

            migrationBuilder.DropColumn(
                name: "AnswerKeyVersionId",
                table: "ExamResults");

            migrationBuilder.DropColumn(
                name: "FinalizedAt",
                table: "ExamResults");

            migrationBuilder.DropColumn(
                name: "FinalizedLetterGrade",
                table: "ExamResults");

            migrationBuilder.DropColumn(
                name: "FinalizedScore",
                table: "ExamResults");

            migrationBuilder.DropColumn(
                name: "GradingPolicyVersionId",
                table: "ExamResults");
        }
    }
}
