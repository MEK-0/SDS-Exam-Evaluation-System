// Katalog dersi, değişmez öğrenme çıktısı sürümleri ve dönemlik dersin sürüm bağını doğrular.
using System;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using SDS.Application.Catalog;
using SDS.Application.Courses;
using SDS.Application.LearningOutcomes;
using SDS.Application.Security;
using SDS.Domain.Entities;
using SDS.Infrastructure.Services;
using Xunit;

namespace SDS.Tests;

public sealed class CatalogOutcomeTests
{
    [Fact]
    public async Task KK3_Y6_8_OutcomeRowsAreImmutable()
    {
        await using var fixture = await TermPolicyFixture.CreateAsync();
        await fixture.Outcomes.CreateOutcomeAsync(fixture.CourseId, Request("İlk çıktı"), default);
        fixture.Context.ChangeTracker.Clear();

        var outcome = await fixture.Context.LearningOutcomes.SingleAsync();
        outcome.Description = "Değiştirilmiş çıktı";
        await Assert.ThrowsAsync<InvalidOperationException>(() => fixture.Context.SaveChangesAsync());
        fixture.Context.ChangeTracker.Clear();

        fixture.Context.LearningOutcomes.Remove(await fixture.Context.LearningOutcomes.SingleAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(() => fixture.Context.SaveChangesAsync());
        fixture.Context.ChangeTracker.Clear();

        var version = await fixture.Context.LearningOutcomeSetVersions.SingleAsync();
        version.Source = LearningOutcomeSource.Json;
        await Assert.ThrowsAsync<InvalidOperationException>(() => fixture.Context.SaveChangesAsync());
    }

    [Fact]
    public async Task KK3_Y6_8_ManualAddCreatesNewVersion()
    {
        await using var fixture = await TermPolicyFixture.CreateAsync();
        var first = await fixture.Outcomes.CreateOutcomeAsync(fixture.CourseId, Request("İlk çıktı"), default);
        var second = await fixture.Outcomes.CreateOutcomeAsync(fixture.CourseId, Request("İkinci çıktı"), default);

        var versions = await fixture.Context.LearningOutcomeSetVersions.AsNoTracking().Include(item => item.Outcomes).OrderBy(item => item.VersionNo).ToListAsync();
        var course = await fixture.Context.Courses.AsNoTracking().SingleAsync(item => item.Id == fixture.CourseId);

        Assert.Equal([1, 2], versions.Select(item => item.VersionNo));
        Assert.Equal(versions[1].Id, course.OutcomeSetVersionId);
        Assert.Equal(first!.Id, Assert.Single(versions[0].Outcomes).Id);
        Assert.Equal(["D.Ö.Ç.1", "D.Ö.Ç.2"], versions[1].Outcomes.OrderBy(item => item.DisplayOrder).Select(item => item.Code));
        Assert.Equal("D.Ö.Ç.2", second!.Code);
        Assert.Equal(2, (await fixture.Outcomes.GetCourseOutcomesAsync(fixture.CourseId, default))!.Count);
        Assert.Equal(2, await fixture.Context.AuditEntries.CountAsync(item => item.Action == AuditActions.LearningOutcomeAdded));
    }

    [Fact]
    public async Task KK3_Y6_8_ManualAddKeepsDraftExamMappings()
    {
        await using var fixture = await TermPolicyFixture.CreateAsync();
        var draftExamId = await AddDraftExamWithMappingAsync(fixture, "Taslak çıktısı");

        await fixture.Outcomes.CreateOutcomeAsync(fixture.CourseId, Request("Ek çıktı"), default);

        var page = await fixture.Outcomes.GetExamPageAsync(draftExamId, default);
        var mapping = Assert.Single(page!.QuestionMappings);
        Assert.Equal("Taslak çıktısı", page.Outcomes.Single(item => item.Id == mapping.LearningOutcomeId).Description);
        Assert.Equal([1], mapping.QuestionNumbers);
    }

    [Fact]
    public async Task KK3_Y6_8_CompletedExamKeepsOutcomeVersion()
    {
        await using var fixture = await TermPolicyFixture.CreateAsync();
        var examId = await fixture.CompleteExamAsync(fixture.CourseId, ExamType.Midterm, ("111111111", 80m));
        var before = JsonSerializer.Serialize((await fixture.Analysis.GetAsync(examId, null, default))!.LearningOutcomes);
        var pageBefore = await fixture.Outcomes.GetExamPageAsync(examId, default);

        await fixture.Outcomes.CreateOutcomeAsync(fixture.CourseId, Request("Sonradan eklenen"), default);

        var after = JsonSerializer.Serialize((await fixture.Analysis.GetAsync(examId, null, default))!.LearningOutcomes);
        var pageAfter = await fixture.Outcomes.GetExamPageAsync(examId, default);
        Assert.Equal(before, after);
        Assert.Equal(pageBefore!.Outcomes.Select(item => item.Id), pageAfter!.Outcomes.Select(item => item.Id));
        Assert.Equal(pageBefore.QuestionMappings.Select(item => item.LearningOutcomeId), pageAfter.QuestionMappings.Select(item => item.LearningOutcomeId));
    }

    [Fact]
    public async Task KK3_Y6_8_VersionChangeBlockedWithCompletedExam()
    {
        await using var fixture = await TermPolicyFixture.CreateAsync();
        await fixture.CompleteExamAsync(fixture.CourseId, ExamType.Midterm, ("111111111", 80m));
        var course = await fixture.Context.Courses.AsNoTracking().SingleAsync(item => item.Id == fixture.CourseId);
        var published = TestCatalog.AddVersion(fixture.Context, course.CatalogCourseId, 5, LearningOutcomeSource.Json, "Yeni tanım");
        await fixture.Context.SaveChangesAsync();
        var service = Catalog(fixture);

        var state = await service.GetOutcomeSetAsync(fixture.CourseId, default);
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.ChangeOutcomeSetAsync(fixture.CourseId, new ChangeOutcomeSetRequest { VersionId = published.Id, Confirm = true }, default));

        Assert.False(state!.CanChange);
        Assert.NotNull(state.BlockedReason);
        Assert.Equal(course.OutcomeSetVersionId, await fixture.Context.Courses.Where(item => item.Id == fixture.CourseId).Select(item => item.OutcomeSetVersionId).SingleAsync());
    }

    [Fact]
    public async Task KK3_Y6_8_VersionChangeClearsDraftMappingsAndWritesAudit()
    {
        await using var fixture = await TermPolicyFixture.CreateAsync();
        var draftExamId = await AddDraftExamWithMappingAsync(fixture, "Eski tanım");
        var course = await fixture.Context.Courses.AsNoTracking().SingleAsync(item => item.Id == fixture.CourseId);
        var published = TestCatalog.AddVersion(fixture.Context, course.CatalogCourseId, 5, LearningOutcomeSource.Json, "Yeni tanım");
        await fixture.Context.SaveChangesAsync();
        var service = Catalog(fixture);

        var state = await service.GetOutcomeSetAsync(fixture.CourseId, default);
        await Assert.ThrowsAsync<ArgumentException>(() => service.ChangeOutcomeSetAsync(fixture.CourseId, new ChangeOutcomeSetRequest { VersionId = published.Id }, default));
        var result = await service.ChangeOutcomeSetAsync(fixture.CourseId, new ChangeOutcomeSetRequest { VersionId = published.Id, Confirm = true }, default);

        Assert.True(state!.CanChange);
        Assert.Equal(1, state.DraftMappingCount);
        Assert.Equal(1, result!.RemovedMappingCount);
        Assert.Equal(draftExamId, Assert.Single(result.AffectedExams).ExamId);
        Assert.Equal(published.Id, result.OutcomeSet.BoundVersion!.Id);
        Assert.Equal(0, await fixture.Context.QuestionLearningOutcomes.CountAsync());
        Assert.Equal(1, await fixture.Context.AuditEntries.CountAsync(item => item.Action == AuditActions.OutcomeSetVersionChanged));
    }

    [Fact]
    public async Task Y6_8_NewCourseBindsCurrentCatalogVersionWithoutCopying()
    {
        await using var fixture = await TermPolicyFixture.CreateAsync();
        await fixture.Outcomes.CreateOutcomeAsync(fixture.CourseId, Request("Ortak çıktı"), default);
        var source = await fixture.Context.Courses.AsNoTracking().SingleAsync(item => item.Id == fixture.CourseId);
        var term = await fixture.AddTermAsync("2027-2028", TermSeason.Fall);
        var outcomeCount = await fixture.Context.LearningOutcomes.CountAsync();
        var courses = new CourseService(fixture.Context, fixture.Dean, new AccessPolicy(fixture.Context, fixture.Dean), new AuditLog(fixture.Context, fixture.Dean));

        var created = await courses.CreateCourseAsync(new CreateCourseRequest { Code = source.Code, Name = source.Name, AcademicYearId = term.AcademicYearId, DepartmentId = fixture.DepartmentId }, default);

        Assert.Equal(source.CatalogCourseId, created.CatalogCourseId);
        Assert.Equal(source.OutcomeSetVersionId, created.OutcomeSetVersionId);
        Assert.Equal(outcomeCount, await fixture.Context.LearningOutcomes.CountAsync());
    }

    [Fact]
    public async Task Y2_11_CatalogCourseScopedToDepartment()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        var catalogCourseId = await fixture.Context.Courses.Where(item => item.Id == fixture.CourseId).Select(item => item.CatalogCourseId).SingleAsync();
        CatalogService For(AccessRole role) => new(fixture.Context, fixture.Policy(role), new AuditLog(fixture.Context, fixture.User(role)));

        var own = await For(AccessRole.OwnDepartmentHead).GetDepartmentCoursesAsync(fixture.OwnDepartmentId, default);

        Assert.Equal("ERS101", Assert.Single(own!).Code);
        Assert.NotNull(await For(AccessRole.DeanWithoutStaff).GetCourseAsync(catalogCourseId, default));
        foreach (var role in new[] { AccessRole.OtherDepartmentHead, AccessRole.ForeignDean, AccessRole.Responsible, AccessRole.NoRole })
        {
            Assert.Null(await For(role).GetDepartmentCoursesAsync(fixture.OwnDepartmentId, default));
            Assert.Null(await For(role).GetCourseAsync(catalogCourseId, default));
        }
    }

    private static CreateLearningOutcomeRequest Request(string description) => new() { Description = description };

    private static CatalogService Catalog(TermPolicyFixture fixture)
    {
        return new CatalogService(fixture.Context, new AccessPolicy(fixture.Context, fixture.Dean), new AuditLog(fixture.Context, fixture.Dean));
    }

    private static async Task<Guid> AddDraftExamWithMappingAsync(TermPolicyFixture fixture, string description)
    {
        var examId = await fixture.AddOpenEndedExamAsync();
        var outcome = await fixture.Outcomes.CreateOutcomeAsync(fixture.CourseId, Request(description), default);
        var key = new ExamAnswerKey { Id = Guid.NewGuid(), ExamId = examId, MaximumScore = 100, QuestionCount = 1, Status = AnswerKeyStatus.Validated, UpdatedAt = DateTime.UtcNow };
        var question = new ExamQuestion { Id = Guid.NewGuid(), ExamAnswerKeyId = key.Id, CanonicalQuestionNumber = 1, Points = 100 };
        key.Questions = [question];
        fixture.Context.ExamAnswerKeys.Add(key);
        fixture.Context.QuestionLearningOutcomes.Add(new QuestionLearningOutcome { Id = Guid.NewGuid(), ExamId = examId, ExamQuestionId = question.Id, LearningOutcomeId = outcome!.Id });
        await fixture.Context.SaveChangesAsync();
        return examId;
    }
}
