// T5a-05/KK4: seçili şablonda geçerli öğrenci kaydı çıkmayınca uyan şablonun önerildiğini ve onaysız hiçbir şeyin değişmediğini sınar.
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using SDS.Application.Imports;
using SDS.Application.Security;
using SDS.Domain.Entities;
using SDS.Infrastructure.Importing;
using SDS.Infrastructure.Seeding;
using SDS.Infrastructure.Services;
using Xunit;

namespace SDS.Tests;

public sealed class OpticalTemplateSuggestionTests
{
    private const string MatchingFile = "100000001AABCDA\n100000002AABCDB\n";
    private const string FarBookletFile = "100000001                                         AABCDA\n";

    [Fact]
    public async Task KK4_K11_SuggestsMatchingTemplateWhenNoValidRecords()
    {
        await using var fixture = await CreateWithWrongTemplateAsync();

        var response = await ImportAsync(fixture, MatchingFile);

        Assert.Equal(0, response.ValidOpticalRecordCount);
        Assert.NotEmpty(response.Issues);
        var suggestion = response.TemplateSuggestion!;
        Assert.Equal(fixture.TemplateId, suggestion.TemplateId);
        Assert.Equal(2, suggestion.ValidRecordCount);
        Assert.Equal(2, suggestion.TotalRecordCount);
        Assert.Equal(2, suggestion.MatchedStudentCount);
        Assert.Equal($"{suggestion.TemplateName} şablonuyla 2/2 geçerli, geçilsin mi?", suggestion.Message);
    }

    [Fact]
    public async Task KK4_K11_TieIsBrokenByClassListMatches()
    {
        await using var fixture = await CreateWithWrongTemplateAsync();
        await AddTemplateAsync(fixture, "AAA kısa numara", null, bookletStart: 9, numberLength: 8);

        var response = await ImportAsync(fixture, MatchingFile);

        Assert.Equal(fixture.TemplateId, response.TemplateSuggestion!.TemplateId);
    }

    [Fact]
    public async Task KK4_K11_NoSuggestionWhenSomeRecordsValid()
    {
        await using var fixture = await AccessFixture.CreateAsync();

        var response = await ImportAsync(fixture, MatchingFile + "bozuk\n");

        Assert.Equal(2, response.ValidOpticalRecordCount);
        Assert.Null(response.TemplateSuggestion);
    }

    [Fact]
    public async Task KK4_K11_NoSuggestionWhenNoTemplateFits()
    {
        await using var fixture = await CreateWithWrongTemplateAsync();

        var response = await ImportAsync(fixture, "x\ny\n");

        Assert.Null(response.TemplateSuggestion);
        Assert.NotEmpty(response.Issues);
    }

    [Fact]
    public async Task KK4_K36_OtherFacultyTemplatesNotTried()
    {
        await using var fixture = await CreateWithWrongTemplateAsync();
        await AddTemplateAsync(fixture, "Yabancı fakülte şablonu", fixture.ForeignFacultyId, bookletStart: 50);

        var response = await ImportAsync(fixture, FarBookletFile);

        Assert.Null(response.TemplateSuggestion);
        Assert.DoesNotContain(response.Issues, item => item.Message.Contains("Yabancı"));
    }

    [Fact]
    public async Task KK4_K36_OwnFacultyTemplateIsTried()
    {
        await using var fixture = await CreateWithWrongTemplateAsync();
        var own = await AddTemplateAsync(fixture, "Kendi fakülte şablonu", fixture.OwnFacultyId, bookletStart: 50);

        var response = await ImportAsync(fixture, FarBookletFile);

        Assert.Equal(own, response.TemplateSuggestion!.TemplateId);
    }

    [Fact]
    public async Task KK4_K11_TemplateNotChangedWithoutApproval()
    {
        await using var fixture = await CreateWithWrongTemplateAsync();
        var before = await BoundVersionAsync(fixture);

        var response = await ImportAsync(fixture, MatchingFile);

        Assert.NotNull(response.TemplateSuggestion);
        Assert.Equal(before, await BoundVersionAsync(fixture));
        Assert.False(await fixture.Context.AuditEntries.AnyAsync(item => item.Action == AuditActions.OpticalTemplateBound));
    }

    [Fact]
    public async Task KK4_K11_ApprovedSuggestionAllowsReuploadOfSameFile()
    {
        await using var fixture = await CreateWithWrongTemplateAsync();
        var suggestion = (await ImportAsync(fixture, MatchingFile)).TemplateSuggestion!;
        var templates = Templates(fixture);
        await Assert.ThrowsAsync<InvalidOperationException>(() => templates.BindToExamAsync(fixture.ExamId, suggestion.TemplateId, default));

        await Imports(fixture).RemoveAsync(fixture.ExamId, "optical", null, default);
        await templates.BindToExamAsync(fixture.ExamId, suggestion.TemplateId, default);
        var response = await ImportAsync(fixture, MatchingFile);

        Assert.Equal(2, response.ValidOpticalRecordCount);
        Assert.Equal(2, response.StudentCount);
        Assert.Null(response.TemplateSuggestion);
    }

    [Fact]
    public async Task KK4_K11_SeededTemplatesSuggestSampleLayoutForAnonymizedSampleFile()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        await new OpticalTemplateSeeder(fixture.Context).SeedAsync(default);
        var versionId = await fixture.Context.OpticalTemplateVersions.Where(item => item.OpticalTemplate.Name == "Selçuk Standart Optik Form").Select(item => item.Id).SingleAsync();
        var exam = await fixture.Context.Exams.SingleAsync(item => item.Id == fixture.ExamId);
        exam.OpticalTemplateVersionId = versionId;
        fixture.Context.ExamImports.Remove(await fixture.Context.ExamImports.SingleAsync(item => item.ExamId == fixture.ExamId));
        await fixture.Context.SaveChangesAsync();
        await using var optical = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "optik-ornek-anonim.txt"));
        await using var classList = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "sinif-listesi-ornek-anonim.xlsx"));

        var response = await Imports(fixture).ImportAsync(fixture.ExamId, optical, "optik.txt", [new ClassListFileInput(classList, "sinif.xlsx")], default);

        Assert.Equal(0, response.ValidOpticalRecordCount);
        Assert.Equal("Örnek dosya düzeni (ornek_optik_cikti.txt) şablonuyla 15/15 geçerli, geçilsin mi?", response.TemplateSuggestion!.Message);
    }

    private static async Task<AccessFixture> CreateWithWrongTemplateAsync()
    {
        var fixture = await AccessFixture.CreateAsync();
        var versionId = TestOpticalTemplates.AddVersion(fixture.Context, bookletTypeStart: 40, answersStart: 41, answersLength: 5);
        var exam = await fixture.Context.Exams.SingleAsync(item => item.Id == fixture.ExamId);
        exam.OpticalTemplateVersionId = versionId;
        var import = await fixture.Context.ExamImports.SingleAsync(item => item.ExamId == fixture.ExamId);
        fixture.Context.ExamImports.Remove(import);
        await fixture.Context.SaveChangesAsync();
        fixture.Context.ChangeTracker.Clear();
        return fixture;
    }

    private static async Task<Guid> AddTemplateAsync(AccessFixture fixture, string name, Guid? facultyId, int bookletStart, int numberLength = 9)
    {
        var versionId = TestOpticalTemplates.AddVersion(fixture.Context, studentNumberLength: numberLength, bookletTypeStart: bookletStart, answersStart: bookletStart + 1, answersLength: 5);
        await fixture.Context.SaveChangesAsync();
        var template = await fixture.Context.OpticalTemplates.SingleAsync(item => item.Versions.Any(version => version.Id == versionId));
        template.Name = name;
        template.FacultyId = facultyId;
        await fixture.Context.SaveChangesAsync();
        return template.Id;
    }

    private static Task<Guid> BoundVersionAsync(AccessFixture fixture) => fixture.Context.Exams.AsNoTracking().Where(item => item.Id == fixture.ExamId).Select(item => item.OpticalTemplateVersionId).SingleAsync();

    private static StudentDataImportService Imports(AccessFixture fixture)
    {
        var user = fixture.User(AccessRole.Responsible);
        return new StudentDataImportService(fixture.Context, fixture.Policy(AccessRole.Responsible), new OpticalFileParser(), new ClassListParser(), new AuditLog(fixture.Context, user));
    }

    private static OpticalTemplateService Templates(AccessFixture fixture)
    {
        var user = fixture.User(AccessRole.Responsible);
        return new OpticalTemplateService(fixture.Context, user, fixture.Policy(AccessRole.Responsible), new AuditLog(fixture.Context, user));
    }

    private static async Task<ImportPreviewResponse> ImportAsync(AccessFixture fixture, string optical)
    {
        using var opticalStream = new MemoryStream(Encoding.UTF8.GetBytes(optical));
        using var classList = ClassList();
        return await Imports(fixture).ImportAsync(fixture.ExamId, opticalStream, "optik.txt", [new ClassListFileInput(classList, "sinif.xlsx")], default);
    }

    private static MemoryStream ClassList()
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.AddWorksheet("Sayfa");
        string[][] rows = [["Öğrenci No", "Ad", "Soyad"], ["100000001", "Ali", "Kaya"], ["100000002", "Ayşe", "Demir"]];
        for (var row = 0; row < rows.Length; row++)
        {
            for (var column = 0; column < rows[row].Length; column++) sheet.Cell(row + 1, column + 1).Value = rows[row][column];
        }

        var stream = new MemoryStream();
        workbook.SaveAs(stream);
        stream.Position = 0;
        return stream;
    }
}
