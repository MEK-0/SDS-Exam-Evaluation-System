// Yapılandırılmış Bologna adresinden program ve ders sayfalarını sırayla, gecikmeli olarak çeker.
using System.Text.RegularExpressions;
using SDS.Application.Bologna;
using SDS.Domain.Entities;

namespace SDS.Infrastructure.Importing;

public sealed partial class LiveBolognaSource : ILiveBolognaSource, IDisposable
{
    private const int MaximumResponseBytes = 5 * 1024 * 1024;
    private readonly HttpClient client;
    private readonly BolognaOptions options;
    private readonly SemaphoreSlim gate = new(1, 1);

    public LiveBolognaSource(HttpMessageHandler handler, BolognaOptions options)
    {
        if (!Uri.TryCreate(options.BaseUrl, UriKind.Absolute, out var baseAddress) || baseAddress.Scheme != Uri.UriSchemeHttps)
        {
            throw new InvalidOperationException("Bologna ana adresi geçerli bir https adresi olmalıdır.");
        }
        if (!ProgramPattern().IsMatch(options.ProgramId)) throw new InvalidOperationException("Bologna program kimliği geçersiz.");
        this.options = options;
        client = new HttpClient(handler)
        {
            BaseAddress = baseAddress,
            Timeout = TimeSpan.FromSeconds(options.TimeoutSeconds),
            MaxResponseContentBufferSize = MaximumResponseBytes
        };
        client.DefaultRequestHeaders.Add("User-Agent", "SDS-Bologna-Import");
        client.DefaultRequestHeaders.Add("X-Requested-With", "XMLHttpRequest");
    }

    public LearningOutcomeSource Kind => LearningOutcomeSource.Live;

    public static HttpMessageHandler CreateHandler() => new SocketsHttpHandler { AllowAutoRedirect = false };

    public async Task<BolognaCatalog> ReadAsync(CancellationToken cancellationToken)
    {
        if (!await gate.WaitAsync(0, cancellationToken)) throw new InvalidOperationException("Bologna'dan veri çekme işlemi zaten sürüyor.");
        try
        {
            return await FetchAsync(cancellationToken);
        }
        finally
        {
            gate.Release();
        }
    }

    public void Dispose()
    {
        client.Dispose();
        gate.Dispose();
    }

    private async Task<BolognaCatalog> FetchAsync(CancellationToken cancellationToken)
    {
        var programPage = await GetAsync($"/tr/dersler/{options.ProgramId}", cancellationToken);
        var rows = BolognaHtmlParser.ParseProgram(programPage).DistinctBy(item => item.Code).ToList();
        var builder = new BolognaCatalogBuilder();
        foreach (var row in rows)
        {
            await Task.Delay(options.DelayMilliseconds, cancellationToken);
            var detail = await GetAsync($"/Home/IDersAyrinti?id={row.DetailId}&lang=tr&programId={options.ProgramId}", cancellationToken);
            AddCourse(builder, row, BolognaHtmlParser.ParseOutcomes(detail, row.Code));
        }
        try
        {
            return builder.Build(DateTime.UtcNow, options.ProgramId, options.DepartmentName);
        }
        catch (ImportValidationException exception)
        {
            throw new BolognaUnavailableException($"Bologna verisi okunamadı. {exception.Errors[0]}");
        }
    }

    private static void AddCourse(BolognaCatalogBuilder builder, BolognaProgramRow row, IReadOnlyList<BolognaOutcome> outcomes)
    {
        var coordinator = row.Coordinator is null ? null : CoordinatorNames.ToDisplayName(CoordinatorNames.StripTitle(row.Coordinator));
        builder.AddCourse(row.Code, new BolognaCourse(
            row.Code,
            row.Name,
            row.Semester,
            row.Semester % 2 == 1 ? TermSeason.Fall : TermSeason.Spring,
            row.Ects,
            null,
            row.Type,
            coordinator is null ? null : CoordinatorNames.ToUsername(coordinator),
            coordinator,
            row.DetailId,
            []));
        foreach (var outcome in outcomes) builder.AddOutcome(row.Code, row.Code, outcome.Code, outcome.Description);
    }

    private async Task<string> GetAsync(string path, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await client.GetAsync(path, cancellationToken);
            if (!response.IsSuccessStatusCode) throw new BolognaUnavailableException($"Bologna sitesi hata döndürdü ({(int)response.StatusCode}).");
            return await response.Content.ReadAsStringAsync(cancellationToken);
        }
        catch (HttpRequestException)
        {
            throw new BolognaUnavailableException("Bologna sitesine ulaşılamadı.");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new BolognaUnavailableException("Bologna sitesi zamanında yanıt vermedi.");
        }
    }

    [GeneratedRegex(@"^[a-z0-9_-]{1,200}$")]
    private static partial Regex ProgramPattern();
}
