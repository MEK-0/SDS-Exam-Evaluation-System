// Dersin öğrenci, öğrenme çıktısı ve değerlendirme dosyası ekranlarına bağlantı verir.
import { FileText, Target, UserRound } from 'lucide-react';
import { Link } from 'react-router-dom';

const LINKS = [
  { path: 'reports/student', label: 'Öğrenci Raporu', icon: UserRound },
  { path: 'reports/outcomes', label: 'Öğrenme Çıktısı Raporu', icon: Target },
  { path: 'course-file', label: 'Ders Değerlendirme Dosyası', icon: FileText },
];

export function CourseReportLinks({ courseId }: { courseId: string }) {
  return (
    <nav aria-label="Ders raporları" data-tour="course-reports" className="flex flex-wrap gap-2 print:hidden">
      {LINKS.map(({ path, label, icon: Icon }) => (
        <Link
          key={path}
          to={`/course/${courseId}/${path}`}
          className="inline-flex min-h-10 items-center gap-2 rounded-lg border border-slate-200 bg-white px-4 py-2 text-sm font-semibold text-slate-700 hover:border-brand-500 hover:text-brand-700"
        >
          <Icon size={16} /> {label}
        </Link>
      ))}
    </nav>
  );
}
