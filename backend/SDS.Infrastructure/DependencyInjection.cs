// Infrastructure servislerinin dependency injection kaydını sağlar.
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SDS.Infrastructure.Persistence;
using SDS.Application.Auth;
using SDS.Application.Security;
using SDS.Application.SystemAdministration;
using SDS.Application.Tour;
using SDS.Application.Bologna;
using SDS.Application.Catalog;
using SDS.Application.Coordinators;
using SDS.Application.Courses;
using SDS.Application.Exams;
using SDS.Application.Imports;
using SDS.Application.QuestionBank;
using SDS.Application.BookletMapping;
using SDS.Application.QuestionPapers;
using SDS.Application.ReportSubmissions;
using SDS.Application.Reports;
using SDS.Application.AnswerKeys;
using SDS.Application.Matching;
using SDS.Application.Grades;
using SDS.Application.GradingPolicies;
using SDS.Application.LearningOutcomes;
using SDS.Application.Analysis;
using SDS.Application.OpenEnded;
using SDS.Application.TermAnalysis;
using SDS.Application.TermComparison;
using SDS.Application.Admin;
using SDS.Application.Organization;
using SDS.Application.OpticalTemplates;
using SDS.Application.Audit;
using SDS.Application.AiSuggestions;
using SDS.Application.ExamCommentary;
using SDS.Infrastructure.Ai;
using SDS.Application.OpticalForms;
using SDS.Application.Backup;
using SDS.Infrastructure.Backup;
using SDS.Infrastructure.Importing;
using SDS.Infrastructure.Seeding;
using SDS.Infrastructure.Services;

namespace SDS.Infrastructure;

public static class DependencyInjection
{
    private const string DevelopmentSnapshotPath = "../../test-data/bologna/bologna-bilgisayar-muhendisligi.json";

    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration,
        bool isDevelopment = false,
        string? contentRootPath = null)
    {
        var connectionString = configuration.GetConnectionString("SdsDatabase") ?? throw new InvalidOperationException("ConnectionStrings:SdsDatabase yapılandırması bulunamadı.");
        services.AddDbContext<SdsDbContext>(options => options.UseNpgsql(connectionString));
        services.AddScoped<IAccessPolicy, AccessPolicy>();
        services.AddScoped<IAuditLog, AuditLog>();
        services.AddScoped<IAuditQueryService, AuditQueryService>();
        services.AddScoped<IOpticalFormService, OpticalFormService>();
        services.AddScoped<IOrganizationService, OrganizationService>();
        services.AddScoped<ITourService, TourService>();
        services.AddScoped<IIdentityProvider, LocalPasswordIdentityProvider>();
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<ICourseService, CourseService>();
        services.AddScoped<IExamService, ExamService>();
        services.AddScoped<ICatalogService, CatalogService>();
        var bolognaOptions = ReadBolognaOptions(configuration, isDevelopment, contentRootPath);
        services.AddSingleton(bolognaOptions);
        services.AddSingleton<ILiveBolognaSource>(_ => new LiveBolognaSource(LiveBolognaSource.CreateHandler(), bolognaOptions));
        services.AddScoped<IBolognaImportService, BolognaImportService>();
        services.AddSingleton(ReadCredentialOptions(configuration, isDevelopment, contentRootPath));
        services.AddScoped<ITemporaryPasswordFile, TemporaryPasswordFile>();
        services.AddScoped<ICoordinatorAccountService, CoordinatorAccountService>();
        services.AddScoped<IOpticalFileParser, OpticalFileParser>();
        services.AddScoped<IClassListParser, ClassListParser>();
        services.AddScoped<IStudentDataImportService, StudentDataImportService>();
        services.AddScoped<IAnswerKeyService, AnswerKeyService>();
        services.AddScoped<IQuestionPaperParser, QuestionPaperParser>();
        services.AddScoped<BookletMappingSuggestionService>();
        services.AddScoped<IBookletMappingSuggestionService>(provider => provider.GetRequiredService<BookletMappingSuggestionService>());
        services.AddScoped<IBookletMappingSuggestionGenerator>(provider => provider.GetRequiredService<BookletMappingSuggestionService>());
        services.AddScoped<IQuestionPaperService, QuestionPaperService>();
        services.AddScoped<IAiQuestionPaperParser, AiQuestionPaperParser>();
        services.AddScoped<IQuestionPaperAiService, QuestionPaperAiService>();
        services.AddScoped<ICancellationSuggestionService, CancellationSuggestionService>();
        services.AddScoped<IStudentMatchingService, StudentMatchingService>();
        services.AddScoped<IGradeService, GradeService>();
        services.AddScoped<ILearningOutcomeService, LearningOutcomeService>();
        services.AddScoped<IAnalysisService, AnalysisService>();
        services.AddScoped<IExamReportInfoService, ExamReportInfoService>();
        services.AddScoped<IOpenEndedService, OpenEndedService>();
        services.AddScoped<IGradingPolicyReader, GradingPolicyReader>();
        services.AddScoped<TermResultFreezer>();
        services.AddScoped<ITermAnalysisService, TermAnalysisService>();
        services.AddScoped<ITermComparisonService, TermComparisonService>();
        services.AddScoped<IQuestionBankService, QuestionBankService>();
        services.AddScoped<ICourseReportService, CourseReportService>();
        services.AddScoped<IManagementReportService, ManagementReportService>();
        services.AddScoped<IDepartmentEvaluationService, DepartmentEvaluationService>();
        services.AddScoped<IOutcomeSuggestionService, OutcomeSuggestionService>();
        services.AddScoped<IExamCommentaryService, ExamCommentaryService>();
        services.AddScoped<ITermCommentaryService, TermCommentaryService>();
        services.AddSingleton<ICommentaryDraftStore, CommentaryDraftStore>();
        services.AddSingleton(GeminiSettings.From(configuration));
        services.AddScoped<IAiClient>(provider =>
        {
            var settings = provider.GetRequiredService<GeminiSettings>();
            return settings.IsEnabled
                ? new GeminiAiClient(GeminiHttp.Shared, settings, provider.GetService<ILogger<GeminiAiClient>>())
                : new NoopAiClient(settings.Model);
        });
        services.AddScoped<ICourseFileService, CourseFileService>();
        services.AddScoped<ICourseReportSubmissionService, CourseReportSubmissionService>();
        services.AddScoped<IAdminService, AdminService>();
        services.AddScoped<ISystemAdminService, SystemAdminService>();
        services.AddScoped<IOpticalTemplateService, OpticalTemplateService>();
        services.AddScoped<OpticalTemplateSeeder>();
        services.AddScoped<IProcessRunner, SystemProcessRunner>();
        services.AddScoped<IDatabaseBackup, PostgresDatabaseBackup>();
        services.AddScoped<IDatabaseMigrator, EfDatabaseMigrator>();
        services.AddScoped<MigrationGuard>();
        services.AddScoped<FirstAdminSeeder>();
        services.AddScoped<DatabaseInitializer>();
        services.AddScoped<BolognaDevelopmentSeeder>();
        services.AddScoped<DevelopmentSeeder>();
        return services;
    }

    private static BolognaOptions ReadBolognaOptions(IConfiguration configuration, bool isDevelopment, string? contentRootPath)
    {
        var options = new BolognaOptions();
        options.BaseUrl = configuration["Bologna:BaseUrl"] ?? options.BaseUrl;
        options.ProgramId = configuration["Bologna:ProgramId"] ?? options.ProgramId;
        options.DepartmentName = configuration["Bologna:DepartmentName"] ?? options.DepartmentName;
        var snapshotPath = configuration["Bologna:SnapshotPath"];
        if (string.IsNullOrWhiteSpace(snapshotPath) && isDevelopment) snapshotPath = DevelopmentSnapshotPath;
        options.SnapshotPath = ResolvePath(snapshotPath, contentRootPath);
        if (int.TryParse(configuration["Bologna:DelayMilliseconds"], out var delay) && delay >= 0) options.DelayMilliseconds = delay;
        if (int.TryParse(configuration["Bologna:TimeoutSeconds"], out var timeout) && timeout > 0) options.TimeoutSeconds = timeout;
        return options;
    }

    private static CredentialOptions ReadCredentialOptions(IConfiguration configuration, bool isDevelopment, string? contentRootPath)
    {
        return new CredentialOptions
        {
            IsDevelopment = isDevelopment,
            PasswordFilePath = ResolvePath(configuration["Credentials:PasswordFile"], contentRootPath)
        };
    }

    private static string? ResolvePath(string? path, string? contentRootPath)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        return contentRootPath is null ? path : Path.GetFullPath(path, contentRootPath);
    }
}
