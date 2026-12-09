// Denetim kaydı işlem ve kayıt türü değerlerini arayüzdeki Türkçe etiketlerle aynı şekilde adlandırır.
using SDS.Application.Security;

namespace SDS.Application.Audit;

public static class AuditLabels
{
    private static readonly IReadOnlyDictionary<string, string> Actions = new Dictionary<string, string>
    {
        ["AssessmentPlanChanged"] = "Değerlendirme planı değişti",
        ["CourseAssistantAssigned"] = "Ders asistanı atandı",
        ["CourseAssistantRemoved"] = "Ders asistanı kaldırıldı",
        ["CourseResponsibleAssigned"] = "Ders sorumlusu atandı",
        ["CourseResponsibleRemoved"] = "Ders sorumlusu kaldırıldı",
        ["DeanGranted"] = "Dekanlık yetkisi verildi",
        ["DeanRevoked"] = "Dekanlık yetkisi alındı",
        ["DepartmentHeadAssigned"] = "Bölüm başkanı atandı",
        ["DepartmentHeadRemoved"] = "Bölüm başkanı kaldırıldı",
        ["TermStatusChanged"] = "Dönem durumu değişti",
        ["TermResultsRecalculated"] = "Dönem sonuçları yeniden hesaplandı",
        ["LoginSucceeded"] = "Başarılı giriş",
        ["LoginFailed"] = "Başarısız giriş",
        ["PasswordChanged"] = "Şifre değiştirildi",
        ["PasswordResetApproved"] = "Şifre sıfırlama onaylandı",
        ["PasswordResetRejected"] = "Şifre sıfırlama reddedildi",
        ["UserCreated"] = "Kullanıcı oluşturuldu",
        ["UserUpdated"] = "Kullanıcı güncellendi",
        ["CourseCreated"] = "Ders oluşturuldu",
        ["CourseUpdated"] = "Ders güncellendi",
        ["CourseEvaluationSaved"] = "Ders değerlendirmesi kaydedildi",
        ["CoordinatorLinked"] = "Koordinatör hesabı derslere bağlandı",
        ["LearningOutcomeAdded"] = "Öğrenme çıktısı eklendi",
        ["OutcomeSetVersionChanged"] = "Öğrenme çıktısı sürümü değişti",
        ["BolognaImportApplied"] = "Bologna içe aktarma uygulandı",
        ["ExamCompleted"] = "Sınav tamamlandı",
        ["ExamReportInfoSaved"] = "Sınav rapor bilgileri kaydedildi",
        ["GradesRecalculated"] = "Notlar yeniden hesaplandı",
        ["GradeAdjusted"] = "Not düzeltildi",
        ["BonusApplied"] = "Bonus uygulandı",
        ["ProjectGradesImported"] = "Proje notları yüklendi",
        ["OpenEndedSettingsSaved"] = "Açık uçlu ayarlar kaydedildi",
        ["OpenEndedGradeSaved"] = "Açık uçlu not kaydedildi",
        ["OpenEndedGradesImported"] = "Açık uçlu notlar yüklendi",
        ["AnswerKeyValidated"] = "Cevap anahtarı doğrulandı",
        ["AnswerKeySaved"] = "Cevap anahtarı kaydedildi",
        ["CancellationSuggestionApproved"] = "Soru iptal önerisi onaylandı",
        ["CancellationSuggestionRejected"] = "Soru iptal önerisi reddedildi",
        ["QuestionPaperUploaded"] = "Soru dosyası yüklendi",
        ["QuestionPaperApproved"] = "Soru dosyası soruları onaylandı",
        ["FilesImported"] = "Dosyalar içe aktarıldı",
        ["ClassListImported"] = "Sınıf listesi içe aktarıldı",
        ["FilesRemoved"] = "Dosyalar kaldırıldı",
        ["ExamDeleted"] = "Taslak sınav silindi",
        ["GradedStudentsRemoved"] = "Notu olan öğrenciler listeden silindi",
        ["StudentMatchingRun"] = "Öğrenci eşleştirme çalıştırıldı",
        ["StudentMatchingConfirmed"] = "Öğrenci eşleştirme onaylandı",
        ["StudentMatchManual"] = "Manuel eşleştirme yapıldı",
        ["StudentMatchAbsent"] = "Öğrenci sınava girmedi işaretlendi",
        ["StudentMatchOpticalIgnored"] = "Optik kayıt yoksayıldı",
        ["StudentMatchRemoved"] = "Eşleştirme kaldırıldı",
        ["GradingPolicyChanged"] = "Notlandırma yönetmeliği değişti",
        ["OpticalSettingsChanged"] = "Optik form ayarları değişti",
        ["OpticalTemplateCreated"] = "Optik şablon oluşturuldu",
        ["OpticalTemplateUpdated"] = "Optik şablon güncellendi",
        ["OpticalTemplateDefaultChanged"] = "Varsayılan optik şablon değişti",
        ["OpticalTemplateBound"] = "Optik şablon sınava bağlandı",
        ["OpticalTemplateCopied"] = "Optik şablon kopyalandı",
        ["GradeAdjustmentUndone"] = "Not düzeltmesi geri alındı",
        ["GradeBonusUndone"] = "Bonus geri alındı",
        ["StudentMatchDecisionUndone"] = "Eşleştirme kararı geri alındı",
        ["CancellationDecisionUndone"] = "İptal önerisi kararı geri alındı",
        [AuditActions.AuditLogExported] = "İşlem kayıtları dışa aktarıldı",
    };

    private static readonly IReadOnlyDictionary<string, string> TargetTypes = new Dictionary<string, string>
    {
        ["CancellationSuggestion"] = "İptal önerisi",
        ["Course"] = "Ders",
        ["CourseAssessmentPlanVersion"] = "Değerlendirme planı sürümü",
        ["Department"] = "Bölüm",
        ["Exam"] = "Sınav",
        ["ExamResult"] = "Sınav sonucu",
        ["Faculty"] = "Fakülte",
        ["GradeAdjustment"] = "Not düzeltmesi",
        ["GradeBonus"] = "Bonus işlemi",
        ["GradingPolicy"] = "Notlandırma yönetmeliği",
        ["ImportedStudent"] = "Sınav öğrencisi",
        ["GradingPolicyVersion"] = "Notlandırma yönetmeliği sürümü",
        ["OpticalTemplate"] = "Optik şablon",
        ["StudentMatch"] = "Öğrenci eşleştirme",
        ["Term"] = "Dönem",
        ["User"] = "Kullanıcı",
        [AuditTargetTypes.AuditLog] = "İşlem kayıtları",
    };

    public static string Action(string action) => Actions.TryGetValue(action, out var label) ? label : action;

    public static string TargetType(string targetType) => TargetTypes.TryGetValue(targetType, out var label) ? label : targetType;
}
