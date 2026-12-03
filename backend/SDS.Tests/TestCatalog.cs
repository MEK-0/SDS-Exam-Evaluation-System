// Testlerde elle kurulan dönemlik derse zorunlu katalog dersini bağlar.
using System;
using System.Linq;
using SDS.Application.Courses;
using SDS.Domain.Entities;
using SDS.Infrastructure.Persistence;

namespace SDS.Tests;

internal static class TestCatalog
{
    public static Course WithCatalog(this Course course)
    {
        var now = DateTime.UtcNow;
        course.CatalogCourse = new CatalogCourse { Id = Guid.NewGuid(), DepartmentId = course.DepartmentId, Code = course.Code, Name = course.Name, CreatedAt = now, UpdatedAt = now };
        course.CatalogCourseId = course.CatalogCourse.Id;
        return course;
    }

    public static CatalogCourse AddCatalogCourse(SdsDbContext context, Guid departmentId, string code, string name = "Yeni ders", TermSeason? season = null)
    {
        var now = DateTime.UtcNow;
        var course = new CatalogCourse { Id = Guid.NewGuid(), DepartmentId = departmentId, Code = code, Name = name, Season = season, CreatedAt = now, UpdatedAt = now };
        context.CatalogCourses.Add(course);
        context.SaveChanges();
        return course;
    }

    public static CreateCourseRequest OpenRequest(SdsDbContext context, Guid departmentId, Guid termId, string code, string name = "Yeni ders")
    {
        return new CreateCourseRequest { CatalogCourseId = AddCatalogCourse(context, departmentId, code, name).Id, TermId = termId };
    }

    public static LearningOutcomeSetVersion AddVersion(SdsDbContext context, Guid catalogCourseId, int versionNo, LearningOutcomeSource source, params string[] descriptions)
    {
        var version = new LearningOutcomeSetVersion { Id = Guid.NewGuid(), CatalogCourseId = catalogCourseId, VersionNo = versionNo, Source = source, CreatedAt = DateTime.UtcNow };
        version.Outcomes = descriptions.Select((description, index) => new LearningOutcome { Id = Guid.NewGuid(), SetVersionId = version.Id, Code = $"D.Ö.Ç.{index + 1}", Description = description, DisplayOrder = index + 1, CreatedAt = DateTime.UtcNow }).ToList();
        context.LearningOutcomeSetVersions.Add(version);
        return version;
    }
}
