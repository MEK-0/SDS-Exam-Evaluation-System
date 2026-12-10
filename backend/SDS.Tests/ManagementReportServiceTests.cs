// T6-05: bölüm ve fakülte raporlarının dönem raporuyla eşitliğini, kimlik içermediğini ve yönetim kapsamını doğrular.
using System;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using SDS.Application.Reports;
using SDS.Domain.Entities;
using SDS.Infrastructure.Services;
using Xunit;
using static SDS.Tests.ArchiveFixture;
using static SDS.Tests.ReportTestSupport;

namespace SDS.Tests;

public sealed class ManagementReportServiceTests
{
    [Fact]
    public async Task Y5_29_DepartmentReportScope()
    {
        await using var fixture = await ScoringFixture.CreateAsync();
        var (offering, departmentId, facultyId) = await PrepareAsync(fixture);
        var head = await AddManagerAsync(fixture, ManagementRole.DepartmentHead, null, departmentId);
        var service = Service(fixture, head);

        var report = (await service.GetDepartmentAsync(departmentId, offering.TermId, default))!;
        var term = (await new TermAnalysisService(fixture.Context, new AccessPolicy(fixture.Context, fixture.Instructor)).GetAsync(offering.CourseId, default))!;

        var course = Assert.Single(report.Courses);
        Assert.Equal(term.Summary.TotalStudents, course.StudentCount);
        Assert.Equal(term.Summary.WeightedAverage, course.Average);
        Assert.Equal(term.Summary.SuccessRate, course.PassRate);
        Assert.True(course.IsComplete);
        Assert.Equal("Tamamlandı", course.CompletionStatus);
        var json = JsonSerializer.Serialize(report);
        Assert.DoesNotContain("Gizliad", json);
        Assert.DoesNotContain("200000001", json);
        var file = (await service.ExportDepartmentAsync(departmentId, offering.TermId, ReportFormat.Docx, default))!;
        CourseReportServiceTests.AssertNoIdentity(file);
        var row = WordRows(file.Content).First(item => item[0] == course.CourseCode);
        Assert.Equal(ReportCells.Number(course.Average).Text, row[4]);
        Assert.Equal(ReportCells.Percent(course.PassRate).Text, row[5]);

        Assert.Null(await service.GetFacultyAsync(facultyId, offering.TermId, default));
        Assert.Null(await Service(fixture, fixture.Instructor).GetDepartmentAsync(departmentId, offering.TermId, default));
        Assert.Null(await service.GetDepartmentAsync(departmentId, Guid.NewGuid(), default));
    }

    [Fact]
    public async Task Y5_30_FacultyReportScope()
    {
        await using var fixture = await ScoringFixture.CreateAsync();
        var (offering, departmentId, facultyId) = await PrepareAsync(fixture);
        var other = new Department { Id = Guid.NewGuid(), FacultyId = facultyId, Name = "İkinci Bölüm" };
        fixture.Context.Departments.Add(other);
        await fixture.Context.SaveChangesAsync();
        var dean = await AddManagerAsync(fixture, ManagementRole.Dean, facultyId, null);
        var service = Service(fixture, dean);

        var report = (await service.GetFacultyAsync(facultyId, offering.TermId, default))!;
        var department = (await service.GetDepartmentAsync(departmentId, offering.TermId, default))!;

        Assert.Equal(2, report.Departments.Count);
        Assert.Equal(department.Totals, report.Departments.Single(item => item.DepartmentId == departmentId).Totals);
        Assert.Equal(0, report.Departments.Single(item => item.DepartmentId == other.Id).Totals.CourseCount);
        Assert.Equal(department.Totals, report.Totals);
        Assert.Equal(5, report.Totals.StudentCount);
        var file = (await service.ExportFacultyAsync(facultyId, offering.TermId, ReportFormat.Xlsx, default))!;
        using var workbook = Workbook(file.Content);
        Assert.Equal(report.Totals.Average!.Value, NumberBeside(workbook.Worksheet(1), "Ortalama"));
        Assert.Null(await Service(fixture, fixture.Instructor).GetFacultyAsync(facultyId, offering.TermId, default));
        Assert.Null(await Service(fixture, fixture.Instructor).ExportFacultyAsync(facultyId, offering.TermId, ReportFormat.Pdf, default));
    }

    [Fact]
    public async Task Y5_29_DepartmentReportListsMissingComponentsAndKeepsFrozenValues()
    {
        await using var fixture = await ScoringFixture.CreateAsync();
        var version = await AddVersionAsync(fixture, 1, "Birinci çıktı", "İkinci çıktı");
        var offering = await AddOfferingAsync(fixture, "2023-2024", ["AAAA"], version, ExamType.Midterm);
        var course = await fixture.Context.Courses.AsNoTracking().Include(item => item.Department).SingleAsync(item => item.Id == offering.CourseId);
        fixture.Context.CourseReportSubmissions.Add(new CourseReportSubmission { Id = Guid.NewGuid(), CourseId = course.Id, Status = ReportSubmissionStatus.Submitted, SubmittedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow });
        await fixture.Context.SaveChangesAsync();
        var service = Service(fixture, await AddManagerAsync(fixture, ManagementRole.Dean, course.Department.FacultyId, null));

        var open = Assert.Single((await service.GetDepartmentAsync(course.DepartmentId, offering.TermId, default))!.Courses);

        Assert.False(open.IsComplete);
        Assert.Contains("Final", open.CompletionStatus);
        Assert.Null(open.Average);
        Assert.Equal(2, open.StudentCount);

        await new TermResultFreezer(fixture.Context).FreezeAsync(offering.TermId, default);
        var term = await fixture.Context.Terms.SingleAsync(item => item.Id == offering.TermId);
        term.Status = TermStatus.Closed;
        await fixture.Context.SaveChangesAsync();

        var closed = Assert.Single((await service.GetDepartmentAsync(course.DepartmentId, offering.TermId, default))!.Courses);

        Assert.True(closed.IsFrozen);
        Assert.False(closed.IsComplete);
        Assert.Contains("Final", closed.CompletionStatus);
    }

    private static async Task<(Offering Offering, Guid DepartmentId, Guid FacultyId)> PrepareAsync(ScoringFixture fixture)
    {
        var version = await AddVersionAsync(fixture, 1, "Birinci çıktı", "İkinci çıktı");
        var offering = await AddOfferingAsync(fixture, "2023-2024", ["AAAA", "BBBB", "AABB", "AAAB"], version, ExamType.Midterm, ExamType.Final);
        var course = await fixture.Context.Courses.AsNoTracking().Include(item => item.Department).SingleAsync(item => item.Id == offering.CourseId);
        fixture.Context.CourseReportSubmissions.Add(new CourseReportSubmission { Id = Guid.NewGuid(), CourseId = course.Id, Status = ReportSubmissionStatus.Submitted, SubmittedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow });
        await fixture.Context.SaveChangesAsync();
        return (offering, course.DepartmentId, course.Department.FacultyId);
    }

    private static async Task<FixtureUser> AddManagerAsync(ScoringFixture fixture, ManagementRole role, Guid? facultyId, Guid? departmentId)
    {
        var user = new User { Id = Guid.NewGuid(), Username = Guid.NewGuid().ToString(), DisplayName = "Yönetici", CreatedAt = DateTime.UtcNow };
        fixture.Context.Users.Add(user);
        fixture.Context.RoleAssignments.Add(new RoleAssignment { Id = Guid.NewGuid(), UserId = user.Id, Role = role, FacultyId = facultyId, DepartmentId = departmentId });
        await fixture.Context.SaveChangesAsync();
        return new FixtureUser(user.Id, UserRole.Admin);
    }

    private static ManagementReportService Service(ScoringFixture fixture, SDS.Application.Security.ICurrentUser user)
    {
        return new ManagementReportService(fixture.Context, new AccessPolicy(fixture.Context, user));
    }
}
