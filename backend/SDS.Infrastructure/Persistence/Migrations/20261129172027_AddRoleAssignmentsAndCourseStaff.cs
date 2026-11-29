using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SDS.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddRoleAssignmentsAndCourseStaff : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "DepartmentId",
                table: "Users",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "CourseStaff",
                columns: table => new
                {
                    CourseId = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    AssignedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CourseStaff", x => new { x.CourseId, x.UserId });
                    table.ForeignKey(
                        name: "FK_CourseStaff_Courses_CourseId",
                        column: x => x.CourseId,
                        principalTable: "Courses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_CourseStaff_Users_AssignedByUserId",
                        column: x => x.AssignedByUserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CourseStaff_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "RoleAssignments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    Role = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    FacultyId = table.Column<Guid>(type: "uuid", nullable: true),
                    DepartmentId = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RoleAssignments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RoleAssignments_Departments_DepartmentId",
                        column: x => x.DepartmentId,
                        principalTable: "Departments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RoleAssignments_Faculties_FacultyId",
                        column: x => x.FacultyId,
                        principalTable: "Faculties",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RoleAssignments_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Users_DepartmentId",
                table: "Users",
                column: "DepartmentId");

            migrationBuilder.CreateIndex(
                name: "IX_CourseStaff_AssignedByUserId",
                table: "CourseStaff",
                column: "AssignedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_CourseStaff_UserId",
                table: "CourseStaff",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_RoleAssignments_DepartmentId",
                table: "RoleAssignments",
                column: "DepartmentId");

            migrationBuilder.CreateIndex(
                name: "IX_RoleAssignments_FacultyId",
                table: "RoleAssignments",
                column: "FacultyId");

            migrationBuilder.CreateIndex(
                name: "IX_RoleAssignments_UserId",
                table: "RoleAssignments",
                column: "UserId");

            // Veri taşıma (EF üretemez, K33/K35): Admin ve AdminInstructor kullanıcıları Dekanlık atamasına, tüm CourseInstructor satırları Sorumlu ders personeline taşınır; Dekanlık dışındaki kullanıcılar varsayılan bölüme bağlanır.
            migrationBuilder.Sql("INSERT INTO \"RoleAssignments\" (\"Id\", \"UserId\", \"Role\", \"FacultyId\", \"DepartmentId\") SELECT gen_random_uuid(), \"Id\", 'Dean', (SELECT \"Id\" FROM \"Faculties\" WHERE \"Name\" = 'Teknoloji Fakültesi'), NULL FROM \"Users\" WHERE \"Role\" IN ('Admin', 'AdminInstructor');");
            migrationBuilder.Sql("INSERT INTO \"CourseStaff\" (\"CourseId\", \"UserId\", \"Kind\", \"AssignedByUserId\", \"CreatedAt\") SELECT \"CourseId\", \"UserId\", 'Responsible', NULL, now() FROM \"CourseInstructors\";");
            migrationBuilder.Sql("UPDATE \"Users\" SET \"DepartmentId\" = (SELECT department.\"Id\" FROM \"Departments\" AS department INNER JOIN \"Faculties\" AS faculty ON faculty.\"Id\" = department.\"FacultyId\" WHERE faculty.\"Name\" = 'Teknoloji Fakültesi' AND department.\"Name\" = 'Varsayılan Bölüm') WHERE \"Role\" <> 'Admin';");

            migrationBuilder.AddForeignKey(
                name: "FK_Users_Departments_DepartmentId",
                table: "Users",
                column: "DepartmentId",
                principalTable: "Departments",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Users_Departments_DepartmentId",
                table: "Users");

            migrationBuilder.DropTable(
                name: "CourseStaff");

            migrationBuilder.DropTable(
                name: "RoleAssignments");

            migrationBuilder.DropIndex(
                name: "IX_Users_DepartmentId",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "DepartmentId",
                table: "Users");
        }
    }
}
