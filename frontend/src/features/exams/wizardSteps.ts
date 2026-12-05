/* Sınav türüne göre wizard adım etiketlerini ve not giriş durumu etiketlerini içerir. */
import type { EvaluationType, GradeStatus } from '../../types/api';

export const wizardSteps = ['Dosya Yükleme', 'Cevap Anahtarı', 'Veri Eşleştirme', 'Not Düzenleme', 'Öğrenme Çıktıları'];
export const openEndedSteps = ['Sınıf Listesi', 'Soru Sayısı', 'Not Yükleme', 'Not Düzenleme', 'Öğrenme Çıktıları'];
export const mixedSteps = ['Dosya Yükleme', 'Cevap Anahtarı', 'Veri Eşleştirme', 'Açık Uçlu Puanlar', 'Not Düzenleme', 'Öğrenme Çıktıları'];

export const gradeStatusLabels: Record<GradeStatus, string> = {
  Graded: 'Notlandırıldı',
  Absent: 'Sınava girmedi',
  NotEntered: 'Not girilmedi',
  Incomplete: 'Eksik giriş',
};

export function stepsFor(evaluationType: EvaluationType): string[] {
  if (evaluationType === 'Mixed') return mixedSteps;
  return evaluationType === 'OpenEnded' ? openEndedSteps : wizardSteps;
}
