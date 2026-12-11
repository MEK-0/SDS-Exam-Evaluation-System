// ASP.NET Core API uygulamasını ve güvenlik bileşenlerini başlatır.
using System.Text;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc;
using Microsoft.IdentityModel.Tokens;
using SDS.Api.Middleware;
using SDS.Api.Security;
using SDS.Application.Health;
using SDS.Application.Security;
using SDS.Application.Common;
using SDS.Infrastructure;
using SDS.Infrastructure.Seeding;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddControllers(options => options.Filters.Add<SystemAdminBoundaryFilter>()).AddJsonOptions(options => options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.Configure<ApiBehaviorOptions>(options => options.InvalidModelStateResponseFactory = context => new BadRequestObjectResult(ApiResponse<object>.Fail("İstek doğrulanamadı.", context.ModelState.Values.SelectMany(item => item.Errors).Select(item => item.ErrorMessage).Where(item => !string.IsNullOrWhiteSpace(item)).ToArray())));
builder.Services.Configure<ForwardedHeadersOptions>(ProxyConfiguration.ConfigureForwardedHeaders);
builder.Services.Configure<FormOptions>(ProxyConfiguration.ConfigureForm);
builder.WebHost.ConfigureKestrel(ProxyConfiguration.ConfigureKestrel);
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<IHealthService, HealthService>();
builder.Services.AddScoped<ICurrentUser, HttpCurrentUser>();
builder.Services.AddInfrastructure(builder.Configuration, builder.Environment.IsDevelopment(), builder.Environment.ContentRootPath);
var jwtIssuer = builder.Configuration["Jwt:Issuer"] ?? throw new InvalidOperationException("Jwt:Issuer yapılandırması bulunamadı.");
var jwtAudience = builder.Configuration["Jwt:Audience"] ?? throw new InvalidOperationException("Jwt:Audience yapılandırması bulunamadı.");
var jwtKey = builder.Configuration["Jwt:Key"] ?? throw new InvalidOperationException("Jwt:Key yapılandırması bulunamadı.");
if (jwtKey.Length < 32)
{
    throw new InvalidOperationException("Jwt:Key en az 32 karakter olmalıdır.");
}
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(options =>
{
    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true,
        ValidateAudience = true,
        ValidateLifetime = true,
        ValidateIssuerSigningKey = true,
        ValidIssuer = jwtIssuer,
        ValidAudience = jwtAudience,
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey))
    };
});
builder.Services.AddAuthorization();
builder.Services.AddCors(options => options.AddPolicy(FrontendCorsPolicy.Name, FrontendCorsPolicy.Configure));

var app = builder.Build();
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
    using var scope = app.Services.CreateScope();
    await scope.ServiceProvider.GetRequiredService<MigrationGuard>().ApplyAsync(default);
    await scope.ServiceProvider.GetRequiredService<DevelopmentSeeder>().SeedAsync(default);
}
else
{
    ProductionConfiguration.EnsureSafe(app.Configuration);
    using var scope = app.Services.CreateScope();
    await scope.ServiceProvider.GetRequiredService<DatabaseInitializer>().InitializeAsync(default);
}
app.UseForwardedHeaders();
app.UseMiddleware<ExceptionHandlingMiddleware>();
app.UseCors(FrontendCorsPolicy.Name);
app.UseAuthentication();
app.UseMiddleware<PasswordChangeRequiredMiddleware>();
app.UseAuthorization();
app.MapControllers();
app.Run();

public partial class Program;
