/* Karşılama ve sayfa turlarının kimliklerini ve Türkçe adım metinlerini tanımlar; hedefler data-tour özniteliğiyle bağlanır. */
import { isDean, isDepartmentHead, isSystemAdmin } from '../../app/permissions';
import type { AuthUser } from '../../types/api';
import type { TourStep } from './tourRunner';

type RoleUser = Pick<AuthUser, 'roles' | 'managedDepartmentIds' | 'managedFacultyIds'>;

export type WelcomeTourId = 'welcome-instructor' | 'welcome-department-head' | 'welcome-dean' | 'welcome-sysadmin';

const roleBadge: TourStep = {
  target: ['role-badge', 'menu-toggle'],
  title: 'Rolünüz',
  description: 'Sağ üstteki rozet, sistemde hangi yetkiyle çalıştığınızı gösterir.',
};

const helpButton: TourStep = {
  target: 'help-button',
  title: 'Yardım her zaman yanınızda',
  description: 'Bu "?" düğmesinden sayfa turunu ya da karşılama turunu istediğiniz an yeniden başlatabilirsiniz.',
};

const auditSteps: TourStep[] = [
  {
    target: ['tab-denetim', 'nav-islem-kayitlari', 'nav-yonetim'],
    title: 'İşlem kayıtları',
    description: 'Not, sınav ve yetki işlemlerinin kim tarafından ne zaman yapıldığını buradan izleyebilirsiniz.',
  },
];

const instructorSteps: TourStep[] = [
  {
    target: ['course-card', 'nav-dashboard'],
    title: 'Derslerim',
    description: 'Sorumlu olduğunuz dersler burada listelenir. Bir ders kartına tıklayarak sınavlarınıza ulaşabilirsiniz.',
  },
  roleBadge,
  {
    target: ['nav-islem-kayitlari'],
    title: 'İşlem Kayıtlarım',
    description: 'Kendi işlemlerinizi ve atadığınız yardımcıların işlemlerini buradan izleyebilirsiniz.',
  },
  {
    target: ['nav-soru-bankasi'],
    title: 'Soru Bankası',
    description: 'Önceki dönemlerde kullanılan soruları arayabilir ve sınavlarınızda yararlanabilirsiniz.',
  },
  helpButton,
];

const departmentHeadSteps: TourStep[] = [
  roleBadge,
  {
    target: ['pending-review', 'nav-bolum-degerlendirmesi'],
    title: 'Bölüm Değerlendirmesi',
    description: 'Öğretim elemanlarının gönderdiği raporları buradan inceler, "İnceleme bekleyen rapor" sayacından bekleyenleri takip edersiniz.',
  },
  {
    target: ['new-course', 'nav-dashboard'],
    title: 'Yeni Ders Ekle',
    description: 'Ders Panosu\'ndaki "Yeni Ders Ekle" düğmesiyle bölümünüze yeni bir ders açabilirsiniz.',
  },
  {
    target: ['nav-yonetim'],
    title: 'Bologna İçe Aktarma',
    description: 'Yönetim Paneli\'ndeki Bologna İçe Aktarma ile ders ve öğrenme çıktısı bilgilerini dosyadan yükleyebilirsiniz.',
  },
  {
    target: ['nav-raporlar'],
    title: 'Raporlar',
    description: 'Bölümünüzün dönem ve ders raporlarına buradan ulaşırsınız.',
  },
  ...auditSteps,
  helpButton,
];

const deanSteps: TourStep[] = [
  roleBadge,
  {
    target: ['nav-yonetim'],
    title: 'Yönetim',
    description: 'Akademik dönemleri, bölüm başkanı atamalarını, not politikasını ve optik şablonları Yönetim Paneli\'nden yönetirsiniz.',
  },
  {
    target: ['nav-bolum-degerlendirmesi'],
    title: 'Bölüm Değerlendirmesi',
    description: 'Fakültenizdeki bölümlerin ders raporlarının durumunu buradan izleyebilirsiniz.',
  },
  {
    target: ['nav-raporlar'],
    title: 'Raporlar',
    description: 'Kurum genelindeki raporları görüntüleyebilir ve indirebilirsiniz.',
  },
  ...auditSteps,
  helpButton,
];

const sysadminSteps: TourStep[] = [
  {
    target: ['nav-sistem-kullanicilar', 'menu-toggle'],
    title: 'Kullanıcılar',
    description: 'Dekan ve bölüm başkanı hesaplarını buradan açar, gerektiğinde şifrelerini sıfırlarsınız.',
  },
  {
    target: ['nav-sistem-ayarlar'],
    title: 'Teknik Ayarlar',
    description: 'Yapay zekâ servisinin durumunu görür ve bağlantı testini buradan çalıştırırsınız.',
  },
  {
    target: ['nav-sistem-loglar'],
    title: 'Sistem Logları',
    description: 'Kullanıcı, rol ve ayar işlemlerinin kayıtlarını buradan izlersiniz.',
  },
  helpButton,
];

const WELCOME_STEPS: Record<WelcomeTourId, TourStep[]> = {
  'welcome-instructor': instructorSteps,
  'welcome-department-head': departmentHeadSteps,
  'welcome-dean': deanSteps,
  'welcome-sysadmin': sysadminSteps,
};

export function welcomeTourIdFor(user: RoleUser | null | undefined): WelcomeTourId | null {
  if (!user) return null;
  if (isSystemAdmin(user)) return 'welcome-sysadmin';
  if (isDean(user)) return 'welcome-dean';
  if (isDepartmentHead(user)) return 'welcome-department-head';
  return user.roles.includes('Instructor') ? 'welcome-instructor' : null;
}

export function welcomeStepsFor(id: WelcomeTourId): TourStep[] {
  return WELCOME_STEPS[id];
}

export const PAGE_TOURS = {
  course: 'page-course',
  upload: 'page-exam-wizard-upload',
  answerKey: 'page-exam-wizard-answer-key',
  matching: 'page-exam-wizard-matching',
  grades: 'page-exam-wizard-grades',
  outcomes: 'page-exam-wizard-outcomes',
  analysis: 'page-analysis',
  termAnalysis: 'page-term-analysis',
  departmentEvaluation: 'page-department-evaluation',
} as const;

export type PageTourId = (typeof PAGE_TOURS)[keyof typeof PAGE_TOURS];

export const PAGE_TOUR_STEPS: Record<PageTourId, TourStep[]> = {
  'page-course': [
    { target: 'report-status', title: 'Rapor durumu', description: 'Dersin bölüm başkanlığı raporunun durumu burada görünür. Hazır olduğunda "Bölüm Başkanlığına Gönder" ile raporu iletirsiniz.' },
    { target: 'exam-midterm', title: 'Vize', description: 'Vize sınavını oluşturabilir, düzenleyebilir ve tamamlanmışsa analizini açabilirsiniz.' },
    { target: 'exam-final', title: 'Final', description: 'Final sınavı için de aynı adımlar geçerlidir.' },
    { target: 'exam-makeup', title: 'Bütünleme', description: 'Bütünleme sınavı, dersin not politikasına göre finalin yerine geçer ya da yalnızca daha yüksekse sayılır.' },
    { target: 'other-components', title: 'Diğer bileşenler', description: 'Proje, ödev, uygulama ve kısa sınav gibi bileşenleri buradan yönetirsiniz.' },
    { target: 'assessment-plan', title: 'Değerlendirme planı', description: 'Vize ve final gruplarının ağırlıklarını (örneğin Vize %40, Final %60) burada belirlersiniz.' },
    { target: 'term-evaluation', title: 'Dönem değerlendirme', description: 'Gerekli sınavlar tamamlandığında dönem sonu başarı özetine buradan geçersiniz.' },
    { target: 'course-reports', title: 'Raporlar', description: 'Öğrenci, öğrenme çıktısı ve ders değerlendirme dosyası raporlarına buradan ulaşırsınız.' },
    { target: 'assistants', title: 'Yardımcılar', description: 'Derse yardımcı ekleyerek sınav işlemlerini onlarla paylaşabilirsiniz.' },
  ],
  'page-exam-wizard-upload': [
    { target: 'upload-optical', title: 'Optik dosya', description: 'Optik okuyucudan aldığınız TXT dosyasını buraya yükleyin.' },
    { target: 'upload-classlist', title: 'Sınıf listesi', description: 'OBİS\'ten indirdiğiniz sınıf listesini (XLSX) yükleyin; öğrenciler bununla eşleştirilir.' },
    { target: 'upload-template', title: 'Optik şablon', description: 'Sınavınızın optik formuna uygun şablonu seçin.' },
    { target: 'upload-blank-form', title: 'Boş optik form', description: 'Henüz formunuz yoksa boş optik formu buradan indirebilirsiniz.' },
    { target: 'question-paper', title: 'Sınav kâğıdı', description: 'Cevap anahtarını sınav kâğıdından doldurmak için kâğıdı PDF ya da Word olarak buraya ekleyebilirsiniz.' },
    { target: 'paper-rows', title: 'Kitapçık satırları', description: 'Her kitapçığın kâğıdı kendi satırında yüklenir; yüklenen sürümleri buradan inceler, indirir veya silersiniz.' },
    { target: 'paper-ai-parse', title: 'Yapay Zekâ ile Ayrıştır', description: 'Yapay zekâ soruları ve cevapları bir öneri olarak çıkarır; siz onaylamadan cevap anahtarına geçmez.' },
  ],
  'page-exam-wizard-answer-key': [
    { target: 'booklet-cards', title: 'Kitapçık kartları', description: 'Her kitapçık için doğru cevapları ve puanları bu kartlarda girersiniz.' },
    { target: 'fill-from-paper', title: 'Sınav kâğıdından doldur', description: 'Daha önce yüklediğiniz sınav kâğıdından cevap önerilerini tek tıkla getirebilirsiniz.' },
    { target: 'answer-key-approve', title: 'Kaydet ve onayla', description: 'Cevap anahtarını kaydedip doğruladığınızda İleri düğmesi açılır ve eşleştirme adımına geçersiniz.' },
  ],
  'page-exam-wizard-matching': [
    { target: 'matching-suggestions', title: 'Eşleştirme önerileri', description: 'Optik kayıtla sınıf listesi arasında eşleşmeyen öğrenciler için öneriler burada çıkar; onaylamadığınız hiçbir eşleştirme uygulanmaz.' },
  ],
  'page-exam-wizard-grades': [
    { target: 'grade-bonus', title: 'Bonus puan', description: 'Gerekirse tüm sınıfa bonus puan ekleyebilirsiniz.' },
    { target: 'grade-edit', title: 'Gerekçeli değişiklik', description: 'Bir öğrencinin notunu değiştirirken gerekçe yazmanız istenir; değişiklikler kayıt altına alınır.' },
  ],
  'page-exam-wizard-outcomes': [
    { target: 'outcome-ai-suggest', title: 'Yapay Zekâ ile Öner', description: 'Sorular için öğrenme çıktısı önerileri alabilirsiniz; öneriyi siz onaylamadıkça uygulanmaz.' },
    { target: 'booklet-mapping-suggestions', title: 'Kitapçık eşleme önerileri', description: 'Kitapçıklar arasındaki soru karşılıklarını öneriler üzerinden kontrol edebilirsiniz.' },
    { target: 'outcome-save', title: 'Kaydet ve tamamla', description: 'Eşlemeleri kaydedin ve sınavı tamamlayarak analizi oluşturun.' },
  ],
  'page-analysis': [
    { target: 'item-analysis', title: 'Madde analizi', description: 'Her sorunun zorluk ve ayırt edicilik değerlerini buradan inceleyin.' },
    { target: 'choice-distribution', title: 'Şık dağılımı', description: 'Şıkların seçilme oranlarını birleşik ya da kitapçık bazlı görebilirsiniz.' },
    { target: 'outcome-success', title: 'Öğrenme çıktısı başarısı', description: 'Her öğrenme çıktısına ulaşma düzeyi bu tabloda yer alır.' },
    { target: 'commentary', title: 'Değerlendirme ve iyileştirme önerileri', description: 'Yapay zekâ bir taslak hazırlar; siz düzenler ve onaylarsınız.' },
    { target: 'sample-papers', title: 'Örnek kâğıtlar', description: 'Örnek öğrenci kâğıtlarını rapora eklemek için buradan ulaşın.' },
    { target: 'report-downloads', title: 'PDF', description: 'Analiz raporunu PDF olarak indirebilirsiniz.' },
  ],
  'page-term-analysis': [
    { target: 'term-groups', title: 'Vize ve final grupları', description: 'Değerlendirme planındaki gruplar sütunlar halinde listelenir.' },
    { target: 'term-valid-exam', title: 'Geçerli sınav', description: 'Bir grupta birden fazla sınav varsa notu belirleyen sınavı burada görürsünüz.' },
    { target: 'term-letter-grades', title: 'Harf notları', description: 'Dönem sonu başarı puanları ve harf notu dağılımı bu bölümdedir.' },
    { target: 'commentary', title: 'Dönem değerlendirmesi', description: 'Yapay zekâ taslağını düzenleyip onaylayarak dönem değerlendirmesini tamamlayın.' },
    { target: 'report-downloads', title: 'PDF ve Word', description: 'Dönem raporunu PDF ya da Word olarak indirebilirsiniz.' },
    { target: 'report-status', title: 'Bölüm başkanlığına gönder', description: 'Raporlar hazır olduğunda buradan bölüm başkanlığına iletebilirsiniz.' },
  ],
  'page-department-evaluation': [
    { target: 'dept-status', title: 'Durum sütunu', description: 'Her dersin rapor durumu burada görünür; incelenmeyi bekleyenleri kolayca ayırt edebilirsiniz.' },
    { target: 'dept-review', title: 'Revizyon iste / kabul et', description: 'Gönderilen bir raporu inceleyip revizyon isteyebilir ya da kabul edebilirsiniz.' },
    { target: 'dept-downloads', title: 'PDF ve ZIP', description: 'Raporları tek tek PDF ya da toplu olarak ZIP olarak indirebilirsiniz.' },
  ],
};
