using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SDS.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddGradingPolicyVersionsAndAnswerKeyVersions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "FacultyId",
                table: "OpticalTemplates",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ExamAnswerKeyVersions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ExamId = table.Column<Guid>(type: "uuid", nullable: false),
                    VersionNo = table.Column<int>(type: "integer", nullable: false),
                    Status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    MaximumScore = table.Column<decimal>(type: "numeric(8,2)", precision: 8, scale: 2, nullable: false),
                    QuestionCount = table.Column<int>(type: "integer", nullable: false),
                    ContentJson = table.Column<string>(type: "text", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ExamAnswerKeyVersions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ExamAnswerKeyVersions_Exams_ExamId",
                        column: x => x.ExamId,
                        principalTable: "Exams",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "GradingPolicyVersions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    FacultyId = table.Column<Guid>(type: "uuid", nullable: false),
                    VersionNo = table.Column<int>(type: "integer", nullable: false),
                    EffectiveTermId = table.Column<Guid>(type: "uuid", nullable: false),
                    AaMinimum = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    BaMinimum = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    BbMinimum = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    CbMinimum = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    CcMinimum = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    DcMinimum = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    MidtermWeight = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    FinalWeight = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    MakeUpWeight = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    MakeUpPolicy = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Reason = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GradingPolicyVersions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_GradingPolicyVersions_Faculties_FacultyId",
                        column: x => x.FacultyId,
                        principalTable: "Faculties",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_GradingPolicyVersions_Terms_EffectiveTermId",
                        column: x => x.EffectiveTermId,
                        principalTable: "Terms",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_OpticalTemplates_FacultyId",
                table: "OpticalTemplates",
                column: "FacultyId");

            migrationBuilder.CreateIndex(
                name: "IX_ExamAnswerKeyVersions_ExamId_VersionNo",
                table: "ExamAnswerKeyVersions",
                columns: new[] { "ExamId", "VersionNo" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_GradingPolicyVersions_EffectiveTermId",
                table: "GradingPolicyVersions",
                column: "EffectiveTermId");

            migrationBuilder.CreateIndex(
                name: "IX_GradingPolicyVersions_FacultyId_VersionNo",
                table: "GradingPolicyVersions",
                columns: new[] { "FacultyId", "VersionNo" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_OpticalTemplates_Faculties_FacultyId",
                table: "OpticalTemplates",
                column: "FacultyId",
                principalTable: "Faculties",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            // Veri taşıma (EF üretemez): tekil GradingPolicies satırı, her fakülte için yürürlüğü en eski dönem olan 1. sürüme dönüştürülür.
            // Eski tabloda kayıt yoksa eski davranışla aynı varsayılanlar (88/80/73/66/60/50, ağırlık 40/60) yazılır; dönem yoksa (boş kurulum) sürüm üretilmez.
            migrationBuilder.Sql("""
                INSERT INTO "GradingPolicyVersions"
                    ("Id", "FacultyId", "VersionNo", "EffectiveTermId", "AaMinimum", "BaMinimum", "BbMinimum", "CbMinimum", "CcMinimum", "DcMinimum",
                     "MidtermWeight", "FinalWeight", "MakeUpWeight", "MakeUpPolicy", "Reason", "CreatedAt", "CreatedByUserId")
                SELECT gen_random_uuid(), f."Id", 1, first_term."Id",
                    COALESCE(p."AaMinimum", 88), COALESCE(p."BaMinimum", 80), COALESCE(p."BbMinimum", 73),
                    COALESCE(p."CbMinimum", 66), COALESCE(p."CcMinimum", 60), COALESCE(p."DcMinimum", 50),
                    COALESCE(p."MidtermWeight", 40), COALESCE(p."FinalWeight", 60), COALESCE(p."MakeUpWeight", 60),
                    'ReplacesFinal', 'Tekil not kuralından göç (T2-05)', COALESCE(p."UpdatedAt", now()), p."UpdatedByUserId"
                FROM "Faculties" f
                CROSS JOIN LATERAL (
                    SELECT t."Id"
                    FROM "Terms" t
                    JOIN "AcademicYears" y ON y."Id" = t."AcademicYearId"
                    ORDER BY y."Name", CASE t."Season" WHEN 'Fall' THEN 0 ELSE 1 END
                    LIMIT 1) first_term
                LEFT JOIN LATERAL (
                    SELECT * FROM "GradingPolicies" ORDER BY "UpdatedAt" DESC LIMIT 1) p ON TRUE;
                """);

            // Veri taşıma: mevcut her cevap anahtarı 1. sürüme dönüşür; içerik özeti göç öncesi için tutulmaz (ContentJson boş).
            migrationBuilder.Sql("""
                INSERT INTO "ExamAnswerKeyVersions"
                    ("Id", "ExamId", "VersionNo", "Status", "MaximumScore", "QuestionCount", "ContentJson", "CreatedAt", "CreatedByUserId")
                SELECT gen_random_uuid(), k."ExamId", 1, k."Status", k."MaximumScore", k."QuestionCount", NULL, k."UpdatedAt", NULL
                FROM "ExamAnswerKeys" k;
                """);

            migrationBuilder.DropTable(
                name: "GradingPolicies");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_OpticalTemplates_Faculties_FacultyId",
                table: "OpticalTemplates");

            migrationBuilder.CreateTable(
                name: "GradingPolicies",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AaMinimum = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    BaMinimum = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    BbMinimum = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    CbMinimum = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    CcMinimum = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    DcMinimum = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    FinalWeight = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    MakeUpWeight = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    MidtermWeight = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedByUserId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GradingPolicies", x => x.Id);
                });

            // Geri alma: en son oluşturulan sürüm tekil kural olarak geri yazılır (fakülte ayrımı geri alma ile kaybolur).
            migrationBuilder.Sql("""
                INSERT INTO "GradingPolicies"
                    ("Id", "AaMinimum", "BaMinimum", "BbMinimum", "CbMinimum", "CcMinimum", "DcMinimum", "MidtermWeight", "FinalWeight", "MakeUpWeight", "UpdatedAt", "UpdatedByUserId")
                SELECT gen_random_uuid(), "AaMinimum", "BaMinimum", "BbMinimum", "CbMinimum", "CcMinimum", "DcMinimum", "MidtermWeight", "FinalWeight", "MakeUpWeight", "CreatedAt", "CreatedByUserId"
                FROM "GradingPolicyVersions" ORDER BY "CreatedAt" DESC LIMIT 1;
                """);

            migrationBuilder.DropTable(
                name: "ExamAnswerKeyVersions");

            migrationBuilder.DropTable(
                name: "GradingPolicyVersions");

            migrationBuilder.DropIndex(
                name: "IX_OpticalTemplates_FacultyId",
                table: "OpticalTemplates");

            migrationBuilder.DropColumn(
                name: "FacultyId",
                table: "OpticalTemplates");
        }
    }
}
