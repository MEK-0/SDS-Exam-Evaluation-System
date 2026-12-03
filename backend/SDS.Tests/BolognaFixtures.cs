// Bologna testleri için fixture dosyalarını, sahte canlı kaynağı ve sahte HTTP işleyicisini sağlar.
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using SDS.Application.Bologna;
using SDS.Domain.Entities;
using SDS.Infrastructure.Importing;

namespace SDS.Tests;

internal static class BolognaFixtures
{
    public static string PathOf(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", "bologna", name);

    public static string Read(string name) => File.ReadAllText(PathOf(name));

    public static Stream Open(string name) => File.OpenRead(PathOf(name));

    public static async Task<BolognaCatalog> CatalogAsync(string name)
    {
        await using var stream = Open(name);
        return await new BolognaJsonSource(stream).ReadAsync(default);
    }
}

internal sealed class FakeLiveBolognaSource : ILiveBolognaSource
{
    public BolognaCatalog? Catalog { get; set; }
    public int Calls { get; private set; }
    public LearningOutcomeSource Kind => LearningOutcomeSource.Live;

    public Task<BolognaCatalog> ReadAsync(CancellationToken cancellationToken)
    {
        Calls++;
        return Catalog is null
            ? Task.FromException<BolognaCatalog>(new BolognaUnavailableException("Bologna sitesine ulaşılamadı."))
            : Task.FromResult(Catalog);
    }
}

internal sealed class FixtureHttpHandler : HttpMessageHandler
{
    public List<Uri> Requests { get; } = [];
    public TaskCompletionSource? Hold { get; set; }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Requests.Add(request.RequestUri!);
        if (Hold is not null) await Hold.Task;
        var id = Regex.Match(request.RequestUri!.Query, @"id=(\d+)");
        var name = id.Success ? $"ders-{id.Groups[1].Value}.html" : "program.html";
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(BolognaFixtures.Read(name)) };
    }
}
