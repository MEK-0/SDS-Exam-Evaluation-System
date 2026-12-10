using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SDS.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddQuestionPaperAiParse : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "AiModel",
                table: "QuestionPaperApprovals",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Source",
                table: "QuestionPaperApprovals",
                type: "character varying(24)",
                maxLength: 24,
                nullable: false,
                defaultValue: "Rule");

            migrationBuilder.CreateTable(
                name: "QuestionPaperAiParses",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    QuestionPaperVersionId = table.Column<Guid>(type: "uuid", nullable: false),
                    ResultJson = table.Column<string>(type: "text", nullable: false),
                    Model = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    ParsedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ParsedByUserId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_QuestionPaperAiParses", x => x.Id);
                    table.ForeignKey(
                        name: "FK_QuestionPaperAiParses_QuestionPaperVersions_QuestionPaperVe~",
                        column: x => x.QuestionPaperVersionId,
                        principalTable: "QuestionPaperVersions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_QuestionPaperAiParses_QuestionPaperVersionId",
                table: "QuestionPaperAiParses",
                column: "QuestionPaperVersionId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "QuestionPaperAiParses");

            migrationBuilder.DropColumn(
                name: "AiModel",
                table: "QuestionPaperApprovals");

            migrationBuilder.DropColumn(
                name: "Source",
                table: "QuestionPaperApprovals");
        }
    }
}
