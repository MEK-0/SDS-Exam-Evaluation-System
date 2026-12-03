// Bologna kaynağını (canlı getirme veya dosya) seçtirir, fark önizlemesini alır ve onayla uygulatır.
import { Download, RefreshCw, Upload } from 'lucide-react';
import { useRef, useState, type ChangeEvent } from 'react';
import { Button } from '../../components/ui/Button';
import { Card } from '../../components/ui/Card';
import { LoadingState } from '../../components/ui/State';
import { useApplyBologna, useBolognaPreview, useBolognaTemplate } from '../../hooks/useBologna';
import type { ApplyBolognaResult } from '../../types/api';
import { ErrorBox, SuccessBox } from './Messages';
import { PreviewPanel } from './PreviewPanel';

export function ImportCard({ departmentId }: { departmentId: string }) {
  const preview = useBolognaPreview(departmentId);
  const apply = useApplyBologna(departmentId);
  const template = useBolognaTemplate();
  const fileInput = useRef<HTMLInputElement>(null);
  const [result, setResult] = useState<ApplyBolognaResult | null>(null);

  const requestPreview = (file: File | null) => {
    setResult(null);
    apply.reset();
    preview.mutate(file);
  };

  const chooseFile = (event: ChangeEvent<HTMLInputElement>) => {
    const file = event.target.files?.[0];
    event.target.value = '';
    if (file) requestPreview(file);
  };

  const downloadTemplate = () => template.mutate(undefined, { onSuccess: saveTemplate });

  const applySelection = (courseCodes: string[], close: () => void) => {
    if (!preview.data) return;
    apply.mutate({ previewId: preview.data.previewId, courseCodes }, {
      onSuccess: data => {
        setResult(data);
        close();
        preview.reset();
      },
    });
  };

  return (
    <Card className="grid gap-4 p-5 sm:p-6">
      <div>
        <h2 className="text-lg font-semibold text-ink">1. Bologna verisini içe aktar</h2>
        <p className="mt-1 text-sm text-slate-500">Önce farklar gösterilir; siz onaylamadan katalog değişmez.</p>
      </div>
      <div className="flex flex-col gap-3 sm:flex-row sm:flex-wrap">
        <Button onClick={() => requestPreview(null)} disabled={preview.isPending}>
          <RefreshCw size={16} />Bologna&apos;dan Getir
        </Button>
        <Button variant="secondary" onClick={() => fileInput.current?.click()} disabled={preview.isPending}>
          <Upload size={16} />Dosya Yükle (.json, .xlsx)
        </Button>
        <input ref={fileInput} type="file" accept=".json,.xlsx" className="hidden" aria-label="Bologna dosyası" onChange={chooseFile} />
        <Button variant="ghost" onClick={downloadTemplate} disabled={template.isPending}>
          <Download size={16} />Excel Şablonunu İndir
        </Button>
      </div>
      {template.isError && <ErrorBox error={template.error} />}
      {preview.isPending && (
        <LoadingState
          label={preview.variables
            ? 'Dosya okunuyor...'
            : "Bologna'dan getiriliyor. Bu işlem 2 dakikadan uzun sürebilir; lütfen sayfadan ayrılmayın."}
        />
      )}
      {preview.isError && <ErrorBox error={preview.error} />}
      {result && (
        <SuccessBox>
          Uygulandı: {result.newCourses} yeni ders, {result.updatedCourses} güncellenen ders, {result.deactivatedCourses} pasife alınan ders,
          {' '}{result.newOutcomeVersions} yeni öğrenme çıktısı sürümü.
        </SuccessBox>
      )}
      {preview.data && (
        <PreviewPanel
          key={preview.data.previewId}
          preview={preview.data}
          applying={apply.isPending}
          applyError={apply.error}
          onApply={applySelection}
          onCancelConfirm={() => apply.reset()}
        />
      )}
    </Card>
  );
}

function saveTemplate(blob: Blob) {
  const url = URL.createObjectURL(blob);
  const link = document.createElement('a');
  link.href = url;
  link.download = 'bologna-sablonu.xlsx';
  link.click();
  URL.revokeObjectURL(url);
}
