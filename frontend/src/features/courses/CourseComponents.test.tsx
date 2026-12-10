/* Ders sayfasında yeni bileşenlerde sınav girişini ve aynı bileşendeki birden çok sınavın listelenmesini sınar. */
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import * as courseApi from '../../services/courseApi';
import * as examApi from '../../services/examApi';
import type { Course, Exam } from '../../types/api';
import { CoursePage } from './CoursePage';

vi.mock('../../services/courseApi', () => ({ getCourse: vi.fn(), getCourseStaff: vi.fn(), getAssessmentPlan: vi.fn() }));
vi.mock('../../services/examApi', () => ({ getExams: vi.fn(), createExam: vi.fn() }));

const course: Course = {
  id: 'c1',
  code: 'BM-201',
  name: 'Ayrık Matematik',
  academicYearId: 'y1',
  academicYear: '2026-2027',
  instructorCount: 1,
  examCount: 2,
  termEvaluationAvailable: false,
  departmentId: 'd1',
  department: 'Bilgisayar Mühendisliği',
  termId: 't1',
  term: 'Güz',
  termSeason: 'Fall',
  catalogCourseId: 'cc1',
  outcomeSetVersionId: null,
  canEdit: true,
  canManageStaff: true,
  canManageResponsibles: false, reportStatus: 'Draft', canSubmitReport: false, canWithdrawReport: false, reportRevisionNote: null, reportSubmittedAt: null, reportLocked: false,
};

function quiz(id: string): Exam {
  return { id, courseId: 'c1', examType: 'Quiz', evaluationType: 'OpenEnded', status: 'Draft', createdAt: '2026-10-01T00:00:00Z', opticalTemplateId: 't1', opticalTemplateName: 'Şablon', opticalTemplateVersionId: 'v1', opticalTemplateVersionNo: 1 };
}

function renderPage() {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  render(
    <QueryClientProvider client={client}>
      <MemoryRouter initialEntries={['/course/c1']}>
        <Routes>
          <Route path="/course/:courseId" element={<CoursePage />} />
        </Routes>
      </MemoryRouter>
    </QueryClientProvider>,
  );
}

beforeEach(() => {
  vi.resetAllMocks();
  vi.mocked(courseApi.getCourse).mockResolvedValue(course);
  vi.mocked(courseApi.getCourseStaff).mockResolvedValue([]);
  vi.mocked(courseApi.getAssessmentPlan).mockRejectedValue(new Error('Plan yok'));
  vi.mocked(examApi.getExams).mockResolvedValue([quiz('quiz-one'), quiz('quiz-two')]);
});

describe('CoursePage değerlendirme bileşenleri', () => {
  it.each([
    ['Project', 3],
    ['Homework', 4],
    ['Practice', 5],
    ['Quiz', 6],
  ] as const)('Y3_2_%sExamCanBeCreated', async (examType, menuIndex) => {
    vi.mocked(examApi.createExam).mockResolvedValue({ ...quiz('new'), examType });
    const user = userEvent.setup();
    renderPage();
    await user.click((await screen.findAllByRole('button', { name: 'Sınav işlemleri' }))[menuIndex]);
    await user.click(screen.getByRole('menuitem', { name: 'Yeni Sınav Girişi' }));
    await user.click(screen.getByRole('button', { name: 'Açık Uçlu' }));
    await waitFor(() => expect(examApi.createExam).toHaveBeenCalledWith('c1', { examType, evaluationType: 'OpenEnded' }));
  });

  it('K41_MultipleExamsOfSameComponentAreListed', async () => {
    const user = userEvent.setup();
    renderPage();
    await user.click((await screen.findAllByRole('button', { name: 'Sınav işlemleri' }))[6]);
    await user.click(screen.getByRole('menuitem', { name: 'Sınavı Düzenle' }));
    expect(screen.getByRole('dialog', { name: 'Kısa Sınav sınav işlemleri' })).toBeInTheDocument();
    expect(screen.getByText('Kayıt: quiz-one')).toBeInTheDocument();
    expect(screen.getByText('Kayıt: quiz-two')).toBeInTheDocument();
  });
});
