// K29: durum değiştiren her controller eyleminin işaretli olduğunu, işaretli uçların denetim kaydı yazdığını ve korumalı tablolara denetimsiz yazılmadığını yansıma ile doğrular.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SDS.Api.Controllers;
using SDS.Application.Common;
using SDS.Application.Security;
using SDS.Domain.Entities;
using Xunit;

namespace SDS.Tests;

internal static class AuditCoverage
{
    public static IReadOnlyList<MethodInfo> MutatingActions(IEnumerable<Type> controllers)
    {
        return controllers
            .SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            .Where(method => method.GetCustomAttributes<HttpPostAttribute>().Any()
                || method.GetCustomAttributes<HttpPutAttribute>().Any()
                || method.GetCustomAttributes<HttpPatchAttribute>().Any()
                || method.GetCustomAttributes<HttpDeleteAttribute>().Any())
            .ToList();
    }

    public static IReadOnlyList<Type> ProductionControllers()
    {
        return typeof(AuthController).Assembly.GetTypes().Where(type => typeof(ControllerBase).IsAssignableFrom(type) && !type.IsAbstract).ToList();
    }

    public static string Key(MethodInfo method) => $"{method.DeclaringType!.Name}.{method.Name}";

    public static IReadOnlyList<string> FindMarkingProblems(IEnumerable<MethodInfo> actions)
    {
        var problems = new List<string>();
        foreach (var action in actions)
        {
            var audited = action.GetCustomAttribute<AuditedMutationAttribute>() is not null;
            var notAudited = action.GetCustomAttribute<NotAuditedMutationAttribute>();
            if (!audited && notAudited is null) problems.Add($"{Key(action)}: [AuditedMutation] veya [NotAuditedMutation(\"gerekçe\")] işareti yok.");
            else if (audited && notAudited is not null) problems.Add($"{Key(action)}: iki işaret birden taşıyor.");
            else if (notAudited is not null && notAudited.Reason.Trim().Length < 20) problems.Add($"{Key(action)}: [NotAuditedMutation] gerekçesi çok kısa.");
        }
        return problems;
    }

    private static readonly IReadOnlySet<string> HeadOnlyActions = new HashSet<string>
    {
        "BolognaController.PreviewFromBologna",
        "BolognaController.PreviewFromFile",
        "BolognaController.Apply",
        "CoursesController.CreateCourse",
        "CoursesController.OpenTermCourses",
        "CoursesController.UpdateCourse",
        "CoursesController.AssignInstructor"
    };

    public static async Task<IReadOnlyList<string>> RunScenariosAsync(IEnumerable<MethodInfo> actions, IReadOnlyDictionary<string, Func<AuditScenarioHost, Task>> scenarios)
    {
        var problems = new List<string>();
        foreach (var action in actions)
        {
            var key = Key(action);
            var audited = action.GetCustomAttribute<AuditedMutationAttribute>() is not null;
            if (!scenarios.TryGetValue(key, out var scenario))
            {
                problems.Add($"{key}: sentetik istek senaryosu tanımlı değil.");
                continue;
            }
            await using var host = await AuditScenarioHost.CreateAsync();
            if (HeadOnlyActions.Contains(key)) host.As(AccessRole.OwnDepartmentHead);
            await scenario(host);
            if (host.Outcome is null) problems.Add($"{key}: senaryo eylemi çağırmadı.");
            else if (audited && host.Outcome.AuditEntriesAdded <= 0) problems.Add($"{key}: [AuditedMutation] işaretli ama denetim kaydı yazmadı.");
            else if (host.Outcome.UnauditedProtectedWrites.Count > 0) problems.Add($"{key}: denetim kaydı olmadan korumalı tabloya yazdı ({string.Join(", ", host.Outcome.UnauditedProtectedWrites)}).");
        }
        return problems;
    }
}

public sealed class AuditCoverageTests
{
    [Fact]
    public void K29_EveryMutatingEndpointIsMarked()
    {
        var actions = AuditCoverage.MutatingActions(AuditCoverage.ProductionControllers());

        Assert.True(actions.Count >= 50);
        Assert.Empty(AuditCoverage.FindMarkingProblems(actions));
    }

    [Fact]
    public async Task K29_EveryMutatingEndpointIsMarkedAndAudited()
    {
        var actions = AuditCoverage.MutatingActions(AuditCoverage.ProductionControllers());

        var problems = await AuditCoverage.RunScenariosAsync(actions, AuditScenarios.All);

        Assert.Empty(problems);
    }

    [Fact]
    public void K29_EveryScenarioBelongsToAnExistingEndpoint()
    {
        var keys = AuditCoverage.MutatingActions(AuditCoverage.ProductionControllers()).Select(AuditCoverage.Key).ToHashSet();

        Assert.All(AuditScenarios.All.Keys, key => Assert.Contains(key, keys));
    }

    [Fact]
    public async Task K29_UnmarkedWriteToProtectedTablesFails()
    {
        var interceptor = new ProtectedWriteInterceptor();
        await using var fixture = await AccessFixture.CreateAsync(interceptor);
        var result = new ExamResult { Id = Guid.NewGuid(), ExamId = fixture.ExamId, ImportedStudentId = await AddStudentAsync(fixture), Status = GradeStatus.Graded, CalculatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow };
        interceptor.Reset();
        fixture.Context.ExamResults.Add(result);
        await fixture.Context.SaveChangesAsync();

        Assert.Contains("ExamResult", interceptor.FindUnauditedWrites());

        interceptor.Reset();
        result.RawScore = 10;
        fixture.Context.AuditEntries.Add(new AuditEntry { Id = Guid.NewGuid(), Action = "Test", TargetType = "Exam", CreatedAt = DateTime.UtcNow });
        await fixture.Context.SaveChangesAsync();

        Assert.Empty(interceptor.FindUnauditedWrites());
    }

    [Fact]
    public async Task K29_NewEndpointIsPickedUpAutomatically()
    {
        var actions = AuditCoverage.MutatingActions([typeof(FakeController)]);

        Assert.Equal(5, actions.Count);
        var marking = AuditCoverage.FindMarkingProblems(actions);
        Assert.Contains(marking, item => item.StartsWith("FakeController.Unmarked:", StringComparison.Ordinal));
        Assert.Contains(marking, item => item.StartsWith("FakeController.BothMarked:", StringComparison.Ordinal));
        Assert.DoesNotContain(marking, item => item.StartsWith("FakeController.SilentAudited:", StringComparison.Ordinal));

        var scenarios = new Dictionary<string, Func<AuditScenarioHost, Task>>
        {
            ["FakeController.SilentAudited"] = host => host.ActAsync(() => Task.FromResult<ActionResult<ApiResponse<object>>>(new OkObjectResult(ApiResponse<object>.Ok(new { })))),
            ["FakeController.SilentProtectedWrite"] = async host =>
            {
                await host.AddMatchedStudentsAsync();
                await host.ActAsync(async () =>
                {
                    host.Context.StudentMatches.RemoveRange(host.Context.StudentMatches.Where(item => item.ExamId == host.Fixture.ExamId));
                    await host.Context.SaveChangesAsync();
                    return (ActionResult<ApiResponse<object>>)new OkObjectResult(ApiResponse<object>.Ok(new { }));
                });
            }
        };
        var runnable = actions.Where(item => item.Name is "SilentAudited" or "SilentProtectedWrite" or "MissingScenario").ToList();

        var problems = await AuditCoverage.RunScenariosAsync(runnable, scenarios);

        Assert.Contains(problems, item => item.StartsWith("FakeController.SilentAudited:", StringComparison.Ordinal) && item.Contains("denetim kaydı yazmadı", StringComparison.Ordinal));
        Assert.Contains(problems, item => item.StartsWith("FakeController.SilentProtectedWrite:", StringComparison.Ordinal) && item.Contains("korumalı tabloya", StringComparison.Ordinal));
        Assert.Contains(problems, item => item.StartsWith("FakeController.MissingScenario:", StringComparison.Ordinal) && item.Contains("senaryosu tanımlı değil", StringComparison.Ordinal));
    }

    private static async Task<Guid> AddStudentAsync(AccessFixture fixture)
    {
        var import = await fixture.Context.ExamImports.SingleAsync(item => item.ExamId == fixture.ExamId);
        var student = new ImportedStudent { Id = Guid.NewGuid(), ExamImportId = import.Id, StudentNumber = "100000001", FirstName = "Ali", LastName = "Kaya", SourceFileName = "sinif.xlsx", RowNumber = 2 };
        fixture.Context.ImportedStudents.Add(student);
        await fixture.Context.SaveChangesAsync();
        return student.Id;
    }

    private sealed class FakeController : ControllerBase
    {
        [HttpPost("a")]
        public Task<ActionResult<ApiResponse<object>>> Unmarked() => throw new NotSupportedException();

        [HttpPut("b")]
        [AuditedMutation]
        [NotAuditedMutation("Aynı anda iki işaret taşıyan sahte eylem.")]
        public Task<ActionResult<ApiResponse<object>>> BothMarked() => throw new NotSupportedException();

        [HttpDelete("c")]
        [AuditedMutation]
        public Task<ActionResult<ApiResponse<object>>> SilentAudited() => throw new NotSupportedException();

        [HttpPatch("d")]
        [NotAuditedMutation("Sahte eylem korumalı tabloya yazıp kayıt üretmez.")]
        public Task<ActionResult<ApiResponse<object>>> SilentProtectedWrite() => throw new NotSupportedException();

        [HttpPost("e")]
        [AuditedMutation]
        public Task<ActionResult<ApiResponse<object>>> MissingScenario() => throw new NotSupportedException();
    }
}
