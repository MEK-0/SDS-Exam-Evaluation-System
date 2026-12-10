// Tamamlanmış sınav sorularını aranabilir, süzülebilir ve sayfalı olarak listeler.
import { Search } from 'lucide-react';
import { useState, type FormEvent } from 'react';
import { Button } from '../../components/ui/Button';
import { Card } from '../../components/ui/Card';
import { Input } from '../../components/ui/Input';
import { Select } from '../../components/ui/Select';
import { EmptyState, LoadingState } from '../../components/ui/State';
import { useQuestionBank } from '../../hooks/useQuestionBank';
import type { QuestionBankFilters } from '../../types/api';
import { QuestionBankCard } from './QuestionBankCard';

const INITIAL_FILTERS: QuestionBankFilters = { search: '', catalogCourseId: '', outcomeId: '', difficultyLevel: null, page: 1, pageSize: 20 };

export function QuestionBankPage() {
  const [filters, setFilters] = useState(INITIAL_FILTERS);
  const [searchText, setSearchText] = useState('');
  const query = useQuestionBank(filters);
  const data = query.data;
  const outcomes = (data?.outcomes ?? []).filter(item => !filters.catalogCourseId || item.catalogCourseId === filters.catalogCourseId);
  const courseCodes = new Map((data?.courses ?? []).map(item => [item.catalogCourseId, item.code]));
  const isFiltered = Boolean(filters.search || filters.catalogCourseId || filters.outcomeId || filters.difficultyLevel);
  const pageCount = data ? Math.max(1, Math.ceil(data.totalCount / data.pageSize)) : 1;

  const apply = (change: Partial<QuestionBankFilters>) => setFilters(current => ({ ...current, ...change, page: 1 }));
  const goTo = (page: number) => setFilters(current => ({ ...current, page }));
  const submit = (event: FormEvent) => {
    event.preventDefault();
    apply({ search: searchText.trim() });
  };
  const clear = () => {
    setSearchText('');
    setFilters(INITIAL_FILTERS);
  };

  return (
    <div className="grid min-w-0 grid-cols-1 gap-5">
      <div>
        <h1 className="text-[28px] font-semibold text-ink">Soru Bankası</h1>
        <p className="mt-1 text-sm text-slate-500">Tamamlanmış sınavların soruları, madde değerleri ve öğrenme çıktıları</p>
      </div>
      <Card className="p-5">
        <form onSubmit={submit} className="flex flex-col gap-3 sm:flex-row sm:items-end">
          <div className="flex-1">
            <Input label="Soru metninde ara" value={searchText} maxLength={200} onChange={event => setSearchText(event.target.value)} />
          </div>
          <Button type="submit"><Search size={16} /> Ara</Button>
          <Button type="button" variant="ghost" onClick={clear}>Temizle</Button>
        </form>
        <div className="mt-4 grid grid-cols-1 gap-3 sm:grid-cols-2 lg:grid-cols-3">
          <Select label="Ders" value={filters.catalogCourseId} onChange={event => apply({ catalogCourseId: event.target.value, outcomeId: '' })}>
            <option value="">Tüm dersler</option>
            {(data?.courses ?? []).map(item => <option key={item.catalogCourseId} value={item.catalogCourseId} title={`${item.code} — ${item.name}`}>{item.code} — {item.name}</option>)}
          </Select>
          <Select label="Öğrenme çıktısı" value={filters.outcomeId} onChange={event => apply({ outcomeId: event.target.value })}>
            <option value="">Tüm çıktılar</option>
            {outcomes.map(item => (
              <option key={item.outcomeId} value={item.outcomeId} title={`${courseCodes.get(item.catalogCourseId) ?? ''} ${item.code} (sürüm ${item.versionNo}) — ${item.description}`}>
                {`${courseCodes.get(item.catalogCourseId) ?? ''} ${item.code} (sürüm ${item.versionNo}) — ${item.description}`}
              </option>
            ))}
          </Select>
          <Select label="Güçlük derecesi" value={filters.difficultyLevel ?? ''} onChange={event => apply({ difficultyLevel: event.target.value ? Number(event.target.value) : null })}>
            <option value="">Tüm dereceler</option>
            {[1, 2, 3, 4, 5].map(level => <option key={level} value={level}>{level}</option>)}
          </Select>
        </div>
      </Card>
      {query.isLoading ? <LoadingState label="Sorular yükleniyor..." /> : query.isError || !data ? (
        <Card className="p-6">
          <p role="alert" className="text-sm text-red-700">{query.error?.message || 'Soru bankası alınamadı.'}</p>
          <div className="mt-4 flex flex-wrap gap-3">
            <Button onClick={() => query.refetch()}>Tekrar Dene</Button>
            <Button variant="secondary" onClick={clear}>Süzgeçleri Temizle</Button>
          </div>
        </Card>
      ) : data.items.length === 0 ? (
        <Card className="p-6">
          <EmptyState
            title="Soru bulunamadı"
            description={isFiltered ? 'Süzgeçlere uyan soru yok.' : 'Yetkili olduğunuz derslerde tamamlanmış sınav sorusu yok.'}
          />
        </Card>
      ) : (
        <>
          <p className="text-sm text-slate-500" aria-live="polite">
            {query.isPlaceholderData ? 'Sonuçlar güncelleniyor...' : `Toplam ${data.totalCount} soru`}
          </p>
          {data.items.map(item => <QuestionBankCard key={item.questionId} item={item} />)}
          <nav aria-label="Sayfalama" className="flex flex-wrap items-center justify-center gap-3">
            <Button variant="secondary" disabled={data.page <= 1 || query.isPlaceholderData} onClick={() => goTo(data.page - 1)}>Önceki</Button>
            <span className="text-sm text-slate-600">Sayfa {data.page} / {pageCount}</span>
            <Button variant="secondary" disabled={data.page >= pageCount || query.isPlaceholderData} onClick={() => goTo(data.page + 1)}>Sonraki</Button>
          </nav>
        </>
      )}
    </div>
  );
}
