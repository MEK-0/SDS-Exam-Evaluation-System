// Testlerde ders kurulumu için fakülte, bölüm ve dönem kayıtlarını ekler.
using System;
using System.Linq;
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

    public static void AddPolicy(SdsDbContext context, Guid facultyId, Guid termId, decimal aa, decimal ba, decimal bb, decimal cb, decimal cc, decimal dc, decimal midterm = 40, decimal final = 60, MakeUpPolicy makeUpPolicy = MakeUpPolicy.ReplacesFinal)
    {
        var versionNo = context.GradingPolicyVersions.Count(item => item.FacultyId == facultyId) + 1;
        context.Add(new GradingPolicyVersion { Id = Guid.NewGuid(), FacultyId = facultyId, VersionNo = versionNo, EffectiveTermId = termId, AaMinimum = aa, BaMinimum = ba, BbMinimum = bb, CbMinimum = cb, CcMinimum = cc, DcMinimum = dc, MidtermWeight = midterm, FinalWeight = final, MakeUpWeight = final, MakeUpPolicy = makeUpPolicy, Reason = "Test kuralı", CreatedAt = DateTime.UtcNow });
    }

    public static void AddPolicyForFirstTerm(SdsDbContext context, decimal aa, decimal ba, decimal bb, decimal cb, decimal cc, decimal dc, decimal midterm = 40, decimal final = 60, MakeUpPolicy makeUpPolicy = MakeUpPolicy.ReplacesFinal)
    {
        var course = context.Courses.Select(item => new { item.TermId, item.Department.FacultyId }).First();
        AddPolicy(context, course.FacultyId, course.TermId, aa, ba, bb, cb, cc, dc, midterm, final, makeUpPolicy);
    }

    public static void AddDean(SdsDbContext context, User user, Department department)
    {
        context.Add(new RoleAssignment { Id = Guid.NewGuid(), UserId = user.Id, Role = ManagementRole.Dean, FacultyId = department.FacultyId });
    }
}
