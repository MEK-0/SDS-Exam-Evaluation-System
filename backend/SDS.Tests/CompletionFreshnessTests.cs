// H20: eşleştirme ya da cevap anahtarı son hesaplamadan sonra değişen çoktan seçmeli sınavın yeniden hesaplanmadan tamamlanamadığını doğrular.
using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using SDS.Application.LearningOutcomes;
using SDS.Application.Matching;
using SDS.Domain.Entities;
using SDS.Infrastructure.Services;
using Xunit;

namespace SDS.Tests;

public sealed class CompletionFreshnessTests
{
    private const string First = "100000001";
    private const string Second = "100000002";

    [Fact]
    public async Task H20_CompleteAfterMatchingChangeRequiresRecalculation()
    {
        await using var fixture = await CreateCalculatedAsync();
        var matching = Matching(fixture);
        var firstStudent = await StudentIdAsync(fixture, First);
        var secondStudent = await StudentIdAsync(fixture, Second);
        var firstRecord = await RecordIdAsync(fixture, First);
        var secondRecord = await RecordIdAsync(fixture, Second);
        await matching.CreateManualAsync(fixture.ExamId, new ManualMatchRequest { ImportedStudentId = firstStudent, OpticalExamRecordId = secondRecord }, default);
        await matching.CreateManualAsync(fixture.ExamId, new ManualMatchRequest { ImportedStudentId = secondStudent, OpticalExamRecordId = firstRecord }, default);
        await matching.ConfirmAsync(fixture.ExamId, default);
        var request = await CompleteRequestAsync(fixture);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => fixture.Outcomes.CompleteExamAsync(fixture.ExamId, request, default));

        Assert.Contains("yeniden hesaplayın", error.Message);
        Assert.Equal(ExamStatus.Draft, await StatusAsync(fixture));
        await fixture.CalculateAsync();
        await fixture.Outcomes.CompleteExamAsync(fixture.ExamId, request, default);
        Assert.Equal(ExamStatus.Completed, await StatusAsync(fixture));
        Assert.Equal(50m, await FinalizedScoreAsync(fixture, firstStudent));
        Assert.Equal(100m, await FinalizedScoreAsync(fixture, secondStudent));
    }

    [Fact]
    public async Task H20_CompleteAfterAnswerKeyChangeRequiresRecalculation()
    {
        await using var fixture = await CreateCalculatedAsync();
        await fixture.SaveKeyAsync(ScoringFixture.KeyRequest(100, 4, ("A", "AABB")));
        var request = await CompleteRequestAsync(fixture);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => fixture.Outcomes.CompleteExamAsync(fixture.ExamId, request, default));

        Assert.Contains("yeniden hesaplayın", error.Message);
        Assert.Equal(ExamStatus.Draft, await StatusAsync(fixture));
        await fixture.CalculateAsync();
        await fixture.Outcomes.CompleteExamAsync(fixture.ExamId, request, default);
        Assert.Equal(ExamStatus.Completed, await StatusAsync(fixture));
        Assert.Equal(50m, await FinalizedScoreAsync(fixture, await StudentIdAsync(fixture, First)));
    }

    private static async Task<ScoringFixture> CreateCalculatedAsync()
    {
        var fixture = await ScoringFixture.CreateAsync();
        await fixture.SaveKeyAsync(ScoringFixture.KeyRequest(100, 4, ("A", "AAAA")));
        await fixture.AddStudentAsync(First, "A", "AAAA");
        await fixture.AddStudentAsync(Second, "A", "AABB");
        await Matching(fixture).RunAsync(fixture.ExamId, default);
        await Matching(fixture).ConfirmAsync(fixture.ExamId, default);
        await fixture.CalculateAsync();
        return fixture;
    }

    private static StudentMatchingService Matching(ScoringFixture fixture)
    {
        return new StudentMatchingService(fixture.Context, fixture.Instructor, new AccessPolicy(fixture.Context, fixture.Instructor), new AuditLog(fixture.Context, fixture.Instructor));
    }

    private static async Task<CompleteExamRequest> CompleteRequestAsync(ScoringFixture fixture)
    {
        var outcome = await fixture.Outcomes.CreateOutcomeAsync(fixture.CourseId, new CreateLearningOutcomeRequest { Description = "Temel kavramları uygular" }, default);
        return new CompleteExamRequest
        {
            LearningOutcomeMappings = new SaveLearningOutcomeMappingsRequest
            {
                Mappings = [new LearningOutcomeQuestionMapInput { LearningOutcomeId = outcome!.Id, QuestionNumbers = [1, 2] }]
            }
        };
    }

    private static Task<Guid> StudentIdAsync(ScoringFixture fixture, string number)
    {
        return fixture.Context.ImportedStudents.Where(item => item.StudentNumber == number).Select(item => item.Id).SingleAsync();
    }

    private static Task<Guid> RecordIdAsync(ScoringFixture fixture, string number)
    {
        return fixture.Context.OpticalExamRecords.Where(item => item.StudentNumber == number).Select(item => item.Id).SingleAsync();
    }

    private static Task<ExamStatus> StatusAsync(ScoringFixture fixture)
    {
        return fixture.Context.Exams.AsNoTracking().Where(item => item.Id == fixture.ExamId).Select(item => item.Status).SingleAsync();
    }

    private static Task<decimal?> FinalizedScoreAsync(ScoringFixture fixture, Guid studentId)
    {
        return fixture.Context.ExamResults.AsNoTracking().Where(item => item.ImportedStudentId == studentId).Select(item => item.FinalizedScore).SingleAsync();
    }
}
