/* Dönem raporundaki sabitlenmiş sonuç bilgisinin dönem durumuna göre gösterilmesini sınar. */
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen, waitFor } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { authStore } from '../../services/authStore';
import * as courseApi from '../../services/courseApi';
import * as organizationApi from '../../services/organizationApi';
import { dean, instructor } from '../../test/authUsers';
import type { Course, Organization, TermStatus } from '../../types/api';
import { FrozenTermNotice } from './FrozenTermNotice';

vi.mock('../../services/courseApi', () => ({ getCourse: vi.fn() }));
vi.mock('../../services/organizationApi', () => ({ getOrganization: vi.fn() }));

const course: Course = {
  id: 'c1',
  code: 'BLM101',
  name: 'Ders',
  academicYearId: 'y1',
  academicYear: '2026-2027',
  instructorCount: 1,
  examCount: 2,
  termEvaluationAvailable: true,
  departmentId: 'd1',
  department: 'Bölüm',
  termId: 'term1',
  term: 'Güz',
  termSeason: 'Fall',
  catalogCourseId: 'cc1',
  outcomeSetVersionId: null,
  canEdit: true,
  canManageStaff: true,
  canManageResponsibles: false, reportStatus: 'Draft', canSubmitReport: false, canWithdrawReport: false, reportRevisionNote: null, reportSubmittedAt: null, reportLocked: false,
};

function organization(status: TermStatus): Organization {
  return {
    faculties: [{
      id: 'f1',
      name: 'Fakülte',
      deans: [],
      departments: [],
      academicYears: [{ id: 'y1', name: '2026-2027', isActive: true, terms: [{ id: 'term1', academicYearId: 'y1', academicYear: '2026-2027', season: 'Fall', status }] }],
    }],
  };
}

function renderNotice(isFrozen: boolean) {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return render(
    <QueryClientProvider client={client}>
      <FrozenTermNotice courseId="c1" isFrozen={isFrozen} />
    </QueryClientProvider>,
  );
}

beforeEach(() => {
  vi.resetAllMocks();
  vi.mocked(courseApi.getCourse).mockResolvedValue(course);
  authStore.setSession('t', dean());
});

afterEach(() => authStore.clear());

describe('FrozenTermNotice', () => {
  it.each<[TermStatus, string]>([['Closed', 'kapalı'], ['Archived', 'arşivlenmiş']])('KK7_Y6_12_%sTermShowsFrozenResultNotice', async (status, label) => {
    vi.mocked(organizationApi.getOrganization).mockResolvedValue(organization(status));
    renderNotice(true);
    expect(await screen.findByText(`Sabitlenmiş sonuç: Bu dersin dönemi ${label}.`, { exact: false })).toBeInTheDocument();
    expect(screen.getByRole('status')).toHaveTextContent(`Sabitlenmiş sonuç: Bu dersin dönemi ${label}.`);
  });

  it('KK7_Y6_12_OpenTermShowsNoNotice', async () => {
    vi.mocked(organizationApi.getOrganization).mockResolvedValue(organization('Open'));
    renderNotice(false);
    await waitFor(() => expect(organizationApi.getOrganization).toHaveBeenCalled());
    expect(screen.queryByRole('status')).not.toBeInTheDocument();
  });

  it('KK7_Y6_12_NonManagerDoesNotQueryOrganization', async () => {
    authStore.setSession('t', instructor());
    renderNotice(false);
    await waitFor(() => expect(courseApi.getCourse).toHaveBeenCalled());
    expect(organizationApi.getOrganization).not.toHaveBeenCalled();
    expect(screen.queryByRole('status')).not.toBeInTheDocument();
  });

  it('KK7_Y6_12_CourseStaffSeesNoticeWhenReportIsFrozen', async () => {
    authStore.setSession('t', instructor());
    renderNotice(true);
    expect(await screen.findByRole('status')).toHaveTextContent('Sabitlenmiş sonuç: Bu dersin dönemi sona ermiş.');
    expect(organizationApi.getOrganization).not.toHaveBeenCalled();
  });

  it('KK7_Y6_12_ClosedTermWithoutFrozenRecordShowsNoNotice', async () => {
    vi.mocked(organizationApi.getOrganization).mockResolvedValue(organization('Closed'));
    renderNotice(false);
    await waitFor(() => expect(organizationApi.getOrganization).toHaveBeenCalled());
    expect(screen.queryByRole('status')).not.toBeInTheDocument();
  });
});

describe('FrozenTermNotice sabitleme açıklaması', () => {
  function renderWithText(isFrozen: boolean, freezeNotice: string) {
    const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
    render(
      <QueryClientProvider client={client}>
        <FrozenTermNotice courseId="c1" isFrozen={isFrozen} freezeNotice={freezeNotice} />
      </QueryClientProvider>,
    );
  }

  it.each([
    [true, 'Sonuçlar sabitlenmiştir (hesaplama yöntemi sürümü 1).'],
    [false, 'Sabitlenmemiş: Bu dersin sonuçları dönem kapanışında sabitlenmemiş.'],
  ])('K38_ShowsServerFreezeNoticeWhenFrozenIs%s', async (isFrozen, text) => {
    authStore.setSession('t', instructor());
    renderWithText(isFrozen, text);
    expect(await screen.findByRole('status')).toHaveTextContent(text);
  });
});
