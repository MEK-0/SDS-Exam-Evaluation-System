// Sınav bileşeni türlerinin Türkçe etiketlerini tek yerde tanımlar.
import type { ExamType } from '../../types/api';

export const EXAM_TYPE_LABELS: Record<ExamType, string> = {
  Midterm: 'Vize',
  Final: 'Final',
  MakeUp: 'Bütünleme',
  Project: 'Proje',
  Homework: 'Ödev',
  Practice: 'Uygulama',
  Quiz: 'Kısa Sınav',
};
