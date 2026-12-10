/* Ders sayfasında taslak sınavın silinmesini ve tamamlanmış sınavda silme düğmesinin görünmemesini doğrular. */
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import * as courseApi from '../../services/courseApi';
import * as examApi from '../../services/examApi';
import type { Course, Exam } from '../../types/api';
import { CoursePage } from './CoursePage';

vi.mock('../../services/courseApi', () => ({ getCourse: vi.fn(), getCourseStaff: vi.fn(), addAssistant: vi.fn(), removeAssistant: vi.fn() }));
vi.mock('../../services/examApi', () => ({ getExams: vi.fn(), createExam: vi.fn(), deleteExam: vi.fn() }));

const course: Course = {
  id: 'c1',
  code: 'BM-201',
  name: 'Ayrık Matematik',
  academicYearId: 'y1',
  academicYear: '2025-2026',
  instructorCount: 1,
  examCount: 2,
  termEvaluationAvailable: false,
  departmentId: 'd1',
  department: 'Bilgisayar Mühendisliği',
  termId: 't1',
  term: '2025-2026 Güz',
  termSeason: 'Fall',
  catalogCourseId: 'cc1',
  outcomeSetVersionId: null,
  canEdit: true,
  canManageStaff: true,
  canManageResponsibles: false, reportStatus: 'Draft', canSubmitReport: false, canWithdrawReport: false, reportRevisionNote: null, reportSubmittedAt: null, reportLocked: false,
};

function exam(id: string, status: Exam['status']): Exam {
  return {
    id,
    courseId: 'c1',
    examType: 'Midterm',
    evaluationType: 'MultipleChoice',
    status,
    createdAt: '2026-01-01T00:00:00Z',
    opticalTemplateId: 't1',
    opticalTemplateName: 'Şablon',
    opticalTemplateVersionId: 'v1',
    opticalTemplateVersionNo: 1,
  };
}

function renderPage() {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return render(
    <QueryClientProvider client={client}>
      <MemoryRouter initialEntries={['/course/c1']}>
        <Routes>
          <Route path="/course/:courseId" element={<CoursePage />} />
        </Routes>
      </MemoryRouter>
    </QueryClientProvider>,
  );
}

async function openMidtermModal(user: ReturnType<typeof userEvent.setup>) {
  await user.click((await screen.findAllByRole('button', { name: 'Sınav işlemleri' }))[0]);
  await user.click(screen.getByRole('menuitem', { name: 'Sınavı Düzenle' }));
  return screen.findByRole('dialog');
}

describe('CoursePage taslak sınav silme', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    vi.mocked(courseApi.getCourse).mockResolvedValue(course);
    vi.mocked(courseApi.getCourseStaff).mockResolvedValue([]);
    vi.mocked(examApi.getExams).mockResolvedValue([exam('completed-1', 'Completed'), exam('draft-2', 'Draft')]);
  });

  it('SIL1_DeleteButtonIsShownOnlyForDraftExams', async () => {
    const user = userEvent.setup();
    renderPage();

    const dialog = await openMidtermModal(user);

    expect(within(dialog).getAllByRole('button', { name: 'Sil' })).toHaveLength(1);
  });

  it('SIL2_ConfirmingDeletesTheDraftAndRefreshesExamList', async () => {
    vi.mocked(examApi.deleteExam).mockResolvedValue(undefined);
    const user = userEvent.setup();
    renderPage();
    const dialog = await openMidtermModal(user);
    vi.mocked(examApi.getExams).mockResolvedValue([exam('completed-1', 'Completed')]);

    await user.click(within(dialog).getByRole('button', { name: 'Sil' }));
    expect(screen.getByText('Bu taslak sınav ve yüklenen tüm verileri silinecek. Geri alınamaz.')).toBeInTheDocument();
    const buttons = screen.getAllByRole('button', { name: 'Sil' });
    await user.click(buttons[buttons.length - 1]);

    await waitFor(() => expect(examApi.deleteExam).toHaveBeenCalledWith('draft-2'));
    await waitFor(() => expect(vi.mocked(examApi.getExams).mock.calls.length).toBeGreaterThan(1));
  });

  it('SIL3_CancellingDoesNotDelete', async () => {
    const user = userEvent.setup();
    renderPage();
    const dialog = await openMidtermModal(user);

    await user.click(within(dialog).getByRole('button', { name: 'Sil' }));
    await user.click(screen.getByRole('button', { name: 'Vazgeç' }));

    expect(examApi.deleteExam).not.toHaveBeenCalled();
  });
});
