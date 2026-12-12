// Bologna anlık görüntüsündeki gerçek öğretim elemanı adlarını ve kullanıcı adlarını kurgusal olanlarla değiştirip demo kopyası üretir.
import { readFile, writeFile } from 'node:fs/promises';
import { fileURLToPath } from 'node:url';

const ROOT = fileURLToPath(new URL('../..', import.meta.url));
const SOURCE = `${ROOT}test-data/bologna/bologna-bilgisayar-muhendisligi.json`;
const TARGET = `${ROOT}test-data/bologna/bologna-demo-anonim.json`;

const GIVEN = [
  'Kerem', 'Defne', 'Barış', 'Elif', 'Tolga', 'Naz', 'Cem', 'Derya', 'Onat', 'Selin',
  'Volkan', 'Aylin', 'Murat Can', 'Zeynep', 'Engin', 'Pelin', 'Koray', 'Ece', 'Alper', 'Burcu',
  'Emre', 'Gamze', 'Hakan', 'Ilgın', 'Levent',
];
const SURNAMES = [
  'Aksoy', 'Bulut', 'Demirtaş', 'Erdem', 'Fidan', 'Gürsoy', 'Harmancı', 'Işık', 'Karaca', 'Lale',
  'Meral', 'Nalbant', 'Oral', 'Polat', 'Rüzgar', 'Sezer', 'Tuna', 'Uzun', 'Vural', 'Yavuz',
  'Zorlu', 'Bozkurt', 'Cengiz', 'Dalgıç', 'Ekinci',
];
const ASCII = { ç: 'c', ğ: 'g', ı: 'i', ö: 'o', ş: 's', ü: 'u', İ: 'i' };

function slug(text) {
  return text
    .toLowerCase()
    .replace(/[çğıöşüİ]/g, letter => ASCII[letter] ?? letter)
    .replace(/[^a-z]+/g, '.')
    .replace(/^\.|\.$/g, '');
}

const catalog = JSON.parse(await readFile(SOURCE, 'utf8'));
if (catalog.instructors.length > GIVEN.length) throw new Error('Kurgusal ad listesi yetersiz.');

const usernameMap = new Map();
catalog.instructors.forEach((instructor, index) => {
  const username = `${slug(GIVEN[index])}.${slug(SURNAMES[index])}@sds.local`;
  usernameMap.set(instructor.username, username);
  instructor.username = username;
  instructor.fullName = `${GIVEN[index]} ${SURNAMES[index]}`;
});
for (const course of catalog.courses) {
  if (course.coordinatorUsername) course.coordinatorUsername = usernameMap.get(course.coordinatorUsername) ?? course.coordinatorUsername;
}

await writeFile(TARGET, JSON.stringify(catalog, null, 2));
console.log(`Anonim Bologna kopyası yazıldı: ${catalog.instructors.length} öğretim elemanı.`);
