// Varsayılan fakülte, bölüm ve dönem kayıtlarını idempotent biçimde oluşturur.
using Microsoft.EntityFrameworkCore;
using SDS.Domain.Entities;
using SDS.Infrastructure.Persistence;

namespace SDS.Infrastructure.Seeding;

public static class InstitutionDefaults
{
    public const string FacultyName = "Teknoloji Fakültesi";
    public const string DepartmentName = "Varsayılan Bölüm";

    public static async Task<Faculty> EnsureDefaultFacultyAsync(SdsDbContext dbContext, CancellationToken cancellationToken)
    {
        var faculty = await dbContext.Faculties.SingleOrDefaultAsync(item => item.Name == FacultyName, cancellationToken);
        if (faculty is not null) return faculty;
        faculty = new Faculty { Id = Guid.NewGuid(), Name = FacultyName };
        dbContext.Faculties.Add(faculty);
        await dbContext.SaveChangesAsync(cancellationToken);
        return faculty;
    }

    public static async Task<Department> EnsureDefaultDepartmentAsync(SdsDbContext dbContext, CancellationToken cancellationToken)
    {
        var faculty = await EnsureDefaultFacultyAsync(dbContext, cancellationToken);
        var department = await dbContext.Departments.SingleOrDefaultAsync(item => item.FacultyId == faculty.Id && item.Name == DepartmentName, cancellationToken);
        if (department is not null) return department;
        department = new Department { Id = Guid.NewGuid(), FacultyId = faculty.Id, Name = DepartmentName };
        dbContext.Departments.Add(department);
        await dbContext.SaveChangesAsync(cancellationToken);
        return department;
    }

    public static async Task<Term> EnsureFallTermAsync(SdsDbContext dbContext, Guid academicYearId, CancellationToken cancellationToken)
    {
        var term = await dbContext.Terms.SingleOrDefaultAsync(item => item.AcademicYearId == academicYearId && item.Season == TermSeason.Fall, cancellationToken);
        if (term is not null) return term;
        term = new Term { Id = Guid.NewGuid(), AcademicYearId = academicYearId, Season = TermSeason.Fall, Status = TermStatus.Open };
        dbContext.Terms.Add(term);
        await dbContext.SaveChangesAsync(cancellationToken);
        return term;
    }
}
