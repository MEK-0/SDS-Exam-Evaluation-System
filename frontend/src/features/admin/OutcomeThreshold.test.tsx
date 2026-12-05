/* Notlandırma sekmesinde öğrenme çıktısı başarı eşiğinin doğrulanıp gönderilmesini sınar. */
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import * as adminApi from '../../services/adminApi';
import * as organizationApi from '../../services/organizationApi';
import type { GradingPolicy } from '../../types/api';
import { actionLabel } from './auditLabels';
import { GradingPanel } from './GradingPanel';

vi.mock('../../services/adminApi', () => ({ getGradingPolicy: vi.fn(), getGradingPolicyVersions: vi.fn(), updateGradingPolicy: vi.fn() }));
vi.mock('../../services/organizationApi', () => ({ getOrganization: vi.fn() }));

const policy: GradingPolicy = {
  id: 'p1', aaMinimum: 88, baMinimum: 80, bbMinimum: 73, cbMinimum: 66, ccMinimum: 60, dcMinimum: 50,
  midtermWeight: 40, finalWeight: 60, makeUpWeight: 60, updatedAt: '2026-01-01T00:00:00Z', facultyId: 'f1', facultyName: 'Fakülte',
  versionNo: 1, effectiveTermId: null, effectiveTermName: '', makeUpPolicy: 'ReplacesFinal', reason: '', createdByName: '', outcomeSuccessThreshold: 60,
};

const LABEL = 'Öğrenme çıktısı başarı eşiği (%)';

function renderPanel() {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  render(
    <QueryClientProvider client={client}>
      <GradingPanel />
    </QueryClientProvider>,
  );
}

beforeEach(() => {
  vi.resetAllMocks();
  vi.mocked(adminApi.getGradingPolicy).mockResolvedValue(policy);
  vi.mocked(adminApi.getGradingPolicyVersions).mockResolvedValue([]);
  vi.mocked(adminApi.updateGradingPolicy).mockResolvedValue(policy);
  vi.mocked(organizationApi.getOrganization).mockResolvedValue({ faculties: [] });
});

describe('Çıktı başarı eşiği', () => {
  it('Y5_15_ThresholdIsShownAndSent', async () => {
    const user = userEvent.setup();
    renderPanel();
    const input = await screen.findByLabelText(LABEL);
    expect(input).toHaveValue(60);
    await user.clear(input);
    await user.type(input, '70');
    await user.type(screen.getByLabelText('Gerekçe'), 'Kurul kararı');
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));
    await waitFor(() => expect(adminApi.updateGradingPolicy).toHaveBeenCalledTimes(1));
    expect(vi.mocked(adminApi.updateGradingPolicy).mock.calls[0][0].outcomeSuccessThreshold).toBe(70);
  });

  it('Y5_15_ThresholdOutOfRangeDisablesSave', async () => {
    const user = userEvent.setup();
    renderPanel();
    const input = await screen.findByLabelText(LABEL);
    await user.clear(input);
    await user.type(input, '101');
    expect(screen.getByRole('alert')).toHaveTextContent('0–100 arasında');
    expect(screen.getByRole('button', { name: 'Kaydet' })).toBeDisabled();
  });

  it('Y5_33_ReportInfoAuditActionHasTurkishLabel', () => {
    expect(actionLabel('ExamReportInfoSaved')).toBe('Sınav rapor bilgileri kaydedildi');
  });
});
