// SDS veritabanı bağlamını ve entity ilişkilerini tanımlar.
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using SDS.Domain.Entities;

namespace SDS.Infrastructure.Persistence;

public sealed class SdsDbContext(DbContextOptions<SdsDbContext> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();
    public DbSet<AcademicYear> AcademicYears => Set<AcademicYear>();
    public DbSet<Faculty> Faculties => Set<Faculty>();
    public DbSet<Department> Departments => Set<Department>();
    public DbSet<Term> Terms => Set<Term>();
    public DbSet<AuditEntry> AuditEntries => Set<AuditEntry>();
    public DbSet<Course> Courses => Set<Course>();
    public DbSet<CourseStaff> CourseStaff => Set<CourseStaff>();
    public DbSet<RoleAssignment> RoleAssignments => Set<RoleAssignment>();
    public DbSet<Exam> Exams => Set<Exam>();
    public DbSet<OpticalTemplate> OpticalTemplates => Set<OpticalTemplate>();
    public DbSet<OpticalTemplateVersion> OpticalTemplateVersions => Set<OpticalTemplateVersion>();
    public DbSet<ExamImport> ExamImports => Set<ExamImport>();
    public DbSet<ImportedStudent> ImportedStudents => Set<ImportedStudent>();
    public DbSet<OpticalExamRecord> OpticalExamRecords => Set<OpticalExamRecord>();
    public DbSet<ImportValidationIssue> ImportValidationIssues => Set<ImportValidationIssue>();
    public DbSet<ExamAnswerKey> ExamAnswerKeys => Set<ExamAnswerKey>();
    public DbSet<ExamBooklet> ExamBooklets => Set<ExamBooklet>();
    public DbSet<ExamQuestion> ExamQuestions => Set<ExamQuestion>();
    public DbSet<BookletQuestion> BookletQuestions => Set<BookletQuestion>();
    public DbSet<StudentMatch> StudentMatches => Set<StudentMatch>();
    public DbSet<StudentMatchAudit> StudentMatchAudits => Set<StudentMatchAudit>();
    public DbSet<ExamResult> ExamResults => Set<ExamResult>();
    public DbSet<GradeAdjustment> GradeAdjustments => Set<GradeAdjustment>();
    public DbSet<StudentQuestionScore> StudentQuestionScores => Set<StudentQuestionScore>();
    public DbSet<ProjectGradeImport> ProjectGradeImports => Set<ProjectGradeImport>();
    public DbSet<CatalogCourse> CatalogCourses => Set<CatalogCourse>();
    public DbSet<LearningOutcomeSetVersion> LearningOutcomeSetVersions => Set<LearningOutcomeSetVersion>();
    public DbSet<LearningOutcome> LearningOutcomes => Set<LearningOutcome>();
    public DbSet<BolognaSnapshot> BolognaSnapshots => Set<BolognaSnapshot>();
    public DbSet<BolognaPreview> BolognaPreviews => Set<BolognaPreview>();
    public DbSet<QuestionLearningOutcome> QuestionLearningOutcomes => Set<QuestionLearningOutcome>();
    public DbSet<BookletQuestionMapping> BookletQuestionMappings => Set<BookletQuestionMapping>();
    public DbSet<BookletMappingSuggestion> BookletMappingSuggestions => Set<BookletMappingSuggestion>();
    public DbSet<QuestionCancellationSuggestion> QuestionCancellationSuggestions => Set<QuestionCancellationSuggestion>();
    public DbSet<PasswordResetRequest> PasswordResetRequests => Set<PasswordResetRequest>();
    public DbSet<GradingPolicyVersion> GradingPolicyVersions => Set<GradingPolicyVersion>();
    public DbSet<ExamAnswerKeyVersion> ExamAnswerKeyVersions => Set<ExamAnswerKeyVersion>();
    public DbSet<TermResult> TermResults => Set<TermResult>();
    public DbSet<CourseTermFreeze> CourseTermFreezes => Set<CourseTermFreeze>();
    public DbSet<CourseEvaluation> CourseEvaluations => Set<CourseEvaluation>();
    public DbSet<CourseReportSubmission> CourseReportSubmissions => Set<CourseReportSubmission>();
    public DbSet<CourseReportTransition> CourseReportTransitions => Set<CourseReportTransition>();
    public DbSet<QuestionPaperVersion> QuestionPaperVersions => Set<QuestionPaperVersion>();
    public DbSet<QuestionPaperApproval> QuestionPaperApprovals => Set<QuestionPaperApproval>();
    public DbSet<QuestionPaperAiParse> QuestionPaperAiParses => Set<QuestionPaperAiParse>();
    public DbSet<ExamCommentary> ExamCommentaries => Set<ExamCommentary>();
    public DbSet<TermCommentary> TermCommentaries => Set<TermCommentary>();
    public DbSet<CourseAssessmentPlanVersion> CourseAssessmentPlanVersions => Set<CourseAssessmentPlanVersion>();

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        EnsureAuditEntriesAreAppendOnly();
        EnsureOutcomeVersionsAreImmutable();
        EnsureAssessmentPlanVersionsAreImmutable();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        EnsureAuditEntriesAreAppendOnly();
        EnsureOutcomeVersionsAreImmutable();
        EnsureAssessmentPlanVersionsAreImmutable();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    private void EnsureAuditEntriesAreAppendOnly()
    {
        var changed = ChangeTracker.Entries<AuditEntry>().Any(item => item.State is EntityState.Modified or EntityState.Deleted);
        if (changed) throw new InvalidOperationException("Denetim kayıtları değiştirilemez veya silinemez.");
    }

    private void EnsureOutcomeVersionsAreImmutable()
    {
        var changed = ChangeTracker.Entries<LearningOutcome>().Any(item => item.State is EntityState.Modified or EntityState.Deleted)
            || ChangeTracker.Entries<LearningOutcomeSetVersion>().Any(item => item.State is EntityState.Modified or EntityState.Deleted);
        if (changed) throw new InvalidOperationException("Öğrenme çıktıları ve sürümleri değiştirilemez veya silinemez; yeni sürüm oluşturulmalıdır.");
    }

    private void EnsureAssessmentPlanVersionsAreImmutable()
    {
        var changed = ChangeTracker.Entries<CourseAssessmentPlanVersion>().Any(item => item.State is EntityState.Modified or EntityState.Deleted);
        if (changed) throw new InvalidOperationException("Değerlendirme planı sürümleri değiştirilemez veya silinemez; yeni sürüm oluşturulmalıdır.");
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<User>(entity =>
        {
            entity.HasKey(item => item.Id);
            entity.HasIndex(item => item.Username).IsUnique();
            entity.Property(item => item.Username).HasMaxLength(64).IsRequired();
            entity.Property(item => item.DisplayName).HasMaxLength(160).IsRequired();
            entity.Property(item => item.FirstName).HasMaxLength(80).IsRequired();
            entity.Property(item => item.LastName).HasMaxLength(80).IsRequired();
            entity.Property(item => item.PersonnelNumber).HasMaxLength(32);
            entity.HasIndex(item => item.PersonnelNumber).IsUnique().HasFilter("\"PersonnelNumber\" IS NOT NULL");
            entity.Property(item => item.PasswordHash).IsRequired();
            entity.Property(item => item.AuthSource).HasConversion<string>().HasMaxLength(32).HasDefaultValue(AuthSource.Local).IsRequired();
            entity.Property(item => item.ExternalSubject).HasMaxLength(256);
            entity.Property(item => item.TourDisabled).HasDefaultValue(false);
            entity.Property(item => item.CompletedTours)
                .HasConversion(
                    tours => JsonSerializer.Serialize(tours, (JsonSerializerOptions?)null),
                    json => JsonSerializer.Deserialize<List<string>>(json, (JsonSerializerOptions?)null) ?? new List<string>(),
                    new ValueComparer<List<string>>(
                        (left, right) => left!.SequenceEqual(right!),
                        tours => tours.Aggregate(0, (hash, tour) => HashCode.Combine(hash, tour.GetHashCode())),
                        tours => tours.ToList()))
                .HasDefaultValueSql("'[]'")
                .IsRequired();
            entity.HasOne(item => item.Department).WithMany().HasForeignKey(item => item.DepartmentId).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(item => item.DepartmentId);
        });
        modelBuilder.Entity<AcademicYear>(entity =>
        {
            entity.HasKey(item => item.Id);
            entity.HasIndex(item => item.Name).IsUnique();
            entity.Property(item => item.Name).HasMaxLength(32).IsRequired();
        });
        modelBuilder.Entity<Faculty>(entity =>
        {
            entity.HasKey(item => item.Id);
            entity.HasIndex(item => item.Name).IsUnique();
            entity.Property(item => item.Name).HasMaxLength(160).IsRequired();
        });
        modelBuilder.Entity<Department>(entity =>
        {
            entity.HasKey(item => item.Id);
            entity.HasIndex(item => new { item.FacultyId, item.Name }).IsUnique();
            entity.Property(item => item.Name).HasMaxLength(160).IsRequired();
            entity.HasOne(item => item.Faculty).WithMany(item => item.Departments).HasForeignKey(item => item.FacultyId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<Term>(entity =>
        {
            entity.HasKey(item => item.Id);
            entity.HasIndex(item => new { item.AcademicYearId, item.Season }).IsUnique();
            entity.Property(item => item.Season).HasConversion<string>().HasMaxLength(16).IsRequired();
            entity.Property(item => item.Status).HasConversion<string>().HasMaxLength(16).IsRequired();
            entity.HasOne(item => item.AcademicYear).WithMany(item => item.Terms).HasForeignKey(item => item.AcademicYearId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<AuditEntry>(entity =>
        {
            entity.HasKey(item => item.Id);
            entity.HasIndex(item => new { item.TargetType, item.TargetId });
            entity.HasIndex(item => item.CreatedAt);
            entity.HasIndex(item => new { item.FacultyId, item.CreatedAt });
            entity.HasIndex(item => new { item.CourseId, item.CreatedAt });
            entity.HasIndex(item => item.ReversesEntryId).IsUnique().HasFilter("\"ReversesEntryId\" IS NOT NULL");
            entity.Property(item => item.Action).HasMaxLength(64).IsRequired();
            entity.Property(item => item.TargetType).HasMaxLength(64).IsRequired();
            entity.HasOne(item => item.ActorUser).WithMany().HasForeignKey(item => item.ActorUserId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<Course>(entity =>
        {
            entity.HasKey(item => item.Id);
            entity.HasIndex(item => new { item.TermId, item.DepartmentId, item.Code }).IsUnique();
            entity.Property(item => item.Code).HasMaxLength(32).IsRequired();
            entity.Property(item => item.Name).HasMaxLength(160).IsRequired();
            entity.HasOne(item => item.AcademicYear).WithMany(item => item.Courses).HasForeignKey(item => item.AcademicYearId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(item => item.Department).WithMany(item => item.Courses).HasForeignKey(item => item.DepartmentId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(item => item.Term).WithMany(item => item.Courses).HasForeignKey(item => item.TermId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(item => item.CatalogCourse).WithMany(item => item.Courses).HasForeignKey(item => item.CatalogCourseId).IsRequired().OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(item => item.OutcomeSetVersion).WithMany().HasForeignKey(item => item.OutcomeSetVersionId).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(item => item.DepartmentId);
            entity.HasIndex(item => item.TermId);
        });
        modelBuilder.Entity<RoleAssignment>(entity =>
        {
            entity.HasKey(item => item.Id);
            entity.HasIndex(item => item.UserId);
            entity.HasIndex(item => item.UserId)
                .IsUnique()
                .HasFilter("\"Role\" = 'SystemAdmin'")
                .HasDatabaseName("IX_RoleAssignments_UserId_SystemAdmin");
            entity.ToTable(table => table.HasCheckConstraint(
                "CK_RoleAssignments_SystemAdminUnscoped",
                "\"Role\" <> 'SystemAdmin' OR (\"FacultyId\" IS NULL AND \"DepartmentId\" IS NULL)"));
            entity.Property(item => item.Role).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.HasOne(item => item.User).WithMany(item => item.RoleAssignments).HasForeignKey(item => item.UserId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(item => item.Faculty).WithMany().HasForeignKey(item => item.FacultyId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(item => item.Department).WithMany().HasForeignKey(item => item.DepartmentId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<CourseStaff>(entity =>
        {
            entity.HasKey(item => new { item.CourseId, item.UserId });
            entity.HasIndex(item => item.UserId);
            entity.Property(item => item.Kind).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.HasOne(item => item.Course).WithMany(item => item.Staff).HasForeignKey(item => item.CourseId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(item => item.User).WithMany(item => item.CourseStaffAssignments).HasForeignKey(item => item.UserId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(item => item.AssignedByUser).WithMany().HasForeignKey(item => item.AssignedByUserId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<Exam>(entity =>
        {
            entity.HasKey(item => item.Id);
            entity.HasIndex(item => new { item.CourseId, item.ExamType });
            entity.Property(item => item.ExamType).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.Property(item => item.EvaluationType).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.Property(item => item.Status).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.Property(item => item.EvaluationNote).HasMaxLength(2000);
            entity.HasOne(item => item.Course).WithMany(item => item.Exams).HasForeignKey(item => item.CourseId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(item => item.OpticalTemplateVersion).WithMany().HasForeignKey(item => item.OpticalTemplateVersionId).IsRequired().OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(item => item.OpticalTemplateVersionId);
        });
        modelBuilder.Entity<OpticalTemplate>(entity =>
        {
            entity.HasKey(item => item.Id);
            entity.Property(item => item.Name).HasMaxLength(160).IsRequired();
            entity.HasIndex(item => item.Name).IsUnique();
            entity.HasIndex(item => item.IsDefault).IsUnique().HasFilter("\"IsDefault\" = TRUE AND \"FacultyId\" IS NULL");
            entity.HasIndex(item => item.FacultyId);
            entity.HasIndex(item => item.FacultyId, "IX_OpticalTemplates_FacultyId_Default").IsUnique().HasFilter("\"IsDefault\" = TRUE AND \"FacultyId\" IS NOT NULL");
            entity.HasOne<Faculty>().WithMany().HasForeignKey(item => item.FacultyId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<OpticalTemplateVersion>(entity =>
        {
            entity.HasKey(item => item.Id);
            entity.HasIndex(item => new { item.OpticalTemplateId, item.VersionNo }).IsUnique();
            entity.Property(item => item.EncodingMode).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.HasOne(item => item.OpticalTemplate).WithMany(item => item.Versions).HasForeignKey(item => item.OpticalTemplateId).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<ExamImport>(entity =>
        {
            entity.HasKey(item => item.Id);
            entity.HasIndex(item => item.ExamId).IsUnique();
            entity.Property(item => item.OpticalFileName).HasMaxLength(255).IsRequired();
            entity.Property(item => item.ClassListFileName).HasMaxLength(255).IsRequired();
            entity.HasOne(item => item.Exam).WithMany(item => item.Imports).HasForeignKey(item => item.ExamId).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<ImportedStudent>(entity =>
        {
            entity.HasKey(item => item.Id);
            entity.HasIndex(item => new { item.ExamImportId, item.StudentNumber }).IsUnique();
            entity.Property(item => item.StudentNumber).HasMaxLength(64).IsRequired();
            entity.Property(item => item.FirstName).HasMaxLength(160).IsRequired();
            entity.Property(item => item.LastName).HasMaxLength(160).IsRequired();
            entity.Property(item => item.SourceFileName).HasMaxLength(255).IsRequired();
            entity.HasOne(item => item.ExamImport).WithMany(item => item.ImportedStudents).HasForeignKey(item => item.ExamImportId).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<OpticalExamRecord>(entity =>
        {
            entity.HasKey(item => item.Id);
            entity.HasIndex(item => new { item.ExamImportId, item.LineNumber }).IsUnique();
            entity.Property(item => item.IsAnswerKey).IsRequired();
            entity.Property(item => item.ExamTypeValue).HasMaxLength(16).IsRequired();
            entity.Property(item => item.StudentNumber).HasMaxLength(64).IsRequired();
            entity.Property(item => item.BookletType).HasMaxLength(16).IsRequired();
            entity.Property(item => item.Answers).HasMaxLength(4096).IsRequired();
            entity.Property(item => item.ErrorMessage).HasMaxLength(512);
            entity.HasOne(item => item.ExamImport).WithMany(item => item.OpticalExamRecords).HasForeignKey(item => item.ExamImportId).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<ImportValidationIssue>(entity =>
        {
            entity.HasKey(item => item.Id);
            entity.HasIndex(item => item.ExamImportId);
            entity.Property(item => item.Source).HasMaxLength(32).IsRequired();
            entity.Property(item => item.Message).HasMaxLength(512).IsRequired();
            entity.HasOne(item => item.ExamImport).WithMany(item => item.ValidationIssues).HasForeignKey(item => item.ExamImportId).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<ExamAnswerKey>(entity =>
        {
            entity.HasKey(item => item.Id);
            entity.HasIndex(item => item.ExamId).IsUnique();
            entity.Property(item => item.MaximumScore).HasPrecision(8, 2).IsRequired();
            entity.Property(item => item.CancelledQuestionPolicy).HasConversion<string>().HasMaxLength(64).IsRequired();
            entity.Property(item => item.Status).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.HasOne(item => item.Exam).WithOne(item => item.AnswerKey).HasForeignKey<ExamAnswerKey>(item => item.ExamId).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<ExamBooklet>(entity =>
        {
            entity.HasKey(item => item.Id);
            entity.HasIndex(item => new { item.ExamAnswerKeyId, item.BookletCode }).IsUnique();
            entity.Property(item => item.BookletCode).HasMaxLength(16).IsRequired();
            entity.HasOne(item => item.ExamAnswerKey).WithMany(item => item.Booklets).HasForeignKey(item => item.ExamAnswerKeyId).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<ExamQuestion>(entity =>
        {
            entity.HasKey(item => item.Id);
            entity.HasIndex(item => new { item.ExamAnswerKeyId, item.CanonicalQuestionNumber }).IsUnique();
            entity.Property(item => item.Points).HasPrecision(8, 4).IsRequired();
            entity.Property(item => item.Status).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.Property(item => item.Source).HasConversion<string>().HasMaxLength(32).HasDefaultValue(QuestionScoreSource.Optical).IsRequired();
            entity.HasOne(item => item.ExamAnswerKey).WithMany(item => item.Questions).HasForeignKey(item => item.ExamAnswerKeyId).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<BookletQuestion>(entity =>
        {
            entity.HasKey(item => item.Id);
            entity.HasIndex(item => new { item.ExamBookletId, item.DisplayQuestionNumber }).IsUnique();
            entity.HasIndex(item => new { item.ExamBookletId, item.ExamQuestionId }).IsUnique();
            entity.Property(item => item.AcceptedAnswers).HasMaxLength(16).IsRequired();
            entity.Property(item => item.Points).HasPrecision(8, 4);
            entity.Property(item => item.Status).HasConversion<string>().HasMaxLength(32).HasDefaultValue(ExamQuestionStatus.Active).IsRequired();
            entity.Property(item => item.CancellationPolicy).HasConversion<string>().HasMaxLength(32).HasDefaultValue(QuestionCancellationPolicy.AwardFullPoints).IsRequired();
            entity.HasOne(item => item.ExamBooklet).WithMany(item => item.Questions).HasForeignKey(item => item.ExamBookletId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(item => item.ExamQuestion).WithMany(item => item.BookletQuestions).HasForeignKey(item => item.ExamQuestionId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<StudentMatch>(entity =>
        {
            entity.HasKey(item => item.Id);
            entity.HasIndex(item => new { item.ExamId, item.ImportedStudentId }).IsUnique();
            entity.HasIndex(item => new { item.ExamId, item.OpticalExamRecordId }).IsUnique();
            entity.Property(item => item.MatchType).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.Property(item => item.Status).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.HasOne(item => item.Exam).WithMany().HasForeignKey(item => item.ExamId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(item => item.ImportedStudent).WithMany().HasForeignKey(item => item.ImportedStudentId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(item => item.OpticalExamRecord).WithMany().HasForeignKey(item => item.OpticalExamRecordId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(item => item.MatchedByUser).WithMany().HasForeignKey(item => item.MatchedByUserId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<StudentMatchAudit>(entity =>
        {
            entity.HasKey(item => item.Id);
            entity.HasIndex(item => new { item.ExamId, item.OccurredAt });
            entity.Property(item => item.Action).HasMaxLength(32).IsRequired();
            entity.HasOne(item => item.Exam).WithMany().HasForeignKey(item => item.ExamId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(item => item.StudentMatch).WithMany(item => item.Audits).HasForeignKey(item => item.StudentMatchId).OnDelete(DeleteBehavior.SetNull);
            entity.HasOne(item => item.User).WithMany().HasForeignKey(item => item.UserId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<ExamResult>(entity =>
        {
            entity.HasKey(item => item.Id);
            entity.HasIndex(item => new { item.ExamId, item.ImportedStudentId }).IsUnique();
            entity.Property(item => item.RawScore).HasPrecision(8, 2);
            entity.Property(item => item.AdjustedScore).HasPrecision(8, 2);
            entity.Property(item => item.ScaledScore).HasPrecision(8, 2);
            entity.Property(item => item.MethodVersion).HasDefaultValue(1);
            entity.Property(item => item.ManualScore).HasPrecision(8, 2).HasDefaultValue(0m);
            entity.Property(item => item.FinalizedScore).HasPrecision(8, 2);
            entity.Property(item => item.FinalizedLetterGrade).HasMaxLength(8);
            entity.Property(item => item.Status).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.HasOne(item => item.Exam).WithMany().HasForeignKey(item => item.ExamId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(item => item.ImportedStudent).WithMany().HasForeignKey(item => item.ImportedStudentId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<GradingPolicyVersion>().WithMany().HasForeignKey(item => item.GradingPolicyVersionId).OnDelete(DeleteBehavior.SetNull);
            entity.HasOne<ExamAnswerKeyVersion>().WithMany().HasForeignKey(item => item.AnswerKeyVersionId).OnDelete(DeleteBehavior.SetNull);
        });
        modelBuilder.Entity<StudentQuestionScore>(entity =>
        {
            entity.HasKey(item => item.Id);
            entity.HasIndex(item => new { item.ImportedStudentId, item.ExamQuestionId }).IsUnique();
            entity.HasIndex(item => item.ExamId);
            entity.Property(item => item.Points).HasPrecision(8, 2).IsRequired();
            entity.HasOne(item => item.Exam).WithMany().HasForeignKey(item => item.ExamId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(item => item.ImportedStudent).WithMany().HasForeignKey(item => item.ImportedStudentId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(item => item.ExamQuestion).WithMany().HasForeignKey(item => item.ExamQuestionId).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<GradeAdjustment>(entity =>
        {
            entity.HasKey(item => item.Id);
            entity.HasIndex(item => item.IdempotencyKey).IsUnique();
            entity.Property(item => item.Type).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.Property(item => item.Amount).HasPrecision(8, 2);
            entity.Property(item => item.PreviousScore).HasPrecision(8, 2);
            entity.Property(item => item.NewScore).HasPrecision(8, 2);
            entity.Property(item => item.IdempotencyKey).HasMaxLength(128);
            entity.Property(item => item.Reason).HasMaxLength(1000).IsRequired();
            entity.HasOne(item => item.ExamResult).WithMany(item => item.Adjustments).HasForeignKey(item => item.ExamResultId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(item => item.User).WithMany().HasForeignKey(item => item.UserId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<ProjectGradeImport>(entity =>
        {
            entity.HasKey(item => item.Id);
            entity.HasIndex(item => new { item.ExamId, item.ImportedStudentId }).IsUnique();
            entity.Property(item => item.ProjectScore).HasPrecision(8, 2).IsRequired();
            entity.Property(item => item.SourceFileName).HasMaxLength(255).IsRequired();
            entity.HasOne(item => item.Exam).WithMany().HasForeignKey(item => item.ExamId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(item => item.ImportedStudent).WithMany().HasForeignKey(item => item.ImportedStudentId).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<CatalogCourse>(entity =>
        {
            entity.HasKey(item => item.Id);
            entity.HasIndex(item => new { item.DepartmentId, item.Code }).IsUnique();
            entity.Property(item => item.Code).HasMaxLength(32).IsRequired();
            entity.Property(item => item.Name).HasMaxLength(160).IsRequired();
            entity.Property(item => item.Season).HasConversion<string>().HasMaxLength(16);
            entity.Property(item => item.Type).HasConversion<string>().HasMaxLength(16);
            entity.Property(item => item.Ects).HasPrecision(5, 2);
            entity.Property(item => item.Credit).HasPrecision(5, 2);
            entity.Property(item => item.CoordinatorUsername).HasMaxLength(64);
            entity.Property(item => item.CoordinatorName).HasMaxLength(160);
            entity.Property(item => item.BolognaDetailId).HasMaxLength(32);
            entity.Property(item => item.ProgramId).HasMaxLength(200);
            entity.HasOne(item => item.Department).WithMany().HasForeignKey(item => item.DepartmentId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(item => item.CoordinatorUser).WithMany().HasForeignKey(item => item.CoordinatorUserId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<LearningOutcomeSetVersion>(entity =>
        {
            entity.HasKey(item => item.Id);
            entity.HasIndex(item => new { item.CatalogCourseId, item.VersionNo }).IsUnique();
            entity.Property(item => item.Source).HasConversion<string>().HasMaxLength(16).IsRequired();
            entity.HasOne(item => item.CatalogCourse).WithMany(item => item.OutcomeSetVersions).HasForeignKey(item => item.CatalogCourseId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(item => item.CreatedByUser).WithMany().HasForeignKey(item => item.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<LearningOutcome>(entity =>
        {
            entity.HasKey(item => item.Id);
            entity.HasIndex(item => new { item.SetVersionId, item.Code }).IsUnique();
            entity.Property(item => item.Code).HasMaxLength(32).IsRequired();
            entity.Property(item => item.Description).HasMaxLength(2000).IsRequired();
            entity.HasOne(item => item.SetVersion).WithMany(item => item.Outcomes).HasForeignKey(item => item.SetVersionId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<BolognaSnapshot>(entity =>
        {
            entity.HasKey(item => item.Id);
            entity.HasIndex(item => new { item.DepartmentId, item.CreatedAt });
            entity.Property(item => item.Content).IsRequired();
            entity.HasOne(item => item.Department).WithMany().HasForeignKey(item => item.DepartmentId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<BolognaPreview>(entity =>
        {
            entity.HasKey(item => item.Id);
            entity.HasIndex(item => new { item.DepartmentId, item.CreatedAt });
            entity.Property(item => item.Source).HasConversion<string>().HasMaxLength(16).IsRequired();
            entity.Property(item => item.Content).IsRequired();
            entity.Property(item => item.CatalogFingerprint).HasMaxLength(64).IsRequired();
            entity.HasOne(item => item.Department).WithMany().HasForeignKey(item => item.DepartmentId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<QuestionLearningOutcome>(entity =>
        {
            entity.HasKey(item => item.Id);
            entity.HasIndex(item => new { item.ExamId, item.ExamQuestionId, item.LearningOutcomeId }).IsUnique();
            entity.Property(item => item.SharePercent).HasPrecision(5, 2).IsRequired();
            entity.HasOne(item => item.Exam).WithMany(item => item.QuestionLearningOutcomes).HasForeignKey(item => item.ExamId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(item => item.ExamQuestion).WithMany(item => item.LearningOutcomeLinks).HasForeignKey(item => item.ExamQuestionId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(item => item.LearningOutcome).WithMany(item => item.QuestionLinks).HasForeignKey(item => item.LearningOutcomeId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<BookletQuestionMapping>(entity =>
        {
            entity.HasKey(item => item.Id);
            entity.HasIndex(item => new { item.ExamId, item.BookletId, item.BookletQuestionNumber }).IsUnique();
            entity.HasIndex(item => new { item.ExamId, item.ReferenceBookletId, item.BookletId, item.ReferenceQuestionNumber }).IsUnique();
            entity.HasOne(item => item.Exam).WithMany(item => item.BookletQuestionMappings).HasForeignKey(item => item.ExamId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(item => item.ReferenceBooklet).WithMany(item => item.ReferenceMappings).HasForeignKey(item => item.ReferenceBookletId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(item => item.Booklet).WithMany(item => item.Mappings).HasForeignKey(item => item.BookletId).OnDelete(DeleteBehavior.Restrict);
            entity.Property(item => item.ChoiceMap).HasMaxLength(32);
        });
        modelBuilder.Entity<BookletMappingSuggestion>(entity =>
        {
            entity.HasKey(item => item.Id);
            entity.HasIndex(item => new { item.ExamId, item.BookletId, item.BookletQuestionNumber }).IsUnique();
            entity.HasIndex(item => new { item.ExamId, item.BookletId, item.ReferenceQuestionNumber }).IsUnique();
            entity.Property(item => item.ChoiceMap).HasMaxLength(32);
            entity.Property(item => item.Source).HasConversion<string>().HasMaxLength(16).IsRequired();
            entity.Property(item => item.Confidence).HasPrecision(4, 3);
            entity.HasOne(item => item.Exam).WithMany().HasForeignKey(item => item.ExamId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(item => item.ReferenceBooklet).WithMany().HasForeignKey(item => item.ReferenceBookletId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(item => item.Booklet).WithMany().HasForeignKey(item => item.BookletId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<QuestionCancellationSuggestion>(entity =>
        {
            entity.HasKey(item => item.Id);
            entity.HasIndex(item => new { item.ExamId, item.SourceBookletCode, item.SourceQuestionNumber, item.TargetBookletCode, item.TargetQuestionNumber }).IsUnique();
            entity.Property(item => item.SourceBookletCode).HasMaxLength(16).IsRequired();
            entity.Property(item => item.TargetBookletCode).HasMaxLength(16).IsRequired();
            entity.Property(item => item.Policy).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.Property(item => item.Status).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.HasOne(item => item.Exam).WithMany().HasForeignKey(item => item.ExamId).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<PasswordResetRequest>(entity =>
        {
            entity.HasKey(item => item.Id);
            entity.HasIndex(item => new { item.UserId, item.Status });
            entity.Property(item => item.Status).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.HasOne(item => item.User).WithMany().HasForeignKey(item => item.UserId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(item => item.ProcessedByUser).WithMany().HasForeignKey(item => item.ProcessedByUserId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<GradingPolicyVersion>(entity =>
        {
            entity.HasKey(item => item.Id);
            entity.HasIndex(item => new { item.FacultyId, item.VersionNo }).IsUnique();
            entity.Property(item => item.AaMinimum).HasPrecision(5, 2);
            entity.Property(item => item.BaMinimum).HasPrecision(5, 2);
            entity.Property(item => item.BbMinimum).HasPrecision(5, 2);
            entity.Property(item => item.CbMinimum).HasPrecision(5, 2);
            entity.Property(item => item.CcMinimum).HasPrecision(5, 2);
            entity.Property(item => item.DcMinimum).HasPrecision(5, 2);
            entity.Property(item => item.MidtermWeight).HasPrecision(5, 2);
            entity.Property(item => item.FinalWeight).HasPrecision(5, 2);
            entity.Property(item => item.MakeUpWeight).HasPrecision(5, 2);
            entity.Property(item => item.OutcomeSuccessThreshold)
                .HasPrecision(5, 2)
                .HasDefaultValue(60m)
                .HasSentinel(60m);
            entity.Property(item => item.MakeUpPolicy).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.Property(item => item.Reason).HasMaxLength(1000).IsRequired();
            entity.HasOne(item => item.Faculty).WithMany().HasForeignKey(item => item.FacultyId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(item => item.EffectiveTerm).WithMany().HasForeignKey(item => item.EffectiveTermId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<ExamAnswerKeyVersion>(entity =>
        {
            entity.HasKey(item => item.Id);
            entity.HasIndex(item => new { item.ExamId, item.VersionNo }).IsUnique();
            entity.Property(item => item.MaximumScore).HasPrecision(8, 2);
            entity.Property(item => item.Status).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.HasOne(item => item.Exam).WithMany().HasForeignKey(item => item.ExamId).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<QuestionPaperVersion>(entity =>
        {
            entity.HasKey(item => item.Id);
            entity.HasIndex(item => new { item.ExamId, item.VersionNo }).IsUnique();
            entity.Property(item => item.BookletCode).HasMaxLength(16);
            entity.Property(item => item.FileName).HasMaxLength(200).IsRequired();
            entity.Property(item => item.Format).HasConversion<string>().HasMaxLength(16).IsRequired();
            entity.Property(item => item.Content).IsRequired();
            entity.Property(item => item.ParseError).HasMaxLength(500);
            entity.HasOne(item => item.Exam).WithMany().HasForeignKey(item => item.ExamId).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<QuestionPaperApproval>(entity =>
        {
            entity.HasKey(item => item.Id);
            entity.HasIndex(item => new { item.QuestionPaperVersionId, item.ApprovedAt });
            entity.Property(item => item.QuestionsJson).IsRequired();
            entity.Property(item => item.Source).HasConversion<string>().HasMaxLength(24).HasDefaultValue(QuestionPaperParseSource.Rule).IsRequired();
            entity.Property(item => item.AiModel).HasMaxLength(100);
            entity.HasOne(item => item.QuestionPaperVersion).WithMany().HasForeignKey(item => item.QuestionPaperVersionId).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<QuestionPaperAiParse>(entity =>
        {
            entity.HasKey(item => item.Id);
            entity.HasIndex(item => item.QuestionPaperVersionId).IsUnique();
            entity.Property(item => item.ResultJson).IsRequired();
            entity.Property(item => item.Model).HasMaxLength(100).IsRequired();
            entity.HasOne(item => item.QuestionPaperVersion).WithMany().HasForeignKey(item => item.QuestionPaperVersionId).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<ExamCommentary>(entity =>
        {
            entity.HasKey(item => item.Id);
            entity.HasIndex(item => item.ExamId).IsUnique();
            entity.Property(item => item.Text).HasMaxLength(8000).IsRequired();
            entity.Property(item => item.SuggestionsJson).IsRequired();
            entity.Property(item => item.Source).HasConversion<string>().HasMaxLength(16).IsRequired();
            entity.Property(item => item.ModelName).HasMaxLength(100);
            entity.HasOne(item => item.Exam).WithMany().HasForeignKey(item => item.ExamId).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<TermCommentary>(entity =>
        {
            entity.HasKey(item => item.Id);
            entity.HasIndex(item => item.CourseId).IsUnique();
            entity.Property(item => item.Text).HasMaxLength(8000).IsRequired();
            entity.Property(item => item.SuggestionsJson).IsRequired();
            entity.Property(item => item.Source).HasConversion<string>().HasMaxLength(16).IsRequired();
            entity.Property(item => item.ModelName).HasMaxLength(100);
            entity.HasOne(item => item.Course).WithMany().HasForeignKey(item => item.CourseId).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<TermResult>(entity =>
        {
            entity.HasKey(item => item.Id);
            entity.HasIndex(item => new { item.CourseId, item.StudentNumber }).IsUnique();
            entity.Property(item => item.StudentNumber).HasMaxLength(64).IsRequired();
            entity.Property(item => item.StudentName).HasMaxLength(256).IsRequired();
            entity.Property(item => item.PassThreshold).HasPrecision(5, 2);
            entity.Property(item => item.MethodVersion).HasDefaultValue(1);
            entity.Property(item => item.MidtermScore).HasPrecision(8, 2);
            entity.Property(item => item.FinalScore).HasPrecision(8, 2);
            entity.Property(item => item.MakeUpScore).HasPrecision(8, 2);
            entity.Property(item => item.EffectiveExamScore).HasPrecision(8, 2);
            entity.Property(item => item.WeightedScore).HasPrecision(8, 2);
            entity.Property(item => item.MidtermWeight).HasPrecision(5, 2);
            entity.Property(item => item.FinalWeight).HasPrecision(5, 2);
            entity.Property(item => item.ProjectScore).HasPrecision(8, 2);
            entity.Property(item => item.HomeworkScore).HasPrecision(8, 2);
            entity.Property(item => item.PracticeScore).HasPrecision(8, 2);
            entity.Property(item => item.QuizScore).HasPrecision(8, 2);
            entity.Property(item => item.ProjectWeight).HasPrecision(5, 2);
            entity.Property(item => item.HomeworkWeight).HasPrecision(5, 2);
            entity.Property(item => item.PracticeWeight).HasPrecision(5, 2);
            entity.Property(item => item.QuizWeight).HasPrecision(5, 2);
            entity.Property(item => item.LetterGrade).HasMaxLength(8);
            entity.HasOne(item => item.Course).WithMany().HasForeignKey(item => item.CourseId).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<CourseEvaluation>(entity =>
        {
            entity.HasKey(item => item.Id);
            entity.HasIndex(item => item.CourseId).IsUnique();
            entity.Property(item => item.Evaluation).HasMaxLength(4000);
            entity.Property(item => item.Measures).HasMaxLength(4000);
            entity.HasOne(item => item.Course).WithMany().HasForeignKey(item => item.CourseId).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<CourseReportSubmission>(entity =>
        {
            entity.HasKey(item => item.Id);
            entity.HasIndex(item => item.CourseId).IsUnique();
            entity.Property(item => item.Status).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.Property(item => item.RevisionNote).HasMaxLength(2000);
            entity.HasOne(item => item.Course).WithMany().HasForeignKey(item => item.CourseId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(item => item.SubmittedByUser).WithMany().HasForeignKey(item => item.SubmittedByUserId).OnDelete(DeleteBehavior.SetNull);
        });
        modelBuilder.Entity<CourseReportTransition>(entity =>
        {
            entity.HasKey(item => item.Id);
            entity.HasIndex(item => new { item.CourseId, item.CreatedAt });
            entity.Property(item => item.FromStatus).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.Property(item => item.ToStatus).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.Property(item => item.Note).HasMaxLength(2000);
            entity.HasOne(item => item.Course).WithMany().HasForeignKey(item => item.CourseId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(item => item.ActorUser).WithMany().HasForeignKey(item => item.ActorUserId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<CourseTermFreeze>(entity =>
        {
            entity.HasKey(item => item.Id);
            entity.HasIndex(item => item.CourseId).IsUnique();
            entity.HasIndex(item => item.TermId);
            entity.Property(item => item.MidtermWeight).HasPrecision(5, 2);
            entity.Property(item => item.FinalWeight).HasPrecision(5, 2);
            entity.Property(item => item.ProjectWeight).HasPrecision(5, 2);
            entity.Property(item => item.HomeworkWeight).HasPrecision(5, 2);
            entity.Property(item => item.PracticeWeight).HasPrecision(5, 2);
            entity.Property(item => item.QuizWeight).HasPrecision(5, 2);
            entity.Property(item => item.PassThreshold).HasPrecision(5, 2);
            entity.Property(item => item.CombineRule).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.Property(item => item.MakeUpPolicy).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.Property(item => item.IncompleteComponents).HasMaxLength(200);
            entity.HasOne(item => item.Course).WithMany().HasForeignKey(item => item.CourseId).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<CourseAssessmentPlanVersion>(entity =>
        {
            entity.HasKey(item => item.Id);
            entity.HasIndex(item => new { item.CourseId, item.VersionNo }).IsUnique();
            entity.Property(item => item.MidtermWeight).HasPrecision(5, 2);
            entity.Property(item => item.FinalWeight).HasPrecision(5, 2);
            entity.Property(item => item.ProjectWeight).HasPrecision(5, 2);
            entity.Property(item => item.HomeworkWeight).HasPrecision(5, 2);
            entity.Property(item => item.PracticeWeight).HasPrecision(5, 2);
            entity.Property(item => item.QuizWeight).HasPrecision(5, 2);
            entity.Property(item => item.ProjectGroup).HasConversion<string>().HasMaxLength(32);
            entity.Property(item => item.HomeworkGroup).HasConversion<string>().HasMaxLength(32);
            entity.Property(item => item.PracticeGroup).HasConversion<string>().HasMaxLength(32);
            entity.Property(item => item.QuizGroup).HasConversion<string>().HasMaxLength(32);
            entity.Property(item => item.MakeUpRule).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.Property(item => item.CombineRule).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.Property(item => item.Reason).HasMaxLength(1000).IsRequired();
            entity.HasOne(item => item.Course).WithMany().HasForeignKey(item => item.CourseId).OnDelete(DeleteBehavior.Cascade);
        });
    }
}
