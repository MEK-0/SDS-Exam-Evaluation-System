// Denetim kaydı işlem ve hedef türü değerlerini Türkçe etiketlere çevirir.
export const ACTION_LABELS: Record<string, string> = {
  CourseAssistantAssigned: 'Ders asistanı atandı',
  CourseAssistantRemoved: 'Ders asistanı kaldırıldı',
  CourseResponsibleAssigned: 'Ders sorumlusu atandı',
  CourseResponsibleRemoved: 'Ders sorumlusu kaldırıldı',
  DeanGranted: 'Dekanlık yetkisi verildi',
  DeanRevoked: 'Dekanlık yetkisi alındı',
  DepartmentHeadAssigned: 'Bölüm başkanı atandı',
  DepartmentHeadRemoved: 'Bölüm başkanı kaldırıldı',
  TermStatusChanged: 'Dönem durumu değişti',
  LoginSucceeded: 'Başarılı giriş',
  LoginFailed: 'Başarısız giriş',
  PasswordChanged: 'Şifre değiştirildi',
  PasswordResetApproved: 'Şifre sıfırlama onaylandı',
  PasswordResetRejected: 'Şifre sıfırlama reddedildi',
  UserCreated: 'Kullanıcı oluşturuldu',
  UserUpdated: 'Kullanıcı güncellendi',
  CourseCreated: 'Ders oluşturuldu',
  CourseUpdated: 'Ders güncellendi',
  ExamCompleted: 'Sınav tamamlandı',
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
  FilesImported: 'Dosyalar içe aktarıldı',
  ClassListImported: 'Sınıf listesi içe aktarıldı',
  FilesRemoved: 'Dosyalar kaldırıldı',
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
  GradeAdjustmentUndone: 'Not düzeltmesi geri alındı',
  StudentMatchDecisionUndone: 'Eşleştirme kararı geri alındı',
  CancellationDecisionUndone: 'İptal önerisi kararı geri alındı',
};

export const TARGET_TYPE_LABELS: Record<string, string> = {
  CancellationSuggestion: 'İptal önerisi',
  Course: 'Ders',
  Department: 'Bölüm',
  Exam: 'Sınav',
  ExamResult: 'Sınav sonucu',
  Faculty: 'Fakülte',
  GradeAdjustment: 'Not düzeltmesi',
  GradingPolicy: 'Notlandırma yönetmeliği',
  OpticalTemplate: 'Optik şablon',
  StudentMatch: 'Öğrenci eşleştirme',
  Term: 'Dönem',
  User: 'Kullanıcı',
};

export function actionLabel(action: string): string {
  return ACTION_LABELS[action] ?? action;
}

export function targetTypeLabel(targetType: string): string {
  return TARGET_TYPE_LABELS[targetType] ?? targetType;
}
