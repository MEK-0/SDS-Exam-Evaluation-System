// Notlandırma politikası güncellemesinde harf eşiği sırası, ağırlık toplamı ve yetki doğrulamasını sınar.
using System;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using SDS.Application.Admin;
using SDS.Application.Security;
using SDS.Domain.Entities;
using SDS.Infrastructure.Persistence;
using SDS.Infrastructure.Services;
using Xunit;

namespace SDS.Tests;

public sealed class AdminGradingPolicyTests
{
    [Fact]
    public async Task R21_1_NonDescendingThresholdsRejected()
    {
        await using var setup = await CreateSetupAsync();
        var request = ValidRequest();
        request.BbMinimum = 85;
        var exception = await Assert.ThrowsAsync<ArgumentException>(
            () => setup.Service(setup.AdminId, UserRole.Admin).UpdateGradingPolicyAsync(request, default));
        Assert.Contains("büyükten küçüğe", exception.Message);
    }

    [Fact]
    public async Task R21_1_EqualThresholdsRejected()
    {
        await using var setup = await CreateSetupAsync();
        var request = ValidRequest();
        request.CcMinimum = request.DcMinimum;
        await Assert.ThrowsAsync<ArgumentException>(
            () => setup.Service(setup.AdminId, UserRole.Admin).UpdateGradingPolicyAsync(request, default));
    }

    [Fact]
    public async Task R21_1_DescendingThresholdsSaved()
    {
        await using var setup = await CreateSetupAsync();
        var result = await setup.Service(setup.AdminId, UserRole.Admin).UpdateGradingPolicyAsync(ValidRequest(), default);
        Assert.Equal(90, result.AaMinimum);
        Assert.Equal(50, result.DcMinimum);
    }

    [Fact]
    public async Task R21_2_WeightsTotalMustBe100()
    {
        await using var setup = await CreateSetupAsync();
        var request = ValidRequest();
        request.MidtermWeight = 30;
        await Assert.ThrowsAsync<ArgumentException>(
            () => setup.Service(setup.AdminId, UserRole.Admin).UpdateGradingPolicyAsync(request, default));
    }

    [Fact]
    public async Task R21_1_InstructorCannotUpdateGradingPolicy()
    {
        await using var setup = await CreateSetupAsync();
        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => setup.Service(setup.InstructorId, UserRole.Instructor).UpdateGradingPolicyAsync(ValidRequest(), default));
    }

    private static UpdateGradingPolicyRequest ValidRequest()
    {
        return new UpdateGradingPolicyRequest
        {
            AaMinimum = 90,
            BaMinimum = 80,
            BbMinimum = 75,
            CbMinimum = 65,
            CcMinimum = 60,
            DcMinimum = 50,
            MidtermWeight = 40,
            FinalWeight = 60,
            MakeUpWeight = 60,
            Reason = "Test gerekçesi"
        };
    }

    private static async Task<TestSetup> CreateSetupAsync()
    {
        var connection = new SqliteConnection("DataSource=:memory:");
        await connection.OpenAsync();
        var context = new SdsDbContext(new DbContextOptionsBuilder<SdsDbContext>().UseSqlite(connection).Options);
        await context.Database.EnsureCreatedAsync();
        var admin = new User { Id = Guid.NewGuid(), Username = "admin-" + Guid.NewGuid(), DisplayName = "Yönetici", CreatedAt = DateTime.UtcNow };
        var instructor = new User { Id = Guid.NewGuid(), Username = "ogretmen-" + Guid.NewGuid(), DisplayName = "Öğretim Elemanı", CreatedAt = DateTime.UtcNow };
        context.AddRange(admin, instructor);
        var year = new AcademicYear { Id = Guid.NewGuid(), Name = Guid.NewGuid().ToString(), IsActive = true };
        context.Add(year);
        var (department, _) = TestInstitution.Add(context, year);
        TestInstitution.AddDean(context, admin, department);
        await context.SaveChangesAsync();
        return new TestSetup(context, connection, admin.Id, instructor.Id);
    }

    private sealed record TestSetup(SdsDbContext Context, SqliteConnection Connection, Guid AdminId, Guid InstructorId) : IAsyncDisposable
    {
        public AdminService Service(Guid userId, UserRole role)
        {
            return new AdminService(Context, new TestCurrentUser(userId, role), new AccessPolicy(Context, new TestCurrentUser(userId, role)), new AuditLog(Context, new TestCurrentUser(userId, role)));
        }

        public async ValueTask DisposeAsync()
        {
            await Context.DisposeAsync();
            await Connection.DisposeAsync();
        }
    }

    private sealed class TestCurrentUser(Guid userId, UserRole role) : ICurrentUser
    {
        public CurrentUser Get() => new(userId, role.ToString());
    }
}
