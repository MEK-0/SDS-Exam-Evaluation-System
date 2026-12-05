// Ders değerlendirme metinlerinin kaydını, kilidini, önceki dönem bilgisini ve ders dosyası indirmesini sınar.
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import * as examApi from '../../services/examApi';
import * as reportApi from '../../services/reportApi';
import type { CourseEvaluation } from '../../types/api';
import { actionLabel } from '../admin/auditLabels';
import { CourseFilePage } from './CourseFilePage';

vi.mock('../../services/reportApi', () => ({ getCourseEvaluation: vi.fn(), saveCourseEvaluation: vi.fn() }));
vi.mock('../../services/examApi', () => ({ downloadReport: vi.fn() }));
vi.mock('../exams/downloadBlob', () => ({ downloadBlob: vi.fn() }));

const evaluation: CourseEvaluation = {
  courseId: 'c1',
  termName: '2026-2027 Güz',
  evaluation: null,
  measures: null,
  isLocked: false,
  canEdit: true,
  previous: {
    courseId: 'c0',
    termName: '2025-2026 Güz',
    measures: 'Ek uygulama saati eklendi.',
    outcomes: [{ outcomeId: 'o1', code: 'ÖÇ1', versionNo: 1, description: 'Döngü kurar', previousSuccessRate: 40, currentSuccessRate: 65.5 }],
  },
};

function renderPage() {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  render(
    <QueryClientProvider client={client}>
      <MemoryRouter initialEntries={['/course/c1/course-file']}>
        <Routes>
          <Route path="/course/:courseId/course-file" element={<CourseFilePage />} />
        </Routes>
      </MemoryRouter>
    </QueryClientProvider>,
  );
}

beforeEach(() => {
  vi.resetAllMocks();
});

describe('CourseFilePage', () => {
  it('Y5_34_ShowsPreviousMeasuresAndSavesTexts', async () => {
    const user = userEvent.setup();
    const saved = { ...evaluation, evaluation: 'Hedefe ulaşıldı.' };
    vi.mocked(reportApi.getCourseEvaluation).mockResolvedValueOnce(evaluation).mockResolvedValue(saved);
    vi.mocked(reportApi.saveCourseEvaluation).mockResolvedValue(saved);
    renderPage();
    expect(await screen.findByText('Ek uygulama saati eklendi.')).toBeInTheDocument();
    const table = screen.getByRole('table', { name: 'Önceki dönemle öğrenme çıktısı başarıları' });
    expect(within(table).getByRole('cell', { name: '%65,5' })).toBeInTheDocument();
    await user.type(screen.getByLabelText('Dönem değerlendirmesi'), 'Hedefe ulaşıldı.');
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));
    expect(await screen.findByText('Ders değerlendirmesi kaydedildi.')).toBeInTheDocument();
    expect(reportApi.saveCourseEvaluation).toHaveBeenCalledWith('c1', { evaluation: 'Hedefe ulaşıldı.', measures: null });
  });

  it('Y5_34_ClosedTermDisablesTexts', async () => {
    vi.mocked(reportApi.getCourseEvaluation).mockResolvedValue({ ...evaluation, isLocked: true, canEdit: false, previous: null });
    renderPage();
    expect(await screen.findByLabelText('Alınan önlemler')).toBeDisabled();
    expect(screen.getByLabelText('Dönem değerlendirmesi')).toBeDisabled();
    expect(screen.queryByRole('button', { name: 'Kaydet' })).not.toBeInTheDocument();
    expect(screen.getByText('Bu dersin karşılaştırılabilecek önceki dönemi yok.')).toBeInTheDocument();
  });

  it('Y5_28_CourseFileIsAnonymousByDefaultAndShowsServerError', async () => {
    const user = userEvent.setup();
    vi.mocked(reportApi.getCourseEvaluation).mockResolvedValue(evaluation);
    vi.mocked(examApi.downloadReport).mockRejectedValue(new Error('Tamamlanmış sınavı olmayan ders için ders değerlendirme dosyası oluşturulamaz.'));
    renderPage();
    expect(await screen.findByRole('checkbox', { name: 'Kimlik bilgilerini gizle' })).toBeChecked();
    await user.click(screen.getByRole('button', { name: 'PDF İndir' }));
    expect(examApi.downloadReport).toHaveBeenLastCalledWith('courseFile', 'c1', 'pdf', { anonymous: true });
    expect(await screen.findByRole('alert')).toHaveTextContent('Tamamlanmış sınavı olmayan ders');
  });

  it('Y5_34_EvaluationAuditActionHasTurkishLabel', () => {
    expect(actionLabel('CourseEvaluationSaved')).toBe('Ders değerlendirmesi kaydedildi');
  });
});
