/* Boş optik form penceresinin soru sayısı sınırını, istek parametrelerini ve indirmeyi doğrular. */
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import * as examApi from '../../services/examApi';
import * as opticalFormApi from '../../services/opticalFormApi';
import { BlankOpticalFormButton } from './BlankOpticalFormButton';
import { downloadBlob } from './downloadBlob';

vi.mock('../../services/examApi', () => ({ getAnswerKey: vi.fn() }));
vi.mock('../../services/opticalFormApi', async importOriginal => ({ ...(await importOriginal<typeof opticalFormApi>()), downloadOpticalForm: vi.fn() }));
vi.mock('./downloadBlob', () => ({ downloadBlob: vi.fn() }));

const getKey = vi.mocked(examApi.getAnswerKey);
const download = vi.mocked(opticalFormApi.downloadOpticalForm);

function renderButton() {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false }, mutations: { retry: false } } });
  return render(<QueryClientProvider client={client}><BlankOpticalFormButton examId="e1" /></QueryClientProvider>);
}

beforeEach(() => {
  vi.resetAllMocks();
  getKey.mockRejectedValue(new Error('Cevap anahtarı yok.'));
});

describe('BlankOpticalFormButton', () => {
  it('IP6_ButtonOpensDialogWithDefault25AndSendsRequestThenDownloads', async () => {
    const blob = new Blob(['pdf']);
    download.mockResolvedValue({ blob, fileName: 'bos-optik-form.pdf' });
    const user = userEvent.setup();
    renderButton();
    await user.click(screen.getByRole('button', { name: 'Boş Optik Form İndir' }));
    const input = screen.getByLabelText('Soru sayısı');
    expect(input).toHaveValue(25);
    await user.clear(input);
    await user.type(input, '40');
    await user.click(screen.getByLabelText('Kitapçık türü alanını göster'));
    await user.click(screen.getByRole('button', { name: 'PDF İndir' }));
    await waitFor(() => expect(download).toHaveBeenCalledWith({ examId: 'e1', questionCount: 40, booklet: true }));
    await waitFor(() => expect(vi.mocked(downloadBlob)).toHaveBeenCalledWith(blob, 'bos-optik-form.pdf'));
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
  });

  it('IP6_QuestionCountOutsideRangeBlocksDownload', async () => {
    const user = userEvent.setup();
    renderButton();
    await user.click(screen.getByRole('button', { name: 'Boş Optik Form İndir' }));
    const input = screen.getByLabelText('Soru sayısı');
    await user.clear(input);
    await user.type(input, '41');
    expect(screen.getByRole('alert')).toHaveTextContent('1 ile 40');
    expect(screen.getByRole('button', { name: 'PDF İndir' })).toBeDisabled();
    await user.clear(input);
    await user.type(input, '0');
    expect(screen.getByRole('button', { name: 'PDF İndir' })).toBeDisabled();
    expect(download).not.toHaveBeenCalled();
  });

  it('IP6_QuestionCountDefaultsFromAnswerKeyAndServerErrorIsShown', async () => {
    getKey.mockResolvedValue({ questionCount: 30 } as Awaited<ReturnType<typeof examApi.getAnswerKey>>);
    download.mockRejectedValue(new Error('Sınav bulunamadı veya erişim yetkiniz yok.'));
    const user = userEvent.setup();
    renderButton();
    await user.click(screen.getByRole('button', { name: 'Boş Optik Form İndir' }));
    await waitFor(() => expect(screen.getByLabelText('Soru sayısı')).toHaveValue(30));
    await user.click(screen.getByRole('button', { name: 'PDF İndir' }));
    expect(await screen.findByText('Sınav bulunamadı veya erişim yetkiniz yok.')).toBeInTheDocument();
    expect(screen.getByRole('dialog')).toBeInTheDocument();
  });
});
