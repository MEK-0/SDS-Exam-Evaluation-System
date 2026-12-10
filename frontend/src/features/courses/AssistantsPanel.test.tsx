/* Yardımcılar panelinde Sorumlu'nun ekleyip kaldırabildiğini, Yardımcı'nın yalnız görebildiğini doğrular. */
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import * as courseApi from '../../services/courseApi';
import { authStore } from '../../services/authStore';
import { DEPARTMENT_ID, instructor } from '../../test/authUsers';
import type { Course, CourseStaffMember } from '../../types/api';
import { AssistantsPanel } from './AssistantsPanel';

vi.mock('../../services/courseApi', () => ({ getCourseStaff: vi.fn(), addAssistant: vi.fn(), removeAssistant: vi.fn(), getAssistantCandidates: vi.fn() }));

const course: Course = {
  id: 'c1',
  code: 'BM-201',
  name: 'Ayrık Matematik',
  academicYearId: 'y1',
  academicYear: '2025-2026',
  instructorCount: 2,
  examCount: 0,
  termEvaluationAvailable: false,
  departmentId: DEPARTMENT_ID,
  department: 'Bilgisayar',
  termId: 't1',
  term: '2025-2026 Güz',
  termSeason: 'Fall',
  catalogCourseId: 'cc1',
  outcomeSetVersionId: null,
  canEdit: true,
  canManageStaff: true,
  canManageResponsibles: false, reportStatus: 'Draft', canSubmitReport: false, canWithdrawReport: false, reportRevisionNote: null, reportSubmittedAt: null, reportLocked: false,
};

const staff: CourseStaffMember[] = [
  { userId: 'u1', displayName: 'Sorumlu Hoca', username: 'sorumlu@selcuk.edu.tr', kind: 'Responsible', createdAt: '' },
  { userId: 'u2', displayName: 'Yardımcı Hoca', username: 'yardimci@selcuk.edu.tr', kind: 'Assistant', createdAt: '' },
];

function renderPanel(target: Course = course) {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return render(<QueryClientProvider client={client}><AssistantsPanel course={target} /></QueryClientProvider>);
}

describe('AssistantsPanel', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    vi.mocked(courseApi.getCourseStaff).mockResolvedValue(staff);
    vi.mocked(courseApi.addAssistant).mockResolvedValue();
    vi.mocked(courseApi.removeAssistant).mockResolvedValue();
    vi.mocked(courseApi.getAssistantCandidates).mockResolvedValue([
      { id: 'u3', displayName: 'Aday Hoca', username: 'aday@selcuk.edu.tr', departmentName: 'Bilgisayar' },
    ]);
  });

  it('Y2_25_AssistantCannotEditAssistantsPanel', async () => {
    authStore.setSession('t', instructor({ id: 'u2' }));
    renderPanel({ ...course, canManageStaff: false });
    expect(await screen.findByText('Sorumlu Hoca')).toBeInTheDocument();
    expect(screen.getByText('Yardımcı')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Yardımcı Ekle' })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Yardımcıyı Kaldır' })).not.toBeInTheDocument();
  });

  it('Y2_25_ResponsibleCanRemoveAssistant', async () => {
    const user = userEvent.setup();
    authStore.setSession('t', instructor({ id: 'u1' }));
    renderPanel();
    await user.click(await screen.findByRole('button', { name: 'Yardımcıyı Kaldır' }));
    expect(courseApi.removeAssistant).toHaveBeenCalledWith('c1', 'u2');
  });

  it('Y2_25_ResponsibleFindsCandidateByName', async () => {
    const user = userEvent.setup();
    authStore.setSession('t', instructor({ id: 'u1' }));
    renderPanel();
    await user.type(await screen.findByLabelText(/Yardımcı ara/), 'Aday');
    await waitFor(() => expect(courseApi.getAssistantCandidates).toHaveBeenCalledWith('c1', 'Aday'));
    await user.click(await screen.findByRole('button', { name: /Aday Hoca/ }));
    await user.click(screen.getByRole('button', { name: 'Yardımcı Ekle' }));
    expect(courseApi.addAssistant).toHaveBeenCalledWith('c1', 'u3');
  });

  it('Y2_25_SearchNeedsThreeCharacters', async () => {
    const user = userEvent.setup();
    authStore.setSession('t', instructor({ id: 'u1' }));
    renderPanel();
    await user.type(await screen.findByLabelText(/Yardımcı ara/), 'Ay');
    expect(screen.getByText('Aramak için en az 3 karakter yazın.')).toBeInTheDocument();
    await new Promise(resolve => setTimeout(resolve, 500));
    expect(courseApi.getAssistantCandidates).not.toHaveBeenCalled();
    expect(screen.getByRole('button', { name: 'Yardımcı Ekle' })).toBeDisabled();
  });

  it('Y2_25_StaffLoadErrorOffersRetry', async () => {
    authStore.setSession('t', instructor({ id: 'u1' }));
    vi.mocked(courseApi.getCourseStaff).mockRejectedValue(new Error('Erişim yok.'));
    renderPanel();
    expect(await screen.findByText('Yardımcılar yüklenemedi')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Tekrar Dene' })).toBeInTheDocument();
  });
});
