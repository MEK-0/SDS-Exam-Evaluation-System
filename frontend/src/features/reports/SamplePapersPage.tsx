// Tamamlanmış sınavın en yüksek, ortanca ve en düşük notlu örnek kâğıtlarını gösterir.
import { useNavigate, useParams } from 'react-router-dom';
import { Button } from '../../components/ui/Button';
import { Card } from '../../components/ui/Card';
import { EmptyState, LoadingState } from '../../components/ui/State';
import { useExam } from '../../hooks/useExams';
import { useSamplePapers } from '../../hooks/useReports';
import type { SamplePaper } from '../../types/api';
import { formatDate, formatNumber } from '../analysis/formatNumber';
import { ReportDownloads } from '../analysis/ReportDownloads';
import { ReportErrorCard, ReportHeading, ReportTable } from './ReportParts';

export function SamplePapersPage() {
  const { courseId = '', examId = '', examType = '' } = useParams();
  const navigate = useNavigate();
  const samples = useSamplePapers(examId);
  const exam = useExam(examId);
  const hasOpticalSection = exam.data !== undefined && exam.data.evaluationType !== 'OpenEnded';

  if (samples.isLoading) return <LoadingState label="Örnek kâğıtlar yükleniyor..." />;
  if (samples.isError || !samples.data) {
    return <ReportErrorCard message={samples.error?.message ?? 'Örnek kâğıtlar alınamadı.'} onRetry={() => samples.refetch()} />;
  }
  const data = samples.data;

  return (
    <div className="grid min-w-0 grid-cols-1 gap-6">
      <ReportHeading
        title="Örnek Kâğıtlar"
        subtitle={`${data.courseCode} — ${data.courseName} · ${data.examTypeName} · ${formatDate(data.examDate, 'Tarih girilmemiş')}`}
        actions={<ReportDownloads target="samplePapers" id={examId} anonymousDefault opticalTarget={hasOpticalSection ? 'samplePapersOptical' : undefined} />}
      />
      {data.message && data.papers.length > 0 && (
        <p role="note" className="rounded-lg border border-amber-200 bg-amber-50 p-4 text-sm text-amber-800">{data.message}</p>
      )}
      {data.papers.length === 0 ? (
        <Card className="p-6">
          <EmptyState title="Örnek kâğıt yok" description={data.message ?? 'Notlandırılmış öğrenci bulunmuyor.'} />
        </Card>
      ) : (
        data.papers.map(paper => <PaperCard key={paper.level} paper={paper} />)
      )}
      <div className="flex justify-start">
        <Button variant="ghost" onClick={() => navigate(`/course/${courseId}/exam/${examType}/analysis/${examId}`)}>Geri</Button>
      </div>
    </div>
  );
}

function PaperCard({ paper }: { paper: SamplePaper }) {
  return (
    <Card className="min-w-0 p-5">
      <h2 className="text-base font-bold text-ink">{paper.level}</h2>
      <p className="mt-1 text-sm text-slate-600">
        {paper.studentNumber} — {paper.studentName} · Kitapçık {paper.bookletCode ?? '—'} · Nihai not <strong>{formatNumber(paper.score)}</strong>
      </p>
      {paper.answers.length > 0 && (
        <ReportTable
          label={`${paper.level} cevapları`}
          columns={['Soru', 'Öğrenci Cevabı', 'Doğru Cevap', 'Puan', 'Azami Puan', 'Açıklama']}
          rows={paper.answers.map(answer => ({
            key: String(answer.questionNumber),
            cells: [
              formatNumber(answer.questionNumber),
              answer.studentAnswer || '—',
              answer.correctAnswer || '—',
              formatNumber(answer.points),
              formatNumber(answer.maximumPoints),
              answer.note ?? '',
            ],
          }))}
        />
      )}
    </Card>
  );
}
