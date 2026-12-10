/* M11: bölüm başkanının panosunda "İnceleme bekleyen rapor" sayacını ve bağlantısını sınar. */
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import * as courseApi from '../../services/courseApi';
import { authStore } from '../../services/authStore';
import * as organizationApi from '../../services/organizationApi';
import * as submissionApi from '../../services/reportSubmissionApi';
import { head, instructor } from '../../test/authUsers';
import type { AuthUser } from '../../types/api';
import { DashboardPage } from './DashboardPage';

vi.mock('../../services/courseApi', () => ({ getCourses: vi.fn(), getAcademicYears: vi.fn(), createCourse: vi.fn(), assignInstructor: vi.fn() }));
vi.mock('../../services/organizationApi', () => ({ getOrganization: vi.fn() }));
vi.mock('../../services/reportSubmissionApi', () => ({ getPendingReviewCount: vi.fn() }));
vi.mock('../../services/catalogApi', () => ({ getCatalogCourses: vi.fn().mockResolvedValue([]) }));
vi.mock('../../services/adminApi', () => ({ getManagedUsers: vi.fn().mockResolvedValue([]) }));

function renderPage(user: AuthUser) {
  authStore.setSession('t', user);
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  render(<QueryClientProvider client={client}><MemoryRouter><DashboardPage /></MemoryRouter></QueryClientProvider>);
}

beforeEach(() => {
  vi.resetAllMocks();
  vi.mocked(organizationApi.getOrganization).mockResolvedValue({ faculties: [] });
  vi.mocked(courseApi.getAcademicYears).mockResolvedValue([{ id: 'y1', name: '2026-2027', isActive: true }]);
  vi.mocked(courseApi.getCourses).mockResolvedValue([]);
  vi.mocked(submissionApi.getPendingReviewCount).mockResolvedValue({ count: 3 });
});
afterEach(() => authStore.clear());

describe('DashboardPage inceleme bekleyen rapor', () => {
  it('M11_HeadSeesPendingCounterLinkingToSubmittedFilter', async () => {
    renderPage(head());

    const link = await screen.findByTestId('pending-review');
    expect(link).toHaveTextContent('İnceleme bekleyen rapor: 3');
    expect(link).toHaveAttribute('href', '/bolum-degerlendirmesi?durum=Submitted');
  });

  it('M11_InstructorDoesNotSeePendingCounterNorCallsApi', async () => {
    renderPage(instructor());

    await screen.findByText('Bu akademik yılda ders bulunmuyor');
    expect(screen.queryByTestId('pending-review')).not.toBeInTheDocument();
    expect(submissionApi.getPendingReviewCount).not.toHaveBeenCalled();
  });
});
