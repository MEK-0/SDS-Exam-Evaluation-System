// KK7: arşivlenmiş dönemdeki dersin başka döneme ya da akademik yıla taşınamadığını sınar.
using System;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using SDS.Application.Courses;
using SDS.Domain.Entities;
using SDS.Infrastructure.Services;
using Xunit;

namespace SDS.Tests;

public sealed class ArchivedCourseMoveTests
{
    [Fact]
    public async Task KK7_Y6_12_ArchivedCourseCannotBeMovedToAnotherTerm()
    {
        await using var setup = await TermPolicyFixture.CreateAsync();
        var target = await setup.AddTermAsync("2027-2028", TermSeason.Fall);
        await setup.SetTermStatusAsync(setup.TermId, TermStatus.Archived);
        var before = await setup.Context.Courses.AsNoTracking().SingleAsync(item => item.Id == setup.CourseId);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => Courses(setup).UpdateCourseAsync(setup.CourseId, Request("Taşınan ders", target.AcademicYearId), default));

        Assert.Equal("Arşivlenmiş dönemdeki ders başka bir döneme veya akademik yıla taşınamaz.", error.Message);
        setup.Context.ChangeTracker.Clear();
        var after = await setup.Context.Courses.AsNoTracking().SingleAsync(item => item.Id == setup.CourseId);
        Assert.Equal(before.TermId, after.TermId);
        Assert.Equal(before.AcademicYearId, after.AcademicYearId);
        Assert.Equal(before.Name, after.Name);
        Assert.Equal(0, await setup.Context.AuditEntries.CountAsync());
    }

    [Fact]
    public async Task KK7_Y6_12_OpenCourseCanStillBeMoved()
    {
        await using var setup = await TermPolicyFixture.CreateAsync();
        var target = await setup.AddTermAsync("2027-2028", TermSeason.Fall);

        var response = await Courses(setup).UpdateCourseAsync(setup.CourseId, Request("Taşınan ders", target.AcademicYearId), default);

        Assert.Equal(target.Id, response!.TermId);
    }

    private static CourseService Courses(TermPolicyFixture setup)
    {
        return new CourseService(setup.Context, setup.Head, new AccessPolicy(setup.Context, setup.Head), new AuditLog(setup.Context, setup.Head));
    }

    private static UpdateCourseRequest Request(string name, Guid academicYearId)
    {
        return new UpdateCourseRequest { Code = "ARS101", Name = name, AcademicYearId = academicYearId };
    }
}
