// Denetim kaydı işlem ve hedef türü değerlerini Türkçe etiketlere çevirir.
export const ACTION_LABELS: Record<string, string> = {
  AssessmentPlanChanged: 'Değerlendirme planı değişti',
  CourseAssistantAssigned: 'Ders asistanı atandı',
  CourseAssistantRemoved: 'Ders asistanı kaldırıldı',
  CourseResponsibleAssigned: 'Ders sorumlusu atandı',
  CourseResponsibleRemoved: 'Ders sorumlusu kaldırıldı',
  DeanGranted: 'Dekanlık yetkisi verildi',
  DeanRevoked: 'Dekanlık yetkisi alındı',
  ReportSubmitted: 'Rapor bölüm başkanlığına gönderildi',
  ReportWithdrawn: 'Rapor geri çekildi',
  ReportRevisionRequested: 'Rapor için revizyon istendi',
  ReportAcceptanceReopened: 'Kabul edilen rapor için revizyon istendi',
  ReportAccepted: 'Rapor kabul edildi',
  SystemAdminGranted: 'Sistem Yöneticisi yetkisi verildi',
  PasswordResetBySystem: 'Şifre sistem yöneticisi tarafından sıfırlandı',
  AiSettingsTested: 'Yapay zekâ bağlantısı test edildi',
  DepartmentHeadAssigned: 'Bölüm başkanı atandı',
  DepartmentHeadRemoved: 'Bölüm başkanı kaldırıldı',
  TermStatusChanged: 'Dönem durumu değişti',
  TermResultsRecalculated: 'Dönem sonuçları yeniden hesaplandı',
  LoginSucceeded: 'Başarılı giriş',
  LoginFailed: 'Başarısız giriş',
  PasswordChanged: 'Şifre değiştirildi',
  PasswordResetApproved: 'Şifre sıfırlama onaylandı',
  PasswordResetRejected: 'Şifre sıfırlama reddedildi',
  UserCreated: 'Kullanıcı oluşturuldu',
  UserUpdated: 'Kullanıcı güncellendi',
  CourseCreated: 'Ders oluşturuldu',
  CourseUpdated: 'Ders güncellendi',
  CourseEvaluationSaved: 'Ders değerlendirmesi kaydedildi',
  CoordinatorLinked: 'Koordinatör hesabı derslere bağlandı',
  LearningOutcomeAdded: 'Öğrenme çıktısı eklendi',
  OutcomeSetVersionChanged: 'Öğrenme çıktısı sürümü değişti',
  BolognaImportApplied: 'Bologna içe aktarma uygulandı',
  ExamCompleted: 'Sınav tamamlandı',
  ExamReportInfoSaved: 'Sınav rapor bilgileri kaydedildi',
  GradesRecalculated: 'Notlar yeniden hesaplandı',
  GradeAdjusted: 'Not düzeltildi',
  BonusApplied: 'Bonus uygulandı',
  ProjectGradesImported: 'Proje notları yüklendi',
  OpenEndedSettingsSaved: 'Açık uçlu ayarlar kaydedildi',
  OpenEndedGradeSaved: 'Açık uçlu not kaydedildi',
  OpenEndedGradesImported: 'Açık uçlu notlar yüklendi',
  AnswerKeyValidated: 'Cevap anahtarı doğrulandı',
  AnswerKeySaved: 'Cevap anahtarı kaydedildi',
  CancellationSuggestionApproved: 'Soru iptal önerisi onaylandı',
  CancellationSuggestionRejected: 'Soru iptal önerisi reddedildi',
  AiSuggestionGenerated: 'Yapay zekâ ÖÇ önerisi üretildi',
  AiQuestionPaperParsed: 'Sınav kağıdı yapay zekâ ile ayrıştırıldı',
  AiSuggestionAccepted: 'Yapay zekâ ÖÇ önerisi kabul edildi',
  AiCommentaryGenerated: 'Yapay zekâ sınav değerlendirmesi taslağı üretildi',
  ExamCommentarySaved: 'Sınav değerlendirmesi kaydedildi',
  AiTermCommentaryGenerated: 'Yapay zekâ dönem değerlendirmesi taslağı üretildi',
  TermCommentarySaved: 'Dönem değerlendirmesi kaydedildi',
  QuestionPaperUploaded: 'Sınav kağıdı yüklendi',
  QuestionPaperApproved: 'Sınav kağıdı soruları onaylandı',
  QuestionPaperDeleted: 'Sınav kağıdı silindi',
  BookletMappingSuggested: 'Kitapçık eşleme önerisi üretildi',
  BookletMappingApproved: 'Kitapçık eşleme önerisi onaylandı',
  BookletMappingRejected: 'Kitapçık eşleme önerisi reddedildi',
  FilesImported: 'Dosyalar içe aktarıldı',
  ClassListImported: 'Sınıf listesi içe aktarıldı',
  FilesRemoved: 'Dosyalar kaldırıldı',
  ExamDeleted: 'Taslak sınav silindi',
  GradedStudentsRemoved: 'Notu olan öğrenciler listeden silindi',
  StudentMatchingRun: 'Öğrenci eşleştirme çalıştırıldı',
  StudentMatchingConfirmed: 'Öğrenci eşleştirme onaylandı',
  StudentMatchManual: 'Manuel eşleştirme yapıldı',
  StudentMatchAbsent: 'Öğrenci sınava girmedi işaretlendi',
  StudentMatchOpticalIgnored: 'Optik kayıt yoksayıldı',
  StudentMatchRemoved: 'Eşleştirme kaldırıldı',
  GradingPolicyChanged: 'Notlandırma yönetmeliği değişti',
  OpticalSettingsChanged: 'Optik form ayarları değişti',
  OpticalTemplateCreated: 'Optik şablon oluşturuldu',
  OpticalTemplateUpdated: 'Optik şablon güncellendi',
  OpticalTemplateDefaultChanged: 'Varsayılan optik şablon değişti',
  OpticalTemplateBound: 'Optik şablon sınava bağlandı',
  OpticalTemplateCopied: 'Optik şablon kopyalandı',
  GradeAdjustmentUndone: 'Not düzeltmesi geri alındı',
  GradeBonusUndone: 'Bonus geri alındı',
  StudentMatchDecisionUndone: 'Eşleştirme kararı geri alındı',
  CancellationDecisionUndone: 'İptal önerisi kararı geri alındı',
  AuditLogExported: 'İşlem kayıtları dışa aktarıldı',
};

export const TARGET_TYPE_LABELS: Record<string, string> = {
  CancellationSuggestion: 'İptal önerisi',
  AuditLog: 'İşlem kayıtları',
  Course: 'Ders',
  CourseAssessmentPlanVersion: 'Değerlendirme planı sürümü',
  Department: 'Bölüm',
  Exam: 'Sınav',
  ExamResult: 'Sınav sonucu',
  Faculty: 'Fakülte',
  GradeAdjustment: 'Not düzeltmesi',
  GradeBonus: 'Bonus işlemi',
  GradingPolicy: 'Notlandırma yönetmeliği',
  ImportedStudent: 'Sınav öğrencisi',
  GradingPolicyVersion: 'Notlandırma yönetmeliği sürümü',
  OpticalTemplate: 'Optik şablon',
  StudentMatch: 'Öğrenci eşleştirme',
  Term: 'Dönem',
  User: 'Kullanıcı',
};

export interface AuditValues {
  text: string;
  items: string[];
}

export function describeAuditValues(action: string, oldValue: string | null, newValue: string | null): AuditValues {
  if (action === 'GradedStudentsRemoved' && oldValue?.startsWith('GradedStudents=')) {
    const [total, ...students] = oldValue.split(';').filter(part => part !== '');
    return {
      text: `${total.slice('GradedStudents='.length)} notlu öğrenci silindi`,
      items: students.map(describeRemovedStudent),
    };
  }
  if (action === 'TermResultsRecalculated' && newValue?.startsWith('ChangedStudents=')) {
    return { text: `${newValue.slice('ChangedStudents='.length)} öğrencinin dönem sonucu değişti`, items: [] };
  }
  const previous = action === 'StudentMatchManual' && oldValue === 'Replaced' ? 'Önceki eşleştirme değiştirildi' : oldValue;
  return { text: [previous, newValue].filter(value => value !== null && value !== '').join(' → '), items: [] };
}

function describeRemovedStudent(part: string): string {
  const [studentNumber, score] = part.split('=');
  if (score === undefined || score === '-') return `${studentNumber}: nihai not yok`;
  return `${studentNumber}: ${score.replace('.', ',')}`;
}

export function actionLabel(action: string): string {
  return ACTION_LABELS[action] ?? action;
}

export function targetTypeLabel(targetType: string): string {
  return TARGET_TYPE_LABELS[targetType] ?? targetType;
}
