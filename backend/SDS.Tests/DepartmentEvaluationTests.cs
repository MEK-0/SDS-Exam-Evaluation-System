// Bölüm başkanı/dekan dönem değerlendirme listesinin yetkisini, hazır/eksik durumunu, PDF ve ZIP indirmesini ve denetim kaydını doğrular.
using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using SDS.Application.Reports;
using SDS.Application.Security;
using SDS.Domain.Entities;
using SDS.Infrastructure.Services;
using Xunit;
using static SDS.Tests.ArchiveFixture;
using static SDS.Tests.ReportTestSupport;

namespace SDS.Tests;

public sealed class DepartmentEvaluationTests
{
    private sealed record Setup(Guid TermId, Guid DepartmentId, Guid FacultyId, Guid ReadyCourseId, Guid MissingCourseId, string ReadyCode, string MissingCode);

    private static async Task<Setup> PrepareAsync(ScoringFixture fixture)
    {
        var version = await AddVersionAsync(fixture, 1, "Birinci çıktı", "İkinci çıktı");
        var offering = await AddOfferingAsync(fixture, "2023-2024", ["AAAA", "BBBB"], version, ExamType.Midterm, ExamType.Final);
        var ready = await fixture.Context.Courses.Include(item => item.Department).SingleAsync(item => item.Id == offering.CourseId);
        ready.Code = "TEST101";
        var missing = new Course
        {
            Id = Guid.NewGuid(),
            Code = "TEST202",
            Name = "Eksik Ders",
            AcademicYearId = ready.AcademicYearId,
            DepartmentId = ready.DepartmentId,
            TermId = ready.TermId,
            CatalogCourseId = ready.CatalogCourseId,
            OutcomeSetVersionId = version.Id,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };
        fixture.Context.Courses.Add(missing);
        fixture.Context.CourseStaff.Add(new CourseStaff { CourseId = missing.Id, UserId = fixture.UserId, Kind = CourseStaffKind.Responsible, CreatedAt = DateTime.UtcNow });
        await fixture.Context.SaveChangesAsync();
        await AddExamAsync(fixture, missing.Id, ExamType.Midterm, ["AAAA"], version);
        fixture.Context.CourseReportSubmissions.Add(new CourseReportSubmission { Id = Guid.NewGuid(), CourseId = ready.Id, Status = ReportSubmissionStatus.Submitted, SubmittedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow });
        await fixture.Context.SaveChangesAsync();
        return new Setup(ready.TermId, ready.DepartmentId, ready.Department.FacultyId, ready.Id, missing.Id, ready.Code, missing.Code);
    }

    private static async Task<FixtureUser> AddManagerAsync(ScoringFixture fixture, ManagementRole role, Guid? facultyId, Guid? departmentId)
    {
        var user = new User { Id = Guid.NewGuid(), Username = Guid.NewGuid().ToString(), DisplayName = "Yönetici", CreatedAt = DateTime.UtcNow };
        fixture.Context.Users.Add(user);
        fixture.Context.RoleAssignments.Add(new RoleAssignment { Id = Guid.NewGuid(), UserId = user.Id, Role = role, FacultyId = facultyId, DepartmentId = departmentId });
        await fixture.Context.SaveChangesAsync();
        return new FixtureUser(user.Id, UserRole.Admin);
    }

    private static DepartmentEvaluationService Service(ScoringFixture fixture, ICurrentUser user)
    {
        return new DepartmentEvaluationService(fixture.Context, new AccessPolicy(fixture.Context, user), new AuditLog(fixture.Context, user));
    }

    private static async Task<Guid> AddOtherDepartmentAsync(ScoringFixture fixture, Guid facultyId)
    {
        var other = new Department { Id = Guid.NewGuid(), FacultyId = facultyId, Name = "İkinci Bölüm" };
        fixture.Context.Departments.Add(other);
        await fixture.Context.SaveChangesAsync();
        return other.Id;
    }

    [Fact]
    public async Task IP9_HeadSeesOwnDepartmentCoursesWithReadyAndMissingStatus()
    {
        await using var fixture = await ScoringFixture.CreateAsync();
        var setup = await PrepareAsync(fixture);
        var head = await AddManagerAsync(fixture, ManagementRole.DepartmentHead, null, setup.DepartmentId);

        var report = (await Service(fixture, head).GetAsync(setup.DepartmentId, setup.TermId, default))!;

        Assert.Equal(2, report.Courses.Count);
        var ready = report.Courses.Single(item => item.CourseCode == "TEST101");
        var missing = report.Courses.Single(item => item.CourseCode == "TEST202");
        Assert.True(ready.TermEvaluationAvailable);
        Assert.Equal(2, ready.CompletedExamCount);
        Assert.NotNull(ready.WeightedAverage);
        Assert.NotNull(ready.SuccessRate);
        Assert.NotEmpty(ready.Instructors);
        Assert.False(missing.TermEvaluationAvailable);
        Assert.Contains("Eksik", missing.Status);
        Assert.Contains("Final", missing.Status);
        Assert.Null(missing.WeightedAverage);
        Assert.Null(missing.SuccessRate);
        Assert.Equal(1, missing.CompletedExamCount);
    }

    [Fact]
    public async Task IP9_HeadCannotSeeOtherDepartment()
    {
        await using var fixture = await ScoringFixture.CreateAsync();
        var setup = await PrepareAsync(fixture);
        var otherId = await AddOtherDepartmentAsync(fixture, setup.FacultyId);
        var head = await AddManagerAsync(fixture, ManagementRole.DepartmentHead, null, otherId);
        var service = Service(fixture, head);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.GetAsync(setup.DepartmentId, setup.TermId, default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.ExportZipAsync(setup.DepartmentId, setup.TermId, default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.ExportCoursePdfAsync(setup.DepartmentId, setup.TermId, setup.ReadyCourseId, default));
        Assert.Empty((await service.GetAsync(otherId, setup.TermId, default))!.Courses);
    }

    [Fact]
    public async Task IP9_DeanSeesAllDepartmentsInOwnFacultyButNotAnotherFaculty()
    {
        await using var fixture = await ScoringFixture.CreateAsync();
        var setup = await PrepareAsync(fixture);
        var otherId = await AddOtherDepartmentAsync(fixture, setup.FacultyId);
        var dean = await AddManagerAsync(fixture, ManagementRole.Dean, setup.FacultyId, null);
        var foreign = new Faculty { Id = Guid.NewGuid(), Name = "Yabancı Fakülte" };
        fixture.Context.Faculties.Add(foreign);
        await fixture.Context.SaveChangesAsync();
        var foreignDean = await AddManagerAsync(fixture, ManagementRole.Dean, foreign.Id, null);

        Assert.Equal(2, (await Service(fixture, dean).GetAsync(setup.DepartmentId, setup.TermId, default))!.Courses.Count);
        Assert.NotNull(await Service(fixture, dean).GetAsync(otherId, setup.TermId, default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Service(fixture, foreignDean).GetAsync(setup.DepartmentId, setup.TermId, default));
    }

    [Fact]
    public async Task IP9_InstructorWithoutManagementRoleIsForbidden()
    {
        await using var fixture = await ScoringFixture.CreateAsync();
        var setup = await PrepareAsync(fixture);
        var service = Service(fixture, fixture.Instructor);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.GetAsync(setup.DepartmentId, setup.TermId, default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.ExportZipAsync(setup.DepartmentId, setup.TermId, default));
    }

    [Fact]
    public async Task IP9_HeadCanReadCourseTermAnalysisAndExportInOwnDepartment()
    {
        await using var fixture = await ScoringFixture.CreateAsync();
        var setup = await PrepareAsync(fixture);
        var head = await AddManagerAsync(fixture, ManagementRole.DepartmentHead, null, setup.DepartmentId);
        var otherId = await AddOtherDepartmentAsync(fixture, setup.FacultyId);
        var foreignHead = await AddManagerAsync(fixture, ManagementRole.DepartmentHead, null, otherId);

        var own = new TermAnalysisService(fixture.Context, new AccessPolicy(fixture.Context, head));
        var foreign = new TermAnalysisService(fixture.Context, new AccessPolicy(fixture.Context, foreignHead));

        Assert.NotNull(await own.GetAsync(setup.ReadyCourseId, default));
        Assert.NotEmpty((await own.ExportAsync(setup.ReadyCourseId, ReportFormat.Pdf, default))!.Content);
        Assert.Null(await foreign.GetAsync(setup.ReadyCourseId, default));
    }

    [Fact]
    public async Task IP9_ZipContainsOnlyReadyCoursesAndMissingListIsCorrect()
    {
        await using var fixture = await ScoringFixture.CreateAsync();
        var setup = await PrepareAsync(fixture);
        var head = await AddManagerAsync(fixture, ManagementRole.DepartmentHead, null, setup.DepartmentId);

        var file = (await Service(fixture, head).ExportZipAsync(setup.DepartmentId, setup.TermId, default))!;

        using var archive = new ZipArchive(new MemoryStream(file.Content));
        var names = archive.Entries.Select(item => item.FullName).OrderBy(item => item, StringComparer.Ordinal).ToList();
        Assert.Equal(["TEST101-donem-degerlendirmesi.pdf", "eksikler.txt"], names);
        Assert.Equal("application/zip", file.ContentType);
        var pdf = archive.GetEntry("TEST101-donem-degerlendirmesi.pdf")!;
        using var pdfStream = new MemoryStream();
        pdf.Open().CopyTo(pdfStream);
        Assert.Contains("TEST101", PdfText(pdfStream.ToArray()));
        using var reader = new StreamReader(archive.GetEntry("eksikler.txt")!.Open());
        var text = reader.ReadToEnd();
        Assert.Contains("TEST202", text);
        Assert.Contains("Eksik: ", text);
        Assert.DoesNotContain("TEST101", text);
    }

    [Fact]
    public async Task IP9_ZipOmitsMissingListWhenEveryCourseIsReady()
    {
        await using var fixture = await ScoringFixture.CreateAsync();
        var setup = await PrepareAsync(fixture);
        fixture.Context.Courses.Remove(await fixture.Context.Courses.SingleAsync(item => item.Id == setup.MissingCourseId));
        await fixture.Context.SaveChangesAsync();
        var head = await AddManagerAsync(fixture, ManagementRole.DepartmentHead, null, setup.DepartmentId);

        var file = (await Service(fixture, head).ExportZipAsync(setup.DepartmentId, setup.TermId, default))!;

        using var archive = new ZipArchive(new MemoryStream(file.Content));
        Assert.Equal(["TEST101-donem-degerlendirmesi.pdf"], archive.Entries.Select(item => item.FullName));
    }

    [Fact]
    public async Task IP9_CoursePdfIsNamedByCodeAndMissingCourseIsRejected()
    {
        await using var fixture = await ScoringFixture.CreateAsync();
        var setup = await PrepareAsync(fixture);
        var head = await AddManagerAsync(fixture, ManagementRole.DepartmentHead, null, setup.DepartmentId);
        var service = Service(fixture, head);

        var file = (await service.ExportCoursePdfAsync(setup.DepartmentId, setup.TermId, setup.ReadyCourseId, default))!;

        Assert.Equal("TEST101-donem-degerlendirmesi.pdf", file.FileName);
        Assert.Equal("application/pdf", file.ContentType);
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.ExportCoursePdfAsync(setup.DepartmentId, setup.TermId, setup.MissingCourseId, default));
        Assert.Null(await service.ExportCoursePdfAsync(setup.DepartmentId, setup.TermId, Guid.NewGuid(), default));
    }

    [Fact]
    public async Task IP9_DownloadsAreWrittenToAuditLog()
    {
        await using var fixture = await ScoringFixture.CreateAsync();
        var setup = await PrepareAsync(fixture);
        var head = await AddManagerAsync(fixture, ManagementRole.DepartmentHead, null, setup.DepartmentId);
        var service = Service(fixture, head);

        await service.ExportZipAsync(setup.DepartmentId, setup.TermId, default);
        await service.ExportCoursePdfAsync(setup.DepartmentId, setup.TermId, setup.ReadyCourseId, default);

        var entries = await fixture.Context.AuditEntries.AsNoTracking().ToListAsync();
        var zip = entries.Single(item => item.Action == AuditActions.DepartmentEvaluationExported);
        Assert.Equal(setup.DepartmentId, zip.TargetId);
        Assert.Equal(setup.FacultyId, zip.FacultyId);
        Assert.Contains("Hazır=1; Eksik=1", zip.NewValue);
        var single = entries.Single(item => item.Action == AuditActions.CourseTermEvaluationExported);
        Assert.Equal(setup.ReadyCourseId, single.CourseId);
        Assert.Equal(head.Get().Id, single.ActorUserId);
    }
}
