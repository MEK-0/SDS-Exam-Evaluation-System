// Puan payı göçünün eski çoklu eşlemeleri soru başına toplam 100 olacak şekilde eşit böldüğünü doğrular.
using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using SDS.Application.LearningOutcomes;
using SDS.Domain.Entities;
using SDS.Infrastructure.Persistence.Migrations;
using Xunit;

namespace SDS.Tests;

public sealed class OutcomeShareMigrationTests
{
    [Fact]
    public async Task Y4_1_MigrationSplitsEqually()
    {
        await using var fixture = await ScoringFixture.CreateAsync();
        await fixture.SaveKeyAsync(ScoringFixture.KeyRequest(100, 4, ("A", "AAAA")));
        for (var index = 1; index <= 7; index++)
        {
            await fixture.Outcomes.CreateOutcomeAsync(fixture.CourseId, new CreateLearningOutcomeRequest { Description = $"Çıktı {index}" }, default);
        }
        var outcomes = (await fixture.Outcomes.GetCourseOutcomesAsync(fixture.CourseId, default))!.OrderBy(item => item.DisplayOrder).ToList();
        var questions = await fixture.Context.ExamQuestions.AsNoTracking().OrderBy(item => item.CanonicalQuestionNumber).ToListAsync();
        var counts = new[] { 1, 2, 3, 7 };
        for (var question = 0; question < counts.Length; question++)
        {
            fixture.Context.QuestionLearningOutcomes.AddRange(outcomes.Take(counts[question]).Select(outcome => new QuestionLearningOutcome
            {
                Id = Guid.NewGuid(),
                ExamId = fixture.ExamId,
                ExamQuestionId = questions[question].Id,
                LearningOutcomeId = outcome.Id
            }));
        }
        await fixture.Context.SaveChangesAsync();
        var sql = Assert.Single(new AddOutcomeSharePercent().UpOperations.OfType<SqlOperation>()).Sql;

        await fixture.Context.Database.ExecuteSqlRawAsync(sql);

        var links = await fixture.Context.QuestionLearningOutcomes.AsNoTracking().ToListAsync();
        for (var question = 0; question < counts.Length; question++)
        {
            var shares = outcomes.Take(counts[question])
                .Select(outcome => links.Single(item => item.ExamQuestionId == questions[question].Id && item.LearningOutcomeId == outcome.Id).SharePercent)
                .ToList();
            Assert.Equal(OutcomeShareRules.SplitEqually(counts[question]), shares);
        }
    }
}
