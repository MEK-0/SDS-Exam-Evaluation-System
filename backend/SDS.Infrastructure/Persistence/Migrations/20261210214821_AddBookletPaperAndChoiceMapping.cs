using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SDS.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddBookletPaperAndChoiceMapping : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "BookletCode",
                table: "QuestionPaperVersions",
                type: "character varying(16)",
                maxLength: 16,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ChoiceMap",
                table: "BookletQuestionMappings",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "BookletMappingSuggestions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ExamId = table.Column<Guid>(type: "uuid", nullable: false),
                    ReferenceBookletId = table.Column<Guid>(type: "uuid", nullable: false),
                    BookletId = table.Column<Guid>(type: "uuid", nullable: false),
                    ReferenceQuestionNumber = table.Column<int>(type: "integer", nullable: false),
                    BookletQuestionNumber = table.Column<int>(type: "integer", nullable: false),
                    ChoiceMap = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    Source = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Confidence = table.Column<decimal>(type: "numeric(4,3)", precision: 4, scale: 3, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BookletMappingSuggestions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_BookletMappingSuggestions_ExamBooklets_BookletId",
                        column: x => x.BookletId,
                        principalTable: "ExamBooklets",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_BookletMappingSuggestions_ExamBooklets_ReferenceBookletId",
                        column: x => x.ReferenceBookletId,
                        principalTable: "ExamBooklets",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_BookletMappingSuggestions_Exams_ExamId",
                        column: x => x.ExamId,
                        principalTable: "Exams",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_BookletMappingSuggestions_BookletId",
                table: "BookletMappingSuggestions",
                column: "BookletId");

            migrationBuilder.CreateIndex(
                name: "IX_BookletMappingSuggestions_ExamId_BookletId_BookletQuestionN~",
                table: "BookletMappingSuggestions",
                columns: new[] { "ExamId", "BookletId", "BookletQuestionNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_BookletMappingSuggestions_ExamId_BookletId_ReferenceQuestio~",
                table: "BookletMappingSuggestions",
                columns: new[] { "ExamId", "BookletId", "ReferenceQuestionNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_BookletMappingSuggestions_ReferenceBookletId",
                table: "BookletMappingSuggestions",
                column: "ReferenceBookletId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "BookletMappingSuggestions");

            migrationBuilder.DropColumn(
                name: "BookletCode",
                table: "QuestionPaperVersions");

            migrationBuilder.DropColumn(
                name: "ChoiceMap",
                table: "BookletQuestionMappings");
        }
    }
}
