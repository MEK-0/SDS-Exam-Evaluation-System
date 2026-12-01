using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SDS.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddAuditScopeAndGradeAdjustmentReason : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Reason",
                table: "GradeAdjustments",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: false,
                defaultValue: "Gerekçe kaydedilmedi (T2 öncesi)");

            migrationBuilder.AddColumn<Guid>(
                name: "CourseId",
                table: "AuditEntries",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "FacultyId",
                table: "AuditEntries",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ReversesEntryId",
                table: "AuditEntries",
                type: "uuid",
                nullable: true);

            migrationBuilder.Sql("""
                UPDATE "AuditEntries" AS entry
                SET "CourseId" = course."Id", "FacultyId" = department."FacultyId"
                FROM "Courses" AS course
                JOIN "Departments" AS department ON department."Id" = course."DepartmentId"
                WHERE entry."TargetType" = 'Course' AND entry."TargetId" = course."Id";
                """);

            migrationBuilder.Sql("""
                UPDATE "AuditEntries" AS entry
                SET "FacultyId" = faculty."Id"
                FROM "Faculties" AS faculty
                WHERE entry."TargetType" = 'Faculty' AND entry."TargetId" = faculty."Id";
                """);

            migrationBuilder.Sql("""
                UPDATE "AuditEntries" AS entry
                SET "FacultyId" = department."FacultyId"
                FROM "Departments" AS department
                WHERE entry."TargetType" = 'Department' AND entry."TargetId" = department."Id";
                """);

            migrationBuilder.CreateIndex(
                name: "IX_AuditEntries_CourseId_CreatedAt",
                table: "AuditEntries",
                columns: new[] { "CourseId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_AuditEntries_FacultyId_CreatedAt",
                table: "AuditEntries",
                columns: new[] { "FacultyId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_AuditEntries_ReversesEntryId",
                table: "AuditEntries",
                column: "ReversesEntryId",
                unique: true,
                filter: "\"ReversesEntryId\" IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_AuditEntries_CourseId_CreatedAt",
                table: "AuditEntries");

            migrationBuilder.DropIndex(
                name: "IX_AuditEntries_FacultyId_CreatedAt",
                table: "AuditEntries");

            migrationBuilder.DropIndex(
                name: "IX_AuditEntries_ReversesEntryId",
                table: "AuditEntries");

            migrationBuilder.DropColumn(
                name: "Reason",
                table: "GradeAdjustments");

            migrationBuilder.DropColumn(
                name: "CourseId",
                table: "AuditEntries");

            migrationBuilder.DropColumn(
                name: "FacultyId",
                table: "AuditEntries");

            migrationBuilder.DropColumn(
                name: "ReversesEntryId",
                table: "AuditEntries");
        }
    }
}
