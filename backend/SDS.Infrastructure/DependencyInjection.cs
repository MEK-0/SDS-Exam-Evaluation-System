// Infrastructure servislerinin dependency injection kaydını sağlar.
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SDS.Infrastructure.Persistence;
using SDS.Application.Auth;
using SDS.Application.Security;
using SDS.Application.Bologna;
using SDS.Application.Catalog;
using SDS.Application.Courses;
using SDS.Application.Exams;
using SDS.Application.Imports;
using SDS.Application.AnswerKeys;
using SDS.Application.Matching;
using SDS.Application.Grades;
using SDS.Application.GradingPolicies;
using SDS.Application.LearningOutcomes;
using SDS.Application.Analysis;
using SDS.Application.OpenEnded;
using SDS.Application.TermAnalysis;
using SDS.Application.Admin;
using SDS.Application.Organization;
using SDS.Application.OpticalTemplates;
using SDS.Application.Audit;
using SDS.Application.Backup;
using SDS.Infrastructure.Backup;
using SDS.Infrastructure.Importing;
using SDS.Infrastructure.Seeding;
using SDS.Infrastructure.Services;

namespace SDS.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("SdsDatabase") ?? throw new InvalidOperationException("ConnectionStrings:SdsDatabase yapılandırması bulunamadı.");
        services.AddDbContext<SdsDbContext>(options => options.UseNpgsql(connectionString));
        services.AddScoped<IAccessPolicy, AccessPolicy>();
        services.AddScoped<IAuditLog, AuditLog>();
        services.AddScoped<IAuditQueryService, AuditQueryService>();
        services.AddScoped<IOrganizationService, OrganizationService>();
        services.AddScoped<IIdentityProvider, LocalPasswordIdentityProvider>();
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<ICourseService, CourseService>();
        services.AddScoped<IExamService, ExamService>();
        services.AddScoped<ICatalogService, CatalogService>();
        var bolognaOptions = ReadBolognaOptions(configuration);
        services.AddSingleton(bolognaOptions);
        services.AddSingleton<ILiveBolognaSource>(_ => new LiveBolognaSource(LiveBolognaSource.CreateHandler(), bolognaOptions));
        services.AddScoped<IBolognaImportService, BolognaImportService>();
        services.AddScoped<IOpticalFileParser, OpticalFileParser>();
        services.AddScoped<IClassListParser, ClassListParser>();
        services.AddScoped<IStudentDataImportService, StudentDataImportService>();
        services.AddScoped<IAnswerKeyService, AnswerKeyService>();
        services.AddScoped<ICancellationSuggestionService, CancellationSuggestionService>();
        services.AddScoped<IStudentMatchingService, StudentMatchingService>();
        services.AddScoped<IGradeService, GradeService>();
        services.AddScoped<ILearningOutcomeService, LearningOutcomeService>();
        services.AddScoped<IAnalysisService, AnalysisService>();
        services.AddScoped<IOpenEndedService, OpenEndedService>();
        services.AddScoped<IGradingPolicyReader, GradingPolicyReader>();
        services.AddScoped<TermResultFreezer>();
        services.AddScoped<ITermAnalysisService, TermAnalysisService>();
        services.AddScoped<IAdminService, AdminService>();
        services.AddScoped<IOpticalTemplateService, OpticalTemplateService>();
        services.AddScoped<OpticalTemplateSeeder>();
        services.AddScoped<IProcessRunner, SystemProcessRunner>();
        services.AddScoped<IDatabaseBackup, PostgresDatabaseBackup>();
        services.AddScoped<IDatabaseMigrator, EfDatabaseMigrator>();
        services.AddScoped<MigrationGuard>();
        services.AddScoped<DatabaseInitializer>();
        services.AddScoped<DevelopmentSeeder>();
        return services;
    }

    private static BolognaOptions ReadBolognaOptions(IConfiguration configuration)
    {
        var options = new BolognaOptions();
        options.BaseUrl = configuration["Bologna:BaseUrl"] ?? options.BaseUrl;
        options.ProgramId = configuration["Bologna:ProgramId"] ?? options.ProgramId;
        options.DepartmentName = configuration["Bologna:DepartmentName"] ?? options.DepartmentName;
        options.SnapshotPath = configuration["Bologna:SnapshotPath"];
        if (int.TryParse(configuration["Bologna:DelayMilliseconds"], out var delay) && delay >= 0) options.DelayMilliseconds = delay;
        if (int.TryParse(configuration["Bologna:TimeoutSeconds"], out var timeout) && timeout > 0) options.TimeoutSeconds = timeout;
        return options;
    }
}
