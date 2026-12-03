// Bologna JSON, Excel ve canlı HTML kaynaklarının okuma, doğrulama ve istek kurallarını doğrular.
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using ClosedXML.Excel;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using SDS.Api.Middleware;
using SDS.Application.Bologna;
using SDS.Domain.Entities;
using SDS.Infrastructure.Importing;
using Xunit;

namespace SDS.Tests;

public sealed class BolognaSourceTests
{
    [Fact]
    public void Y1_2_HtmlParserReadsCourseAndOutcomes()
    {
        var rows = BolognaHtmlParser.ParseProgram(BolognaFixtures.Read("program.html"));
        var outcomes = BolognaHtmlParser.ParseOutcomes(BolognaFixtures.Read("ders-90001.html"), "3301151");

        Assert.Equal(["3301151", "3301853"], rows.Select(item => item.Code));
        Assert.Equal(new BolognaProgramRow("90001", "3301151", "MATEMATİK-1", 1, 6, CatalogCourseType.Compulsory, "DR. ÖĞRETİM ÜYESİ KURGU ÖRNEKOĞLU"), rows[0]);
        Assert.Equal(2, rows[1].Semester);
        Assert.Equal(CatalogCourseType.Elective, rows[1].Type);
        Assert.Equal([new BolognaOutcome("D.Ö.Ç.1", "Temel sayı kümelerini tanımlayabilme"), new BolognaOutcome("D.Ö.Ç.2", "Fonksiyonların limitlerini bulabilme")], outcomes);
        Assert.Empty(BolognaHtmlParser.ParseOutcomes(BolognaFixtures.Read("ders-90003.html"), "3301853"));
    }

    [Fact]
    public void Y1_2_UnknownLayoutFails()
    {
        var program = BolognaFixtures.Read("program.html");

        Assert.Throws<BolognaUnavailableException>(() => BolognaHtmlParser.ParseProgram("<html><body>Bakım çalışması</body></html>"));
        Assert.Throws<BolognaUnavailableException>(() => BolognaHtmlParser.ParseProgram(program.Replace("Dersin Kodu", "Kod")));
        Assert.Throws<BolognaUnavailableException>(() => BolognaHtmlParser.ParseOutcomes("<table><tr><td>3301151</td></tr></table>", "3301151"));
        Assert.Throws<BolognaUnavailableException>(() => BolognaHtmlParser.ParseOutcomes(BolognaFixtures.Read("ders-90001.html"), "9999999"));
        Assert.Throws<ArgumentException>(() => BolognaDiffCalculator.Calculate([], []));
    }

    [Fact]
    public async Task Y1_2_LiveSourceReadsConfiguredHostSequentiallyWithDelay()
    {
        var handler = new FixtureHttpHandler();
        using var source = new LiveBolognaSource(handler, new BolognaOptions { DelayMilliseconds = 60 });
        var watch = Stopwatch.StartNew();

        var catalog = await source.ReadAsync(default);

        Assert.True(watch.ElapsedMilliseconds >= 100);
        Assert.Equal(3, handler.Requests.Count);
        Assert.All(handler.Requests, uri => Assert.Equal("https://bologna.selcuk.edu.tr", uri.GetLeftPart(UriPartial.Authority)));
        var first = catalog.Courses[0];
        Assert.Equal("Kurgu Örnekoğlu", first.CoordinatorName);
        Assert.Equal("kurgu.ornekoglu@sds.local", first.CoordinatorUsername);
        Assert.Equal(TermSeason.Fall, first.Season);
        Assert.Equal(TermSeason.Spring, catalog.Courses[1].Season);
        Assert.Equal("hayali.sinamaci@sds.local", catalog.Courses[1].CoordinatorUsername);
        Assert.Equal(2, first.Outcomes.Count);
    }

    [Fact]
    public async Task Y1_2_LiveSourceAllowsOnlyOneConcurrentFetch()
    {
        var handler = new FixtureHttpHandler { Hold = new TaskCompletionSource() };
        using var source = new LiveBolognaSource(handler, new BolognaOptions { DelayMilliseconds = 0 });

        var running = source.ReadAsync(default);
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => source.ReadAsync(default));
        handler.Hold.SetResult();

        Assert.Equal("Bologna'dan veri çekme işlemi zaten sürüyor.", exception.Message);
        Assert.Equal(2, (await running).Courses.Count);
    }

    [Fact]
    public async Task Y1_2_LiveSourceReportsTimeoutAndErrorStatusAsUnavailable()
    {
        using var slow = new LiveBolognaSource(new DelayHandler(), new BolognaOptions { TimeoutSeconds = 1 });
        using var failing = new LiveBolognaSource(new StatusHandler(HttpStatusCode.Redirect), new BolognaOptions());

        await Assert.ThrowsAsync<BolognaUnavailableException>(() => slow.ReadAsync(default));
        await Assert.ThrowsAsync<BolognaUnavailableException>(() => failing.ReadAsync(default));
        Assert.False(Assert.IsType<SocketsHttpHandler>(LiveBolognaSource.CreateHandler()).AllowAutoRedirect);
        Assert.Throws<InvalidOperationException>(() => new LiveBolognaSource(new DelayHandler(), new BolognaOptions { BaseUrl = "http://bologna.selcuk.edu.tr" }));
        Assert.Throws<InvalidOperationException>(() => new LiveBolognaSource(new DelayHandler(), new BolognaOptions { ProgramId = "../Home" }));
    }

    [Fact]
    public async Task Y1_2_JsonErrorsNameTheFailingRows()
    {
        var json = """{ "courses": [ { "code": "A1", "name": "", "learningOutcomes": [ { "description": "" } ] }, { "code": "A1", "name": "Ders", "ects": "altı" } ] }""";

        var exception = await Assert.ThrowsAsync<ImportValidationException>(() => new BolognaJsonSource(Text(json)).ReadAsync(default));
        var broken = await Assert.ThrowsAsync<ImportValidationException>(() => new BolognaJsonSource(Text("{\n\"courses\": [")).ReadAsync(default));

        Assert.Contains(exception.Errors, item => item.StartsWith("1. ders (A1): Ders adı", StringComparison.Ordinal));
        Assert.Contains(exception.Errors, item => item.StartsWith("1. ders (A1), 1. çıktı:", StringComparison.Ordinal));
        Assert.Contains(exception.Errors, item => item.StartsWith("2. ders (A1): \"ects\" sayı", StringComparison.Ordinal));
        Assert.StartsWith("Satır 2:", broken.Errors[0]);
        await Assert.ThrowsAsync<ImportValidationException>(() => new BolognaJsonSource(Text("{ \"courses\": [] }")).ReadAsync(default));
    }

    [Fact]
    public async Task Y1_2_ExcelTemplateIsReadableAfterFilling()
    {
        using var workbook = new XLWorkbook(new MemoryStream(BolognaExcelSource.CreateTemplate()));
        var courses = workbook.Worksheet("Dersler");
        var values = new[] { "3301151", "MATEMATİK-1", "1", "Güz", "6", "", "Zorunlu", "kurgu.ornekoglu@sds.local", "Kurgu Örnekoğlu" };
        for (var column = 0; column < values.Length; column++) courses.Cell(2, column + 1).Value = values[column];
        var outcomes = workbook.Worksheet("Ciktilar");
        outcomes.Cell(2, 1).Value = "3301151";
        outcomes.Cell(2, 3).Value = "Temel sayı kümelerini tanımlayabilme";

        var catalog = await new BolognaExcelSource(Save(workbook)).ReadAsync(default);

        var course = Assert.Single(catalog.Courses);
        Assert.Equal(TermSeason.Fall, course.Season);
        Assert.Equal(6, course.Ects);
        Assert.Null(course.Credit);
        Assert.Equal("D.Ö.Ç.1", Assert.Single(course.Outcomes).Code);

        outcomes.Cell(3, 1).Value = "YOK";
        outcomes.Cell(3, 3).Value = "Sahipsiz";
        courses.Cell(2, 5).Value = "altı";
        var exception = await Assert.ThrowsAsync<ImportValidationException>(() => new BolognaExcelSource(Save(workbook)).ReadAsync(default));

        Assert.Contains(exception.Errors, item => item.StartsWith("Dersler satır 2:", StringComparison.Ordinal));
        Assert.Contains(exception.Errors, item => item.StartsWith("Ciktilar satır 3:", StringComparison.Ordinal));
        await Assert.ThrowsAsync<ImportValidationException>(() => new BolognaExcelSource(Text("excel değil")).ReadAsync(default));
    }

    [Theory]
    [InlineData("PROF.DR. KURGU ÖRNEKOĞLU", "Kurgu Örnekoğlu", "kurgu.ornekoglu@sds.local")]
    [InlineData("ARŞ.GÖR.DR. MİSAL ARA IŞIKÇI", "Misal Ara Işıkçı", "misal.isikci@sds.local")]
    [InlineData("DR. ÖĞRETİM ÜYESİ HAYALİ SINAMACI", "Hayali Sınamacı", "hayali.sinamaci@sds.local")]
    public void Y2_10_CoordinatorNameAndUsernameAreDerived(string cell, string name, string username)
    {
        var displayName = CoordinatorNames.ToDisplayName(CoordinatorNames.StripTitle(cell));

        Assert.Equal(name, displayName);
        Assert.Equal(username, CoordinatorNames.ToUsername(displayName));
    }

    [Fact]
    public async Task Y1_2_ValidationErrorsReachClientInTurkishCamelCase()
    {
        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();
        var middleware = new ExceptionHandlingMiddleware(_ => throw new ImportValidationException(["Dersler satır 2: Ders adı boş."]), NullLogger<ExceptionHandlingMiddleware>.Instance);

        await middleware.InvokeAsync(context);

        context.Response.Body.Position = 0;
        using var body = await System.Text.Json.JsonDocument.ParseAsync(context.Response.Body);
        Assert.Equal(StatusCodes.Status400BadRequest, context.Response.StatusCode);
        Assert.Contains("Dersler satır 2", body.RootElement.GetProperty("message").GetString());
        Assert.Equal("Dersler satır 2: Ders adı boş.", body.RootElement.GetProperty("errors")[0].GetString());
    }

    private static MemoryStream Text(string value) => new(Encoding.UTF8.GetBytes(value));

    private static MemoryStream Save(XLWorkbook workbook)
    {
        var stream = new MemoryStream();
        workbook.SaveAs(stream);
        stream.Position = 0;
        return stream;
    }

    private sealed class DelayHandler : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            await Task.Delay(TimeSpan.FromSeconds(10), cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK);
        }
    }

    private sealed class StatusHandler(HttpStatusCode status) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            return Task.FromResult(new HttpResponseMessage(status));
        }
    }
}
