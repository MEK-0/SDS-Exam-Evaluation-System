// Testlerde ders kurulumu için fakülte, bölüm ve dönem kayıtlarını ekler.
using System;
using SDS.Domain.Entities;
using SDS.Infrastructure.Persistence;

namespace SDS.Tests;

internal static class TestInstitution
{
    public static (Department Department, Term Term) Add(SdsDbContext context, AcademicYear year)
    {
        var faculty = new Faculty { Id = Guid.NewGuid(), Name = "Test Fakültesi " + Guid.NewGuid().ToString("N")[..6] };
        var department = new Department { Id = Guid.NewGuid(), FacultyId = faculty.Id, Name = "Test Bölümü" };
        var term = new Term { Id = Guid.NewGuid(), AcademicYearId = year.Id, Season = TermSeason.Fall, Status = TermStatus.Open };
        context.Add(faculty);
        context.Add(department);
        context.Add(term);
        return (department, term);
    }
}
