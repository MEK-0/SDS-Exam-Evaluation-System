// İşlem kayıtları PDF dışa aktarımının filtre, yetki, satır sınırı ve denetim kaydı davranışını doğrular.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SDS.Api.Controllers;
using SDS.Application.Audit;
using SDS.Application.Reports;
using SDS.Application.Security;
using SDS.Domain.Entities;
using UglyToad.PdfPig;
using Xunit;

namespace SDS.Tests;

public sealed class AuditExportTests
{
    private const string AdjustedLabel = "Not düzeltildi";
    private const string CourseCreatedLabel = "Ders oluşturuldu";

    [Fact]
    public async Task R_AuditPdf_1_FilteredExportContainsOnlyFilteredEntries()
    {
        await using var host = await AuditScenarioHost.CreateAsync();
        await SeedAsync(host);
        host.As(AccessRole.DeanWithoutStaff);

        var file = await host.Service<IAuditQueryService>().ExportAsync(new AuditEntryQuery { Action = AuditActions.GradeAdjusted }, ReportFormat.Pdf, default);

        var text = PdfText(file.Content);
        Assert.Equal("application/pdf", file.ContentType);
        Assert.Contains(AdjustedLabel, text);
        Assert.DoesNotContain(CourseCreatedLabel, text);
        Assert.Contains("İşlem Kayıtları", text);
        Assert.Contains("Filtreler", text);
        Assert.Contains("Oluşturan", text);
        Assert.Contains("Oluşturma Tarihi", text);
        Assert.Matches(@"^islem-kayitlari-\d{8}\.pdf$", file.FileName);
    }

    [Fact]
    public async Task R_AuditPdf_1_ExportIsLandscapeA4WithRequiredColumns()
    {
        await using var host = await AuditScenarioHost.CreateAsync();
        await SeedAsync(host);
        host.As(AccessRole.DeanWithoutStaff);

        var file = await host.Service<IAuditQueryService>().ExportAsync(new AuditEntryQuery(), ReportFormat.Pdf, default);

        using var document = PdfDocument.Open(file.Content);
        var page = document.GetPage(1);
        Assert.True(page.Width > page.Height);
        var text = string.Join(" ", page.GetWords().Select(item => item.Text));
        foreach (var header in new[] { "Tarih/Saat", "Kullanıcı", "İşlem", "Kayıt", "Ders", "Eski", "Yeni", "Gerekçe" }) Assert.Contains(header, text);
        Assert.Contains("ERS101", text);
    }

    [Fact]
    public async Task R_AuditPdf_1_ExportSharesScopeWithList()
    {
        await using var host = await AuditScenarioHost.CreateAsync();
        await SeedAsync(host);
        host.As(AccessRole.ForeignDean);

        var file = await host.Service<IAuditQueryService>().ExportAsync(new AuditEntryQuery(), ReportFormat.Pdf, default);

        var text = PdfText(file.Content);
        Assert.DoesNotContain(AdjustedLabel, text);
        Assert.DoesNotContain(CourseCreatedLabel, text);
        Assert.Contains("Fakülte kaydı", text);
    }

    [Theory]
    [InlineData(AccessRole.Responsible)]
    [InlineData(AccessRole.Assistant)]
    [InlineData(AccessRole.NonStaffInstructor)]
    [InlineData(AccessRole.NoRole)]
    public async Task R_AuditPdf_2_NonManagementUserExportsOnlyOwnScopeAndExportIsLoggedAsOwn(AccessRole role)
    {
        await using var host = await AuditScenarioHost.CreateAsync();
        await SeedAsync(host);
        var before = await host.Context.AuditEntries.CountAsync();
        host.As(role);

        var file = await host.Service<IAuditQueryService>().ExportAsync(new AuditEntryQuery(), ReportFormat.Pdf, default);

        Assert.NotEmpty(file.Content);
        Assert.Equal(before + 1, await host.Context.AuditEntries.CountAsync());
        var exported = await host.Context.AuditEntries.SingleAsync(item => item.Action == AuditActions.AuditLogExported);
        Assert.Equal(host.Fixture.UserId(role), exported.ActorUserId);
        Assert.Contains("Kayıt=0/0", exported.NewValue);
    }

    [Fact]
    public void R_AuditPdf_2_ExportEndpointIsGetAndOpenToAuthenticatedUsers()
    {
        var method = typeof(AuditController).GetMethod(nameof(AuditController.Export))!;
        var authorize = typeof(AuditController).GetCustomAttributes<AuthorizeAttribute>().Single();

        Assert.Equal("export", method.GetCustomAttributes<HttpGetAttribute>().Single().Template);
        Assert.Null(authorize.Roles);
        Assert.Empty(method.GetCustomAttributes<AuthorizeAttribute>());
        Assert.Empty(method.GetCustomAttributes<AllowAnonymousAttribute>());
    }

    [Fact]
    public async Task R_AuditPdf_3_ExportAboveLimitIsTruncatedWithNote()
    {
        await using var host = await AuditScenarioHost.CreateAsync();
        var fixture = host.Fixture;
        var rows = Enumerable.Range(0, AuditExportLimits.MaxRows + 1)
            .Select(index => Entry(AuditActions.CourseCreated, "Course", null, fixture.OwnFacultyId, null, DateTime.UtcNow.AddMinutes(-index)))
            .ToList();
        host.Context.AuditEntries.AddRange(rows);
        await host.Context.SaveChangesAsync();
        host.As(AccessRole.DeanWithoutStaff);

        var file = await host.Service<IAuditQueryService>().ExportAsync(new AuditEntryQuery(), ReportFormat.Pdf, default);

        Assert.Contains("İlk 5000 kayıt gösterilmektedir, filtreyi daraltın.", PdfText(file.Content));
        var logged = await host.Context.AuditEntries.SingleAsync(item => item.Action == AuditActions.AuditLogExported);
        Assert.Contains($"Kayıt={AuditExportLimits.MaxRows}/{AuditExportLimits.MaxRows + 1}", logged.NewValue);
    }

    [Fact]
    public void R_AuditPdf_3_BuilderAddsNoteOnlyWhenTruncated()
    {
        var row = new AuditExportRow(DateTime.UtcNow, "Ali", AuditActions.CourseCreated, "Course", null, null, null, null, null);
        var within = AuditExportDocumentBuilder.Build(new AuditExportInput([row], 1, "Filtre uygulanmadı", "Ali", DateTime.UtcNow));
        var truncated = AuditExportDocumentBuilder.Build(new AuditExportInput([row], AuditExportLimits.MaxRows + 1, "Filtre uygulanmadı", "Ali", DateTime.UtcNow));

        Assert.DoesNotContain(within.Sections, item => item.Name.StartsWith("İlk ", StringComparison.Ordinal));
        Assert.StartsWith("İlk 5000 kayıt", truncated.Sections[0].Name);
    }

    [Fact]
    public async Task R_AuditPdf_4_ExportWritesAuditEntryWithFilterSummaryVisibleToScope()
    {
        await using var host = await AuditScenarioHost.CreateAsync();
        await SeedAsync(host);
        host.As(AccessRole.DeanWithoutStaff);
        var actorId = host.Fixture.UserId(AccessRole.DeanWithoutStaff);

        await host.Service<IAuditQueryService>().ExportAsync(new AuditEntryQuery { Action = AuditActions.GradeAdjusted, TargetType = "Course" }, ReportFormat.Pdf, default);

        var logged = await host.Context.AuditEntries.AsNoTracking().SingleAsync(item => item.Action == AuditActions.AuditLogExported);
        Assert.Equal(actorId, logged.ActorUserId);
        Assert.Equal(AuditTargetTypes.AuditLog, logged.TargetType);
        Assert.Contains("İşlem: Not düzeltildi", logged.NewValue);
        Assert.Contains("Kayıt türü: Ders", logged.NewValue);
        var list = await host.Service<IAuditQueryService>().GetAsync(new AuditEntryQuery { Action = AuditActions.AuditLogExported }, default);
        Assert.Single(list.Items);
    }

    [Fact]
    public async Task R_AuditPdf_1_NonPdfFormatIsRejected()
    {
        await using var host = await AuditScenarioHost.CreateAsync();
        host.As(AccessRole.DeanWithoutStaff);

        await Assert.ThrowsAsync<ArgumentException>(() => host.Service<IAuditQueryService>().ExportAsync(new AuditEntryQuery(), ReportFormat.Xlsx, default));
    }

    [Fact]
    public void R_AuditPdf_1_EveryAuditActionHasTurkishLabel()
    {
        var actions = typeof(AuditActions).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(item => item.IsLiteral && item.FieldType == typeof(string))
            .Select(item => (string)item.GetRawConstantValue()!);

        Assert.All(actions, action => Assert.NotEqual(action, AuditLabels.Action(action)));
    }

    private static async Task SeedAsync(AuditScenarioHost host)
    {
        var fixture = host.Fixture;
        var actor = fixture.UserId(AccessRole.DeanWhoIsStaff);
        host.Context.AuditEntries.AddRange(
            Entry(AuditActions.GradeAdjusted, "GradeAdjustment", actor, fixture.OwnFacultyId, fixture.CourseId, DateTime.UtcNow, "50", "60", "Kağıt yeniden okundu"),
            Entry(AuditActions.CourseCreated, "Course", actor, fixture.OwnFacultyId, fixture.OtherCourseId, DateTime.UtcNow.AddMinutes(-1)),
            Entry(AuditActions.UserCreated, "Faculty", null, fixture.ForeignFacultyId, null, DateTime.UtcNow.AddMinutes(-2), null, null, "Fakülte kaydı"));
        await host.Context.SaveChangesAsync();
    }

    private static AuditEntry Entry(string action, string targetType, Guid? actor, Guid? facultyId, Guid? courseId, DateTime createdAt, string? oldValue = null, string? newValue = null, string? reason = null)
    {
        return new AuditEntry { Id = Guid.NewGuid(), Action = action, TargetType = targetType, ActorUserId = actor, FacultyId = facultyId, CourseId = courseId, CreatedAt = createdAt, OldValue = oldValue, NewValue = newValue, Reason = reason };
    }

    private static string PdfText(byte[] content)
    {
        using var document = PdfDocument.Open(content);
        return string.Join(" ", document.GetPages().SelectMany(page => page.GetWords()).Select(item => item.Text));
    }
}
