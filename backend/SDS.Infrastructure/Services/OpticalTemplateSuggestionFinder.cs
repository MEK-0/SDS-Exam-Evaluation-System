// Seçili şablonla hiç geçerli öğrenci kaydı çıkmayan optik dosyaya uyan başka şablonu arar; hiçbir veriyi değiştirmez.
using Microsoft.EntityFrameworkCore;
using SDS.Application.Imports;
using SDS.Domain.Entities;
using SDS.Infrastructure.Persistence;

namespace SDS.Infrastructure.Services;

internal static class OpticalTemplateSuggestionFinder
{
    public static async Task<OpticalTemplateSuggestion?> FindAsync(
        SdsDbContext dbContext,
        IOpticalFileParser parser,
        Exam exam,
        byte[] opticalContent,
        IReadOnlySet<string> classNumbers,
        Func<OpticalTemplateVersion, OpticalFormConfigurationInput> createConfiguration,
        CancellationToken cancellationToken)
    {
        var facultyId = await dbContext.Courses
            .AsNoTracking()
            .Where(item => item.Id == exam.CourseId)
            .Select(item => item.Department.FacultyId)
            .SingleAsync(cancellationToken);
        var templates = await dbContext.OpticalTemplates
            .AsNoTracking()
            .Include(item => item.Versions)
            .Where(item => item.FacultyId == null || item.FacultyId == facultyId)
            .ToListAsync(cancellationToken);
        var suggestions = new List<OpticalTemplateSuggestion>();
        foreach (var template in templates.OrderBy(item => item.Name, StringComparer.Ordinal))
        {
            var version = template.Versions.OrderByDescending(item => item.VersionNo).FirstOrDefault();
            if (version is null || version.Id == exam.OpticalTemplateVersionId) continue;
            using var content = new MemoryStream(opticalContent, writable: false);
            var parsed = await parser.ParseAsync(content, createConfiguration(version), cancellationToken);
            var students = parsed.Records.Where(item => !item.IsAnswerKey).ToList();
            var valid = students.Where(item => item.IsValid).ToList();
            if (valid.Count == 0) continue;
            var matched = valid.Select(item => item.StudentNumber).Where(classNumbers.Contains).Distinct(StringComparer.Ordinal).Count();
            var message = $"{template.Name} şablonuyla {valid.Count}/{students.Count} geçerli, geçilsin mi?";
            suggestions.Add(new OpticalTemplateSuggestion(template.Id, template.Name, version.VersionNo, valid.Count, students.Count, matched, message));
        }

        return suggestions
            .OrderByDescending(item => item.ValidRecordCount)
            .ThenByDescending(item => item.MatchedStudentCount)
            .FirstOrDefault();
    }
}
