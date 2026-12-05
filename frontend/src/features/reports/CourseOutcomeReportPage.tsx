// Dersin her öğrenme çıktısının başarısını, eşik durumunu ve ölçen soruları gösterir.
import { useNavigate, useParams } from 'react-router-dom';
import { Button } from '../../components/ui/Button';
import { Card } from '../../components/ui/Card';
import { EmptyState, LoadingState } from '../../components/ui/State';
import { useOutcomeReport } from '../../hooks/useReports';
import type { CourseOutcomeLine } from '../../types/api';
import { formatNumber, formatPercent } from '../analysis/formatNumber';
import { ReportDownloads } from '../analysis/ReportDownloads';
import { ReportErrorCard, ReportHeading, ReportTable } from './ReportParts';

export function CourseOutcomeReportPage() {
  const { courseId = '' } = useParams();
  const navigate = useNavigate();
  const report = useOutcomeReport(courseId);

  if (report.isLoading) return <LoadingState label="Öğrenme çıktısı raporu yükleniyor..." />;
  if (report.isError || !report.data) {
    return <ReportErrorCard message={report.error?.message ?? 'Öğrenme çıktısı raporu alınamadı.'} onRetry={() => report.refetch()} />;
  }
  const data = report.data;

  return (
    <div className="grid min-w-0 grid-cols-1 gap-6">
      <ReportHeading
        title="Öğrenme Çıktısı Raporu"
        subtitle={`${data.courseCode} — ${data.courseName} · ${data.termName} · Başarı eşiği ${formatPercent(data.outcomeSuccessThreshold)}`}
        actions={<ReportDownloads target="outcomes" id={courseId} />}
      />
      {data.notice && <p role="note" className="rounded-lg border border-amber-200 bg-amber-50 p-4 text-sm text-amber-800">{data.notice}</p>}
      {data.outcomes.length === 0 ? (
        <Card className="p-6">
          <EmptyState title="Öğrenme çıktısı yok" description="Bu ders için tanımlı öğrenme çıktısı bulunmuyor." />
        </Card>
      ) : (
        data.outcomes.map(outcome => <OutcomeCard key={outcome.outcomeId} outcome={outcome} />)
      )}
      <div className="flex justify-start"><Button variant="ghost" onClick={() => navigate(`/course/${courseId}`)}>Geri</Button></div>
    </div>
  );
}

function OutcomeCard({ outcome }: { outcome: CourseOutcomeLine }) {
  return (
    <Card className="min-w-0 p-5">
      <h2 className="text-base font-bold text-ink">{outcome.code} <span className="text-sm font-normal text-slate-500">Sürüm {outcome.versionNo}</span></h2>
      <p className="mt-1 text-sm text-slate-600">{outcome.description}</p>
      <p className="mt-3 text-sm text-slate-700">
        Başarı <strong>{formatPercent(outcome.successRate)}</strong> · Alınan {formatNumber(outcome.earnedPoints)} / Dağıtılan {formatNumber(outcome.distributedPoints)} · <strong>{outcome.status}</strong>
      </p>
      {outcome.questions.length === 0 ? (
        <p className="mt-3 text-sm text-slate-500">Bu çıktıyı ölçen soru yok.</p>
      ) : (
        <ReportTable
          label={`${outcome.code} sürüm ${outcome.versionNo} ölçen sorular`}
          columns={['Sınav', 'Soru', 'Puan', 'Pay', 'Başarı']}
          rows={outcome.questions.map(question => ({
            key: `${question.examId}-${question.questionNumber}`,
            cells: [
              question.examTypeName,
              question.isExcluded ? `${question.questionNumber} (İptal)` : formatNumber(question.questionNumber),
              formatNumber(question.points),
              formatPercent(question.sharePercent),
              formatPercent(question.successRate),
            ],
          }))}
        />
      )}
    </Card>
  );
}
