// Yalnız ad soyadla gelen koordinatörün uçtan uca akışını ve geçersiz sayısal alan hatalarını doğrular.
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using SDS.Application.Bologna;
using SDS.Application.Coordinators;
using SDS.Application.Courses;
using SDS.Application.Security;
using SDS.Domain.Entities;
using SDS.Infrastructure.Importing;
using SDS.Infrastructure.Seeding;
using SDS.Infrastructure.Services;
using Xunit;

namespace SDS.Tests;

public sealed class BolognaCoordinatorImportTests
{
    private const string Code = "KUR101";
    private const string Username = "kurgu.ornekoglu@sds.local";
    private const AccessRole Head = AccessRole.OwnDepartmentHead;

    [Fact]
    public async Task Y2_10_ExcelNameOnlyCoordinatorBecomesResponsibleAfterAccountCreation()
    {
        await using var fixture = await AccessFixture.CreateAsync();
        var import = Import(fixture);

        var preview = await import.PreviewFromFileAsync(fixture.OwnDepartmentId, Excel("1", "Kurgu Örnekoğlu"), "ders.xlsx", default);

        Assert.True(Assert.Single(preview.Courses, item => item.Code == Code).CoordinatorChanged);
        Assert.Equal(Username, Assert.Single(preview.MissingCoordinators).Username);

        await import.ApplyAsync(fixture.OwnDepartmentId, new ApplyBolognaRequest { PreviewId = preview.PreviewId, CourseCodes = [Code] }, default);
        fixture.Context.ChangeTracker.Clear();

        var catalog = await fixture.Context.CatalogCourses.AsNoTracking().SingleAsync(item => item.Code == Code);
        Assert.Equal(Username, catalog.CoordinatorUsername);
        Assert.Equal("Kurgu Örnekoğlu", catalog.CoordinatorName);
        var options = new CredentialOptions();
        var accounts = new CoordinatorAccountService(fixture.Context, fixture.Policy(Head), new AuditLog(fixture.Context, fixture.User(Head)), new TemporaryPasswordFile(options), options);
        var missing = Assert.Single(await accounts.GetMissingAsync(fixture.OwnDepartmentId, default));
        Assert.Equal(Username, missing.Username);
        Assert.Equal([Code], missing.CourseCodes);

        var response = await accounts.CreateAccountsAsync(fixture.OwnDepartmentId, new CreateCoordinatorAccountsRequest { Usernames = [Username] }, default);
        var courses = new CourseService(fixture.Context, fixture.User(Head), fixture.Policy(Head), new AuditLog(fixture.Context, fixture.User(Head)));
        var course = await courses.CreateCourseAsync(new CreateCourseRequest { CatalogCourseId = catalog.Id, TermId = fixture.TermId }, default);

        var staff = await fixture.Context.CourseStaff.SingleAsync(item => item.CourseId == course.Id);
        Assert.Equal(Assert.Single(response.Created).UserId, staff.UserId);
        Assert.Equal(CourseStaffKind.Responsible, staff.Kind);
    }

    [Fact]
    public async Task Y2_10_JsonNameOnlyCoordinatorGetsDerivedUsername()
    {
        var json = """{ "courses": [ { "code": "KUR101", "name": "Kurgu Ders", "coordinatorUsername": "", "coordinatorName": "Kurgu Örnekoğlu" } ] }""";

        var catalog = await new BolognaJsonSource(Text(json)).ReadAsync(default);

        var course = Assert.Single(catalog.Courses);
        Assert.Equal(Username, course.CoordinatorUsername);
        Assert.Equal("Kurgu Örnekoğlu", course.CoordinatorName);
    }

    [Theory]
    [InlineData("3000000000")]
    [InlineData("-3000000000")]
    [InlineData("1.5")]
    [InlineData("13")]
    public async Task Y1_2_JsonInvalidSemesterIsReportedPerRow(string semester)
    {
        var json = $$"""{ "courses": [ { "code": "KUR101", "name": "Kurgu Ders", "semester": {{semester}} } ] }""";

        var exception = await Assert.ThrowsAsync<ImportValidationException>(() => new BolognaJsonSource(Text(json)).ReadAsync(default));

        Assert.StartsWith("1. ders (KUR101): Yarıyıl", Assert.Single(exception.Errors));
    }

    [Theory]
    [InlineData("3000000000")]
    [InlineData("99999999999999999999999999999999")]
    [InlineData("1,5")]
    public async Task Y1_2_ExcelInvalidSemesterIsReportedPerRow(string semester)
    {
        var exception = await Assert.ThrowsAsync<ImportValidationException>(() => new BolognaExcelSource(Excel(semester, "")).ReadAsync(default));

        Assert.StartsWith("Dersler satır 2: Yarıyıl", Assert.Single(exception.Errors));
    }

    private static BolognaImportService Import(AccessFixture fixture)
    {
        return new BolognaImportService(
            fixture.Context,
            fixture.User(Head),
            fixture.Policy(Head),
            new AuditLog(fixture.Context, fixture.User(Head)),
            new FakeLiveBolognaSource(),
            new BolognaOptions { DepartmentName = InstitutionDefaults.DepartmentName });
    }

    private static MemoryStream Excel(string semester, string coordinatorName)
    {
        using var workbook = new XLWorkbook(new MemoryStream(BolognaExcelSource.CreateTemplate()));
        var sheet = workbook.Worksheet(BolognaExcelSource.CourseSheet);
        var values = new[] { Code, "Kurgu Ders", semester, "Güz", "6", "", "Zorunlu", "", coordinatorName };
        for (var column = 0; column < values.Length; column++) sheet.Cell(2, column + 1).Value = values[column];
        var stream = new MemoryStream();
        workbook.SaveAs(stream);
        stream.Position = 0;
        return stream;
    }

    private static MemoryStream Text(string value) => new(Encoding.UTF8.GetBytes(value));
}
