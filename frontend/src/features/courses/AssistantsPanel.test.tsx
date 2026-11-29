/* Yardımcılar panelinde Sorumlu'nun ekleyip kaldırabildiğini, Yardımcı'nın yalnız görebildiğini doğrular. */
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import * as courseApi from '../../services/courseApi';
import { authStore } from '../../services/authStore';
import { DEPARTMENT_ID, instructor } from '../../test/authUsers';
import type { Course, CourseStaffMember } from '../../types/api';
import { AssistantsPanel } from './AssistantsPanel';

vi.mock('../../services/courseApi', () => ({ getCourseStaff: vi.fn(), addAssistant: vi.fn(), removeAssistant: vi.fn() }));
vi.mock('../../services/adminApi', () => ({ getManagedUsers: vi.fn().mockResolvedValue([]) }));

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
};

const staff: CourseStaffMember[] = [
  { userId: 'u1', displayName: 'Sorumlu Hoca', username: 'sorumlu@selcuk.edu.tr', kind: 'Responsible', createdAt: '' },
  { userId: 'u2', displayName: 'Yardımcı Hoca', username: 'yardimci@selcuk.edu.tr', kind: 'Assistant', createdAt: '' },
];

function renderPanel() {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return render(<QueryClientProvider client={client}><AssistantsPanel course={course} /></QueryClientProvider>);
}

describe('AssistantsPanel', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    vi.mocked(courseApi.getCourseStaff).mockResolvedValue(staff);
    vi.mocked(courseApi.addAssistant).mockResolvedValue();
    vi.mocked(courseApi.removeAssistant).mockResolvedValue();
  });

  it('Y2_25_AssistantCannotEditAssistantsPanel', async () => {
    authStore.setSession('t', instructor({ id: 'u2' }));
    renderPanel();
    expect(await screen.findByText('Sorumlu Hoca')).toBeInTheDocument();
    expect(screen.getByText('Yardımcı')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Yardımcı Ekle' })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Yardımcıyı Kaldır' })).not.toBeInTheDocument();
  });

  it('Y2_25_ResponsibleCanAddAndRemoveAssistant', async () => {
    const user = userEvent.setup();
    authStore.setSession('t', instructor({ id: 'u1' }));
    renderPanel();
    await user.click(await screen.findByRole('button', { name: 'Yardımcıyı Kaldır' }));
    expect(courseApi.removeAssistant).toHaveBeenCalledWith('c1', 'u2');
    await user.type(screen.getByLabelText('Kullanıcı kimliği'), 'u3');
    await user.click(screen.getByRole('button', { name: 'Yardımcı Ekle' }));
    expect(courseApi.addAssistant).toHaveBeenCalledWith('c1', 'u3');
  });

  it('Y2_25_StaffLoadErrorOffersRetry', async () => {
    authStore.setSession('t', instructor({ id: 'u1' }));
    vi.mocked(courseApi.getCourseStaff).mockRejectedValue(new Error('Erişim yok.'));
    renderPanel();
    expect(await screen.findByText('Yardımcılar yüklenemedi')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Tekrar Dene' })).toBeInTheDocument();
  });
});
