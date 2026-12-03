// Kitapçıksız cevap anahtarlı açık uçlu sınavın tamamlanabildiğini ve öğrenme çıktısı sayfasının açıldığını sınar.
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using SDS.Application.LearningOutcomes;
using SDS.Application.OpenEnded;
using SDS.Domain.Entities;
using SDS.Infrastructure.Services;
using Xunit;

namespace SDS.Tests;

public sealed class OpenEndedCompletionTests
{
    [Fact]
    public async Task KK7_Y2_30_OpenEndedExamWithoutBookletsCompletesAndReturnsPage()
    {
        await using var setup = await TermPolicyFixture.CreateAsync();
        var examId = await setup.AddOpenEndedExamAsync();
        var openEnded = new OpenEndedService(setup.Context, setup.Dean, new AccessPolicy(setup.Context, setup.Dean), setup.Grades, new AuditLog(setup.Context, setup.Dean));
        await openEnded.SaveSettingsAsync(examId, new SaveOpenEndedSettingsRequest { QuestionCount = 2, MaximumScore = 100 }, default);
        var student = await setup.Context.ImportedStudents.AsNoTracking().SingleAsync(item => item.ExamImport.ExamId == examId);
        await openEnded.SaveGradeAsync(examId, student.Id, new OpenEndedGradeRequest { RawScore = 85, Reason = "İlk giriş" }, default);
        var outcome = await setup.Outcomes.CreateOutcomeAsync(setup.CourseId, new CreateLearningOutcomeRequest { Description = "Açık uçlu çıktı" }, default);
        var draftPage = await setup.Outcomes.GetExamPageAsync(examId, default);
        var request = new CompleteExamRequest { LearningOutcomeMappings = new SaveLearningOutcomeMappingsRequest { Mappings = [new LearningOutcomeQuestionMapInput { LearningOutcomeId = outcome!.Id, QuestionNumbers = [1] }] } };

        var response = await setup.Outcomes.CompleteExamAsync(examId, request, default);

        Assert.False(draftPage!.IsComplete);
        Assert.Empty(draftPage.BookletMappings);
        Assert.True(response!.IsComplete);
        Assert.False(response.IsMultipleChoice);
        Assert.Empty(response.BookletMappings);
        Assert.Equal(new[] { 1 }, Assert.Single(response.QuestionMappings).QuestionNumbers);
        Assert.Equal(ExamStatus.Completed, (await setup.Context.Exams.AsNoTracking().SingleAsync(item => item.Id == examId)).Status);
        Assert.NotNull(await setup.Analysis.GetAsync(examId, null, default));
    }
}
