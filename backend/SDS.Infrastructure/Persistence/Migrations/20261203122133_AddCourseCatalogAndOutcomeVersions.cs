using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SDS.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCourseCatalogAndOutcomeVersions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_LearningOutcomes_Courses_CourseId",
                table: "LearningOutcomes");

            migrationBuilder.DropForeignKey(
                name: "FK_QuestionLearningOutcomes_LearningOutcomes_LearningOutcomeId",
                table: "QuestionLearningOutcomes");

            migrationBuilder.DropIndex(
                name: "IX_LearningOutcomes_CourseId_Description",
                table: "LearningOutcomes");

            migrationBuilder.DropColumn(
                name: "UpdatedAt",
                table: "LearningOutcomes");

            migrationBuilder.RenameColumn(
                name: "CourseId",
                table: "LearningOutcomes",
                newName: "SetVersionId");

            migrationBuilder.AddColumn<string>(
                name: "Code",
                table: "LearningOutcomes",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<Guid>(
                name: "CatalogCourseId",
                table: "Courses",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<Guid>(
                name: "OutcomeSetVersionId",
                table: "Courses",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "CatalogCourses",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    DepartmentId = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Name = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    Semester = table.Column<int>(type: "integer", nullable: true),
                    Season = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    Ects = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: true),
                    Credit = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: true),
                    Type = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    CoordinatorUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    CoordinatorUsername = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    CoordinatorName = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: true),
                    BolognaDetailId = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    ProgramId = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CatalogCourses", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CatalogCourses_Departments_DepartmentId",
                        column: x => x.DepartmentId,
                        principalTable: "Departments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CatalogCourses_Users_CoordinatorUserId",
                        column: x => x.CoordinatorUserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "LearningOutcomeSetVersions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CatalogCourseId = table.Column<Guid>(type: "uuid", nullable: false),
                    VersionNo = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    Source = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LearningOutcomeSetVersions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_LearningOutcomeSetVersions_CatalogCourses_CatalogCourseId",
                        column: x => x.CatalogCourseId,
                        principalTable: "CatalogCourses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LearningOutcomeSetVersions_Users_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            // Veri taşıma (EF üretemez): yeniden adlandırılan SetVersionId bu noktada eski ders kimliğini taşır.
            // Her (bölüm, ders kodu) için katalog dersi açılır; çıktısı olan her ders kendi 1..n sürümünü alır,
            // böylece LearningOutcome.Id ve QuestionLearningOutcome satırları değişmez.
            migrationBuilder.Sql(
                """
                INSERT INTO "CatalogCourses" ("Id", "DepartmentId", "Code", "Name", "IsActive", "CreatedAt", "UpdatedAt")
                SELECT gen_random_uuid(), source."DepartmentId", source."Code", source."Name", TRUE, now(), now()
                FROM (
                    SELECT DISTINCT ON ("DepartmentId", "Code") "DepartmentId", "Code", "Name"
                    FROM "Courses"
                    ORDER BY "DepartmentId", "Code", "CreatedAt" DESC, "Id"
                ) AS source;

                UPDATE "Courses" AS course
                SET "CatalogCourseId" = catalog."Id"
                FROM "CatalogCourses" AS catalog
                WHERE catalog."DepartmentId" = course."DepartmentId" AND catalog."Code" = course."Code";

                CREATE TEMPORARY TABLE "CourseOutcomeVersionMap" ON COMMIT DROP AS
                SELECT course."Id" AS "CourseId",
                       gen_random_uuid() AS "VersionId",
                       course."CatalogCourseId" AS "CatalogCourseId",
                       row_number() OVER (PARTITION BY course."CatalogCourseId" ORDER BY course."CreatedAt", course."Id")::int AS "VersionNo",
                       (SELECT min(outcome."CreatedAt") FROM "LearningOutcomes" AS outcome WHERE outcome."SetVersionId" = course."Id") AS "CreatedAt"
                FROM "Courses" AS course
                WHERE EXISTS (SELECT 1 FROM "LearningOutcomes" AS outcome WHERE outcome."SetVersionId" = course."Id");

                INSERT INTO "LearningOutcomeSetVersions" ("Id", "CatalogCourseId", "VersionNo", "CreatedAt", "Source")
                SELECT "VersionId", "CatalogCourseId", "VersionNo", "CreatedAt", 'Migration'
                FROM "CourseOutcomeVersionMap";

                UPDATE "LearningOutcomes" AS outcome
                SET "Code" = 'D.Ö.Ç.' || numbered."Number"
                FROM (
                    SELECT "Id", row_number() OVER (PARTITION BY "SetVersionId" ORDER BY "DisplayOrder", "CreatedAt", "Id") AS "Number"
                    FROM "LearningOutcomes"
                ) AS numbered
                WHERE outcome."Id" = numbered."Id";

                UPDATE "LearningOutcomes" AS outcome
                SET "SetVersionId" = map."VersionId"
                FROM "CourseOutcomeVersionMap" AS map
                WHERE outcome."SetVersionId" = map."CourseId";

                UPDATE "Courses" AS course
                SET "OutcomeSetVersionId" = map."VersionId"
                FROM "CourseOutcomeVersionMap" AS map
                WHERE course."Id" = map."CourseId";

                UPDATE "Courses" AS course
                SET "OutcomeSetVersionId" = (
                    SELECT version."Id"
                    FROM "LearningOutcomeSetVersions" AS version
                    WHERE version."CatalogCourseId" = course."CatalogCourseId"
                    ORDER BY version."VersionNo" DESC
                    LIMIT 1)
                WHERE course."OutcomeSetVersionId" IS NULL;
                """);

            migrationBuilder.CreateIndex(
                name: "IX_LearningOutcomes_SetVersionId_Code",
                table: "LearningOutcomes",
                columns: new[] { "SetVersionId", "Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Courses_CatalogCourseId",
                table: "Courses",
                column: "CatalogCourseId");

            migrationBuilder.CreateIndex(
                name: "IX_Courses_OutcomeSetVersionId",
                table: "Courses",
                column: "OutcomeSetVersionId");

            migrationBuilder.CreateIndex(
                name: "IX_CatalogCourses_CoordinatorUserId",
                table: "CatalogCourses",
                column: "CoordinatorUserId");

            migrationBuilder.CreateIndex(
                name: "IX_CatalogCourses_DepartmentId_Code",
                table: "CatalogCourses",
                columns: new[] { "DepartmentId", "Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_LearningOutcomeSetVersions_CatalogCourseId_VersionNo",
                table: "LearningOutcomeSetVersions",
                columns: new[] { "CatalogCourseId", "VersionNo" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_LearningOutcomeSetVersions_CreatedByUserId",
                table: "LearningOutcomeSetVersions",
                column: "CreatedByUserId");

            migrationBuilder.AddForeignKey(
                name: "FK_Courses_CatalogCourses_CatalogCourseId",
                table: "Courses",
                column: "CatalogCourseId",
                principalTable: "CatalogCourses",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Courses_LearningOutcomeSetVersions_OutcomeSetVersionId",
                table: "Courses",
                column: "OutcomeSetVersionId",
                principalTable: "LearningOutcomeSetVersions",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_LearningOutcomes_LearningOutcomeSetVersions_SetVersionId",
                table: "LearningOutcomes",
                column: "SetVersionId",
                principalTable: "LearningOutcomeSetVersions",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_QuestionLearningOutcomes_LearningOutcomes_LearningOutcomeId",
                table: "QuestionLearningOutcomes",
                column: "LearningOutcomeId",
                principalTable: "LearningOutcomes",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Sürümler eski ders bazlı şemaya kayıpsız indirgenemez; veri varsa geri alma durdurulur, yedekten dönülür.
            migrationBuilder.Sql(
                """
                DO $$
                BEGIN
                    IF EXISTS (SELECT 1 FROM "LearningOutcomes") THEN
                        RAISE EXCEPTION 'Öğrenme çıktısı sürümleri geri alınamaz; migration öncesi yedekten dönün.';
                    END IF;
                END $$;
                """);

            migrationBuilder.DropForeignKey(
                name: "FK_Courses_CatalogCourses_CatalogCourseId",
                table: "Courses");

            migrationBuilder.DropForeignKey(
                name: "FK_Courses_LearningOutcomeSetVersions_OutcomeSetVersionId",
                table: "Courses");

            migrationBuilder.DropForeignKey(
                name: "FK_LearningOutcomes_LearningOutcomeSetVersions_SetVersionId",
                table: "LearningOutcomes");

            migrationBuilder.DropForeignKey(
                name: "FK_QuestionLearningOutcomes_LearningOutcomes_LearningOutcomeId",
                table: "QuestionLearningOutcomes");

            migrationBuilder.DropTable(
                name: "LearningOutcomeSetVersions");

            migrationBuilder.DropTable(
                name: "CatalogCourses");

            migrationBuilder.DropIndex(
                name: "IX_LearningOutcomes_SetVersionId_Code",
                table: "LearningOutcomes");

            migrationBuilder.DropIndex(
                name: "IX_Courses_CatalogCourseId",
                table: "Courses");

            migrationBuilder.DropIndex(
                name: "IX_Courses_OutcomeSetVersionId",
                table: "Courses");

            migrationBuilder.DropColumn(
                name: "Code",
                table: "LearningOutcomes");

            migrationBuilder.DropColumn(
                name: "CatalogCourseId",
                table: "Courses");

            migrationBuilder.DropColumn(
                name: "OutcomeSetVersionId",
                table: "Courses");

            migrationBuilder.RenameColumn(
                name: "SetVersionId",
                table: "LearningOutcomes",
                newName: "CourseId");

            migrationBuilder.AddColumn<DateTime>(
                name: "UpdatedAt",
                table: "LearningOutcomes",
                type: "timestamp with time zone",
                nullable: false,
                defaultValue: new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified));

            migrationBuilder.CreateIndex(
                name: "IX_LearningOutcomes_CourseId_Description",
                table: "LearningOutcomes",
                columns: new[] { "CourseId", "Description" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_LearningOutcomes_Courses_CourseId",
                table: "LearningOutcomes",
                column: "CourseId",
                principalTable: "Courses",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_QuestionLearningOutcomes_LearningOutcomes_LearningOutcomeId",
                table: "QuestionLearningOutcomes",
                column: "LearningOutcomeId",
                principalTable: "LearningOutcomes",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }
    }
}
