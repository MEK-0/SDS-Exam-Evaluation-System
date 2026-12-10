// K21: katalogdan dönemlik ders açma, toplu açma, kod benzersizliği ve yetki kurallarını doğrular.
using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using SDS.Application.Courses;
using SDS.Application.Security;
using SDS.Domain.Entities;
using SDS.Infrastructure.Services;
using Xunit;

namespace SDS.Tests;

public sealed class CourseOpeningTests
{
    [Fact]
    public async Task K21_CourseIsOpenedFromCatalog()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        var coordinator = await fixture.AddUserAsync("kurgu.ornekoglu", fixture.OwnDepartmentId);
        var catalog = TestCatalog.AddCatalogCourse(fixture.Context, fixture.OwnDepartmentId, "KAT101", "Katalog dersi");
        catalog.CoordinatorUserId = coordinator.Id;
        var version = TestCatalog.AddVersion(fixture.Context, catalog.Id, 1, LearningOutcomeSource.Json, "Temel kavramları açıklar");
        await fixture.Context.SaveChangesAsync();

        var created = await Courses(fixture, AccessRole.OwnDepartmentHead)
            .CreateCourseAsync(new CreateCourseRequest { CatalogCourseId = catalog.Id, TermId = fixture.TermId }, default);

        Assert.Equal("KAT101", created.Code);
        Assert.Equal("Katalog dersi", created.Name);
        Assert.Equal(fixture.OwnDepartmentId, created.DepartmentId);
        Assert.Equal(version.Id, created.OutcomeSetVersionId);
        var staff = await fixture.Context.CourseStaff.SingleAsync(item => item.CourseId == created.Id);
        Assert.Equal(coordinator.Id, staff.UserId);
        Assert.Equal(CourseStaffKind.Responsible, staff.Kind);
        Assert.Equal(1, await fixture.Context.AuditEntries.CountAsync(item => item.Action == AuditActions.CourseCreated && item.CourseId == created.Id));
        await Assert.ThrowsAsync<InvalidOperationException>(() => Courses(fixture, AccessRole.OwnDepartmentHead)
            .CreateCourseAsync(new CreateCourseRequest { CatalogCourseId = catalog.Id, TermId = fixture.TermId }, default));
    }

    [Fact]
    public async Task K21_ChosenResponsibleReplacesCoordinator()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        var coordinator = await fixture.AddUserAsync("kurgu.ornekoglu", fixture.OwnDepartmentId);
        var catalog = TestCatalog.AddCatalogCourse(fixture.Context, fixture.OwnDepartmentId, "KAT102");
        catalog.CoordinatorUserId = coordinator.Id;
        await fixture.Context.SaveChangesAsync();
        var service = Courses(fixture, AccessRole.OwnDepartmentHead);

        await Assert.ThrowsAsync<ArgumentException>(() => service.CreateCourseAsync(new CreateCourseRequest { CatalogCourseId = catalog.Id, TermId = fixture.TermId, ResponsibleUserId = Guid.NewGuid() }, default));
        var created = await service.CreateCourseAsync(new CreateCourseRequest { CatalogCourseId = catalog.Id, TermId = fixture.TermId, ResponsibleUserId = fixture.SecondNewcomerId }, default);

        Assert.Equal(fixture.SecondNewcomerId, (await fixture.Context.CourseStaff.SingleAsync(item => item.CourseId == created.Id)).UserId);
    }

    [Fact]
    public async Task K21_ClosedTermAndPassiveCatalogCourseAreRejected()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        var passive = TestCatalog.AddCatalogCourse(fixture.Context, fixture.OwnDepartmentId, "KAT103");
        passive.IsActive = false;
        var active = TestCatalog.AddCatalogCourse(fixture.Context, fixture.OwnDepartmentId, "KAT104");
        var service = Courses(fixture, AccessRole.OwnDepartmentHead);
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.CreateCourseAsync(new CreateCourseRequest { CatalogCourseId = passive.Id, TermId = fixture.TermId }, default));
        var term = await fixture.Context.Terms.SingleAsync(item => item.Id == fixture.TermId);
        term.Status = TermStatus.Closed;
        await fixture.Context.SaveChangesAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.CreateCourseAsync(new CreateCourseRequest { CatalogCourseId = active.Id, TermId = fixture.TermId }, default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.OpenTermCoursesAsync(new OpenTermCoursesRequest { DepartmentId = fixture.OwnDepartmentId, TermId = fixture.TermId }, default));
    }

    [Fact]
    public async Task K21_BulkOpenIsIdempotentAndAssignsCoordinator()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        var coordinator = await fixture.AddUserAsync("kurgu.ornekoglu", fixture.OwnDepartmentId);
        var withCoordinator = TestCatalog.AddCatalogCourse(fixture.Context, fixture.OwnDepartmentId, "GUZ101", season: TermSeason.Fall);
        withCoordinator.CoordinatorUsername = coordinator.Username;
        var withoutAccount = TestCatalog.AddCatalogCourse(fixture.Context, fixture.OwnDepartmentId, "GUZ102", season: TermSeason.Fall);
        withoutAccount.CoordinatorUsername = "hayali.sinamaci@sds.local";
        withoutAccount.CoordinatorName = "Hayali Sınamacı";
        TestCatalog.AddCatalogCourse(fixture.Context, fixture.OwnDepartmentId, "BHR101", season: TermSeason.Spring);
        TestCatalog.AddCatalogCourse(fixture.Context, fixture.OwnDepartmentId, "PAS101", season: TermSeason.Fall).IsActive = false;
        await fixture.Context.SaveChangesAsync();
        var service = Courses(fixture, AccessRole.OwnDepartmentHead);
        var request = new OpenTermCoursesRequest { DepartmentId = fixture.OwnDepartmentId, TermId = fixture.TermId };

        var first = await service.OpenTermCoursesAsync(request, default);
        var second = await service.OpenTermCoursesAsync(request, default);

        Assert.Equal((2, 2, 0), (first.CandidateCount, first.OpenedCount, first.SkippedCount));
        Assert.Equal("GUZ102", Assert.Single(first.WithoutResponsible).Code);
        Assert.Equal((2, 0, 2), (second.CandidateCount, second.OpenedCount, second.SkippedCount));
        var opened = await fixture.Context.Courses.Include(item => item.Staff).Where(item => item.Code.StartsWith("GUZ")).ToListAsync();
        Assert.Equal(2, opened.Count);
        Assert.Equal(coordinator.Id, Assert.Single(opened.Single(item => item.Code == "GUZ101").Staff).UserId);
        Assert.Empty(opened.Single(item => item.Code == "GUZ102").Staff);
        Assert.False(await fixture.Context.Courses.AnyAsync(item => item.Code == "BHR101" || item.Code == "PAS101"));
    }

    [Fact]
    public async Task K21_InstructorCannotOpenCourse()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        var catalog = TestCatalog.AddCatalogCourse(fixture.Context, fixture.OwnDepartmentId, "GUZ201", season: TermSeason.Fall);
        var courseCount = await fixture.Context.Courses.CountAsync();

        foreach (var role in new[] { AccessRole.Responsible, AccessRole.Assistant, AccessRole.NonStaffInstructor, AccessRole.OtherDepartmentHead, AccessRole.ForeignDean, AccessRole.NoRole })
        {
            var service = Courses(fixture, role);
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.CreateCourseAsync(new CreateCourseRequest { CatalogCourseId = catalog.Id, TermId = fixture.TermId }, default));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.OpenTermCoursesAsync(new OpenTermCoursesRequest { DepartmentId = fixture.OwnDepartmentId, TermId = fixture.TermId }, default));
        }
        Assert.Equal(courseCount, await fixture.Context.Courses.CountAsync());
    }

    [Fact]
    public async Task Y1_1_SameCodeAllowedInDifferentTermOrDepartment()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        var spring = new Term { Id = Guid.NewGuid(), AcademicYearId = fixture.AcademicYearId, Season = TermSeason.Spring, Status = TermStatus.Open };
        fixture.Context.Terms.Add(spring);
        var own = TestCatalog.AddCatalogCourse(fixture.Context, fixture.OwnDepartmentId, "ORT101");
        var other = TestCatalog.AddCatalogCourse(fixture.Context, fixture.OtherDepartmentId, "ORT101");
        var head = Courses(fixture, AccessRole.OwnDepartmentHead);
        var otherHead = Courses(fixture, AccessRole.OtherDepartmentHead);

        await head.CreateCourseAsync(new CreateCourseRequest { CatalogCourseId = own.Id, TermId = fixture.TermId }, default);
        await otherHead.CreateCourseAsync(new CreateCourseRequest { CatalogCourseId = other.Id, TermId = fixture.TermId }, default);
        await head.CreateCourseAsync(new CreateCourseRequest { CatalogCourseId = own.Id, TermId = spring.Id }, default);

        Assert.Equal(3, await fixture.Context.Courses.CountAsync(item => item.Code == "ORT101"));
        var duplicate = new Course { Id = Guid.NewGuid(), Code = "ORT101", Name = "Tekrar", AcademicYearId = fixture.AcademicYearId, DepartmentId = fixture.OwnDepartmentId, TermId = fixture.TermId, CatalogCourseId = own.Id, CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow };
        fixture.Context.Courses.Add(duplicate);
        await Assert.ThrowsAsync<DbUpdateException>(() => fixture.Context.SaveChangesAsync());
    }

    private static CourseService Courses(AccessFixture fixture, AccessRole role)
    {
        return new CourseService(fixture.Context, fixture.User(role), fixture.Policy(role), new AuditLog(fixture.Context, fixture.User(role)));
    }
}
