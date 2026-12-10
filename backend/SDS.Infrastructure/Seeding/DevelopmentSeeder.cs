// Geliştirme ortamı için yerel demo verilerini oluşturur.
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using SDS.Domain.Entities;
using SDS.Infrastructure.Persistence;
using SDS.Infrastructure.Services;

namespace SDS.Infrastructure.Seeding;

public sealed class DevelopmentSeeder(
    SdsDbContext dbContext,
    IConfiguration configuration,
    OpticalTemplateSeeder opticalTemplateSeeder,
    BolognaDevelopmentSeeder? bolognaSeeder = null)
{
    public async Task SeedAsync(CancellationToken cancellationToken)
    {
        await dbContext.Database.MigrateAsync(cancellationToken);
        await SeedDataAsync(cancellationToken);
    }

    public async Task SeedDataAsync(CancellationToken cancellationToken)
    {
        await opticalTemplateSeeder.SeedAsync(cancellationToken);
        var developmentVersionId = await GetOrCreateDevelopmentTemplateVersionAsync(cancellationToken);
        var hasher = new PasswordHasher<User>();
        var resetPasswords = bool.TryParse(configuration["Seed:ResetPasswords"], out var shouldResetPasswords) && shouldResetPasswords;
        var department = await InstitutionDefaults.EnsureDefaultDepartmentAsync(dbContext, cancellationToken);
        var admin = await GetOrCreateUserAsync(hasher, "admin@sds.local", "admin", "SDS", "Yönetici", "10000001", GetRequiredPassword("Seed:AdminPassword"), resetPasswords, cancellationToken);
        var adminInstructor = await GetOrCreateUserAsync(hasher, "admin.instructor@sds.local", "admin.instructor", "SDS", "Yönetici Eğitmen", "10000002", GetRequiredPassword("Seed:AdminInstructorPassword"), resetPasswords, cancellationToken);
        var instructor = await GetOrCreateUserAsync(hasher, "instructor@sds.local", "instructor", "Sude", "Deniz", "10000003", GetRequiredPassword("Seed:InstructorPassword"), resetPasswords, cancellationToken);
        var departmentHead = await GetOrCreateUserAsync(hasher, "department.head@sds.local", "department.head", "SDS", "Bölüm Başkanı", "10000004", GetRequiredPassword("Seed:AdminPassword"), resetPasswords, cancellationToken);
        var assistant = await GetOrCreateUserAsync(hasher, "assistant@sds.local", "assistant", "SDS", "Yardımcı", "10000005", GetRequiredPassword("Seed:InstructorPassword"), resetPasswords, cancellationToken);
        var systemAdmin = await GetOrCreateUserAsync(hasher, "sysadmin@sds.local", "sysadmin", "SDS", "Sistem Yöneticisi", "10000006", GetSystemAdminPassword(), resetPasswords, cancellationToken);
        admin.DepartmentId = null;
        systemAdmin.DepartmentId = null;
        adminInstructor.DepartmentId = department.Id;
        instructor.DepartmentId = department.Id;
        departmentHead.DepartmentId = department.Id;
        assistant.DepartmentId = department.Id;
        await dbContext.SaveChangesAsync(cancellationToken);
        var year = await dbContext.AcademicYears.SingleOrDefaultAsync(item => item.Name == "2026-2027", cancellationToken);
        if (year is null)
        {
            year = new AcademicYear { Id = Guid.NewGuid(), Name = "2026-2027", IsActive = true };
            dbContext.AcademicYears.Add(year);
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        var term = await InstitutionDefaults.EnsureFallTermAsync(dbContext, year.Id, cancellationToken);
        var firstCourse = await GetOrCreateCourseAsync("3301258", "Ayrık Matematik", year.Id, department.Id, term.Id, cancellationToken);
        var secondCourse = await GetOrCreateCourseAsync("BM201", "Veri Yapıları", year.Id, department.Id, term.Id, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
        await EnsureRoleAssignmentAsync(admin.Id, ManagementRole.Dean, department.FacultyId, null, cancellationToken);
        await EnsureRoleAssignmentAsync(systemAdmin.Id, ManagementRole.SystemAdmin, null, null, cancellationToken);
        await RemoveDeanAssignmentAsync(adminInstructor.Id, cancellationToken);
        await EnsureRoleAssignmentAsync(departmentHead.Id, ManagementRole.DepartmentHead, null, department.Id, cancellationToken);
        await EnsureStaffAsync(firstCourse.Id, instructor.Id, CourseStaffKind.Responsible, admin.Id, cancellationToken);
        await EnsureStaffAsync(secondCourse.Id, adminInstructor.Id, CourseStaffKind.Responsible, admin.Id, cancellationToken);
        await EnsureStaffAsync(firstCourse.Id, assistant.Id, CourseStaffKind.Assistant, instructor.Id, cancellationToken);
        if (!await dbContext.Exams.AnyAsync(item => item.CourseId == firstCourse.Id && item.ExamType == ExamType.Midterm, cancellationToken)) dbContext.Exams.Add(new Exam { Id = Guid.NewGuid(), OpticalTemplateVersionId = developmentVersionId, CourseId = firstCourse.Id, ExamType = ExamType.Midterm, EvaluationType = EvaluationType.MultipleChoice, Status = ExamStatus.Draft, CreatedAt = DateTime.UtcNow });
        if ((await new GradingPolicyReader(dbContext).GetVersionsAsync(department.FacultyId, cancellationToken)).Count == 0)
        {
            dbContext.GradingPolicyVersions.Add(new GradingPolicyVersion { Id = Guid.NewGuid(), FacultyId = department.FacultyId, VersionNo = 1, EffectiveTermId = term.Id, AaMinimum = 88, BaMinimum = 80, BbMinimum = 73, CbMinimum = 66, CcMinimum = 60, DcMinimum = 50, MidtermWeight = 40, FinalWeight = 60, MakeUpWeight = 60, MakeUpPolicy = MakeUpPolicy.ReplacesFinal, Reason = "Geliştirme başlangıç kuralı", CreatedAt = DateTime.UtcNow });
        }
        await dbContext.SaveChangesAsync(cancellationToken);
        if (bolognaSeeder is not null) await bolognaSeeder.SeedAsync(term.Id, departmentHead.Id, cancellationToken);
    }

    private async Task<User> GetOrCreateUserAsync(IPasswordHasher<User> hasher, string username, string legacyUsername, string firstName, string lastName, string personnelNumber, string password, bool resetPassword, CancellationToken cancellationToken)
    {
        var user = await dbContext.Users.SingleOrDefaultAsync(item => item.Username == username || item.Username == legacyUsername, cancellationToken);
        if (user is null)
        {
            user = new User { Id = Guid.NewGuid(), Username = username, CreatedAt = DateTime.UtcNow, MustChangePassword = false };
            user.PasswordHash = hasher.HashPassword(user, password);
            dbContext.Users.Add(user);
        }
        if (resetPassword) user.PasswordHash = hasher.HashPassword(user, password);
        user.FirstName = firstName;
        user.LastName = lastName;
        user.DisplayName = $"{firstName} {lastName}";
        user.Username = username;
        user.PersonnelNumber = personnelNumber;
        user.IsActive = true;
        return user;
    }

    private async Task EnsureRoleAssignmentAsync(Guid userId, ManagementRole role, Guid? facultyId, Guid? departmentId, CancellationToken cancellationToken)
    {
        var exists = await dbContext.RoleAssignments.AnyAsync(item => item.UserId == userId && item.Role == role && item.FacultyId == facultyId && item.DepartmentId == departmentId, cancellationToken);
        if (exists) return;
        dbContext.RoleAssignments.Add(new RoleAssignment { Id = Guid.NewGuid(), UserId = userId, Role = role, FacultyId = facultyId, DepartmentId = departmentId });
    }

    private async Task RemoveDeanAssignmentAsync(Guid userId, CancellationToken cancellationToken)
    {
        var assignments = await dbContext.RoleAssignments
            .Where(item => item.UserId == userId && item.Role == ManagementRole.Dean)
            .ToListAsync(cancellationToken);
        dbContext.RoleAssignments.RemoveRange(assignments);
    }

    private async Task EnsureStaffAsync(Guid courseId, Guid userId, CourseStaffKind kind, Guid assignedByUserId, CancellationToken cancellationToken)
    {
        if (await dbContext.CourseStaff.AnyAsync(item => item.CourseId == courseId && item.UserId == userId, cancellationToken)) return;
        dbContext.CourseStaff.Add(new CourseStaff { CourseId = courseId, UserId = userId, Kind = kind, AssignedByUserId = assignedByUserId, CreatedAt = DateTime.UtcNow });
    }

    private string GetSystemAdminPassword()
    {
        var password = configuration["Seed:SystemAdminPassword"];
        return string.IsNullOrWhiteSpace(password) ? GetRequiredPassword("Seed:AdminPassword") : password;
    }

    private string GetRequiredPassword(string key)
    {
        var password = configuration[key];
        if (string.IsNullOrWhiteSpace(password)) throw new InvalidOperationException($"{key} yapılandırması bulunamadı.");
        return password;
    }

    private async Task<Guid> GetOrCreateDevelopmentTemplateVersionAsync(CancellationToken cancellationToken)
    {
        const string name = "SDS sentetik (geliştirme)";
        var existing = await dbContext.OpticalTemplates
            .Where(item => item.Name == name)
            .SelectMany(item => item.Versions)
            .OrderByDescending(item => item.VersionNo)
            .FirstOrDefaultAsync(cancellationToken);
        if (existing is not null) return existing.Id;
        var template = new OpticalTemplate { Id = Guid.NewGuid(), Name = name, IsDefault = false, CreatedAt = DateTime.UtcNow };
        var version = new OpticalTemplateVersion
        {
            Id = Guid.NewGuid(),
            OpticalTemplateId = template.Id,
            VersionNo = 1,
            StudentNumberStart = 0,
            StudentNumberLength = 9,
            BookletTypeStart = 9,
            BookletTypeLength = 1,
            AnswersStart = 10,
            AnswersLength = 25,
            EncodingMode = OpticalEncodingMode.Utf8,
            CreatedAt = DateTime.UtcNow
        };
        dbContext.OpticalTemplates.Add(template);
        dbContext.OpticalTemplateVersions.Add(version);
        await dbContext.SaveChangesAsync(cancellationToken);
        return version.Id;
    }

    private static Course CreateCourse(string code, string name, Guid academicYearId, Guid departmentId, Guid termId) => new() { Id = Guid.NewGuid(), Code = code, Name = name, AcademicYearId = academicYearId, DepartmentId = departmentId, TermId = termId, CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow };

    private async Task<Course> GetOrCreateCourseAsync(string code, string name, Guid academicYearId, Guid departmentId, Guid termId, CancellationToken cancellationToken)
    {
        var course = await dbContext.Courses.FirstOrDefaultAsync(
            item => item.AcademicYearId == academicYearId && item.DepartmentId == departmentId && item.Code == code,
            cancellationToken);
        if (course is not null) return course;
        course = CreateCourse(code, name, academicYearId, departmentId, termId);
        var catalogCourse = await CatalogLinker.EnsureCatalogCourseAsync(dbContext, departmentId, code, name, cancellationToken);
        course.CatalogCourseId = catalogCourse.Id;
        course.OutcomeSetVersionId = (await CatalogLinker.GetCurrentVersionAsync(dbContext, catalogCourse.Id, cancellationToken))?.Id;
        dbContext.Courses.Add(course);
        return course;
    }
}
