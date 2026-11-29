/* Veri Eşleştirme adımında tamamlanma başarı durumunu ve renk kodları açıklamasını sunar. */
import { Check } from 'lucide-react';

export function MatchingSuccess({ everyoneAttended }: { everyoneAttended: boolean }) {
  return (
    <div role="status" className="mt-6 grid justify-items-center gap-4 rounded-xl border border-emerald-100 bg-emerald-50/40 p-8 text-center">
      <span className="grid h-20 w-20 place-items-center rounded-full bg-emerald-500 text-white shadow-lg"><Check size={36} /></span>
      {everyoneAttended ? (
        <p className="max-w-md text-sm text-slate-600">
          Optik verilerinize göre sınava <strong className="text-emerald-600">herkes katılmış</strong> ve bilgilerini <strong className="text-emerald-600">doğru girmiş</strong>.
        </p>
      ) : (
        <p className="max-w-md text-sm text-slate-600">Tüm kayıtlar eşleştirildi veya sınava girmedi olarak işaretlendi.</p>
      )}
      <span className="rounded-full border border-emerald-200 bg-emerald-50 px-4 py-1.5 text-sm font-semibold text-emerald-700">Eşleştirme adımı tamamlandı</span>
    </div>
  );
}

const legendItems = [
  { label: 'Eşleşti', className: 'border-emerald-200 bg-emerald-50 text-emerald-700', description: 'Öğrenci ile optik kaydı eşleşti.' },
  { label: 'Çakışma', className: 'border-red-200 bg-red-50 text-red-700', description: 'Birden fazla kayıt çakışıyor; elle çözülmelidir.' },
  { label: 'Bekliyor', className: 'border-slate-200 text-slate-500', description: 'Eşleşme bulunamadı; elle eşleştirin veya girmedi olarak işaretleyin.' },
  { label: 'Göz ardı edildi', className: 'border-slate-200 text-slate-500', description: 'Kayıt puanlamaya dahil edilmez.' },
];

export function ColorLegend() {
  return (
    <ul aria-label="Renk kodları" className="mt-4 grid gap-2 rounded-xl border border-slate-200 bg-white p-4 text-sm">
      {legendItems.map(item => (
        <li key={item.label} className="flex flex-wrap items-center gap-3">
          <span className={`rounded-full border px-2 py-1 text-xs ${item.className}`}>{item.label}</span>
          <span className="text-slate-600">{item.description}</span>
        </li>
      ))}
    </ul>
  );
}
