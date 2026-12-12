// Demo yığınını yalnız herkese açık API üzerinden, anonim verilerle doldurur.
import { readFile } from 'node:fs/promises';
import { crc32 } from 'node:zlib';

const API = process.env.SDS_API_URL ?? 'http://api:8080/api';
const DATA = process.env.SDS_DATA_DIR ?? '/data';
const ADMIN = required('SDS_DEMO_ADMIN_USERNAME');
const BOOTSTRAP_PASSWORD = required('SDS_DEMO_BOOTSTRAP_PASSWORD');
const PASSWORD = required('SDS_DEMO_PASSWORD');

const PRIMARY = '3301752';
const SECOND = '3301551';
const THIRD = '3301774';
const ASSISTANT_COURSE = '3301454';
const DEPARTMENT = 'Bilgisayar Mühendisliği';
const EXAM_COMMENTARY = 'Sınav genelinde orta düzeyde başarı gözlendi. Düşük başarılı sorular ilgili öğrenme çıktılarıyla ilişkilendirildi; bu konularda uygulama saatleri ve ek alıştırma setleri planlanmıştır. Seçenek dağılımları dikkatle incelenmiş, kök hatası bulunmamıştır.';
const TERM_COMMENTARY = 'Vize ve final sonuçları birlikte değerlendirildiğinde sınıfın başarı düzeyi dönem hedefleriyle uyumludur. Zayıf kalan öğrenme çıktıları için ders içi tekrar ve ek kaynak önerilmiştir.';
const DEAN_USERNAME = 'dekan@sds.local';
const HEAD_USERNAME = 'bolum.baskani@sds.local';
const QUESTION_COUNT = 25;
const KEY = Array.from({ length: QUESTION_COUNT }, (_, index) => 'ABCDE'[(index * 3 + 1) % 5]);

function required(name) {
  const value = process.env[name];
  if (!value) throw new Error(`${name} tanımlı değil.`);
  return value;
}

async function call(token, method, path, body) {
  const headers = {};
  if (token) headers.Authorization = `Bearer ${token}`;
  const isForm = body instanceof FormData;
  if (body && !isForm) headers['Content-Type'] = 'application/json';
  const response = await fetch(`${API}${path}`, {
    method,
    headers,
    body: body && !isForm ? JSON.stringify(body) : body,
  });
  const payload = await response.json().catch(() => null);
  if (!response.ok) {
    const details = [payload?.message, ...(payload?.errors ?? [])].filter(Boolean).join(' | ');
    throw new Error(`${method} ${path} -> ${response.status} ${details}`);
  }
  return payload?.data;
}

async function tryLogin(username, password) {
  try {
    return await call(null, 'POST', '/auth/login', { username, password });
  } catch {
    return null;
  }
}

async function signIn(username, initialPassword) {
  const ready = await tryLogin(username, PASSWORD);
  if (ready && !ready.mustChangePassword) return ready.accessToken;
  const first = await call(null, 'POST', '/auth/login', { username, password: initialPassword });
  await call(first.accessToken, 'POST', '/auth/change-password', {
    currentPassword: initialPassword,
    newPassword: PASSWORD,
  });
  return (await call(null, 'POST', '/auth/login', { username, password: PASSWORD })).accessToken;
}

function fileForm(field, name, content, form = new FormData()) {
  form.append(field, new Blob([content]), name);
  return form;
}

function random(seed) {
  let state = seed;
  return () => {
    state = (state * 48271) % 2147483647;
    return state / 2147483647;
  };
}

function opticalText(studentNumbers, seed, skill) {
  const next = random(seed);
  const lines = studentNumbers.slice(0, -2).map((number, index) => {
    const ability = Math.min(0.97, Math.max(0.15, skill + (next() - 0.5) * 0.6));
    const answers = KEY.map((correct, question) => {
      if (next() < ability - (question % 7) * 0.04) return correct;
      if (next() < 0.12) return ' ';
      return 'ABCDE'[('ABCDE'.indexOf(correct) + 1 + Math.floor(next() * 4)) % 5];
    });
    return `${number}${index % 2 === 0 ? 'A' : 'B'}${answers.join('')}`;
  });
  return `${lines.join('\n')}\n`;
}

function zip(entries) {
  const locals = [];
  const centrals = [];
  let offset = 0;
  for (const [name, text] of entries) {
    const fileName = Buffer.from(name);
    const content = Buffer.from(text);
    const checksum = crc32(content);
    const local = Buffer.alloc(30);
    local.writeUInt32LE(0x04034b50, 0);
    local.writeUInt16LE(20, 4);
    local.writeUInt32LE(checksum, 14);
    local.writeUInt32LE(content.length, 18);
    local.writeUInt32LE(content.length, 22);
    local.writeUInt16LE(fileName.length, 26);
    const central = Buffer.alloc(46);
    central.writeUInt32LE(0x02014b50, 0);
    central.writeUInt16LE(20, 4);
    central.writeUInt16LE(20, 6);
    central.writeUInt32LE(checksum, 16);
    central.writeUInt32LE(content.length, 20);
    central.writeUInt32LE(content.length, 24);
    central.writeUInt16LE(fileName.length, 28);
    central.writeUInt32LE(offset, 42);
    locals.push(local, fileName, content);
    centrals.push(central, fileName);
    offset += local.length + fileName.length + content.length;
  }
  const directory = Buffer.concat(centrals);
  const end = Buffer.alloc(22);
  end.writeUInt32LE(0x06054b50, 0);
  end.writeUInt16LE(entries.length, 8);
  end.writeUInt16LE(entries.length, 10);
  end.writeUInt32LE(directory.length, 12);
  end.writeUInt32LE(offset, 16);
  return Buffer.concat([...locals, directory, end]);
}

function questionPaper(courseName, outcomes) {
  const lines = [];
  for (let number = 1; number <= QUESTION_COUNT; number++) {
    const topic = outcomes[(number - 1) % outcomes.length].description.replace(/[<>&]/g, ' ');
    lines.push(`${number}. Örnek soru ${number} (${courseName}): "${topic.slice(0, 90)}" ile ilgili doğru ifade hangisidir?`);
    for (const label of 'ABCDE') lines.push(`${label}) ${label} seçeneği ${number}`);
    lines.push(`Cevap: ${KEY[number - 1]}`);
  }
  const body = lines
    .map(line => `<w:p><w:r><w:t xml:space="preserve">${line.replace(/&/g, '&amp;')}</w:t></w:r></w:p>`)
    .join('');
  return zip([
    ['[Content_Types].xml', '<?xml version="1.0" encoding="UTF-8"?><Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/word/document.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml"/></Types>'],
    ['_rels/.rels', '<?xml version="1.0" encoding="UTF-8"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="word/document.xml"/></Relationships>'],
    ['word/document.xml', `<?xml version="1.0" encoding="UTF-8"?><w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main"><w:body>${body}</w:body></w:document>`],
  ]);
}

async function addQuestionPaper(token, examId, courseName, outcomes) {
  const preview = await call(token, 'POST', `/exams/${examId}/question-papers`,
    fileForm('file', 'ornek-soru-kagidi.docx', questionPaper(courseName, outcomes)));
  const questions = preview.result.questions.map(question => ({
    number: question.number,
    text: question.text,
    options: question.options,
    answer: question.answer,
    points: 4,
  }));
  await call(token, 'POST', `/exams/${examId}/question-papers/${preview.paper.id}/approval`, { questions });
}

async function buildExam(token, course, examType, context, seed, skill) {
  const exam = await call(token, 'POST', `/courses/${course.id}/exams`, {
    examType,
    evaluationType: 'MultipleChoice',
    opticalTemplateId: context.templateId,
  });
  const form = fileForm('opticalFile', `demo-${examType}.txt`, opticalText(context.studentNumbers, seed, skill));
  for (const list of context.classLists) fileForm('classListFiles', list.name, list.content, form);
  await call(token, 'POST', `/exams/${exam.id}/files`, form);

  const booklet = code => ({
    bookletCode: code,
    questions: KEY.map((answer, index) => ({
      examQuestionNumber: index + 1,
      displayQuestionNumber: index + 1,
      acceptedAnswers: [answer],
    })),
  });
  await call(token, 'PUT', `/exams/${exam.id}/answer-key`, {
    maximumScore: 100,
    questionCount: QUESTION_COUNT,
    questions: KEY.map((_, index) => ({ canonicalQuestionNumber: index + 1, points: 4 })),
    booklets: [booklet('A'), booklet('B')],
  });

  let matching = await call(token, 'POST', `/exams/${exam.id}/matching/run`);
  for (const suggestion of matching.suggestions.filter(item => item.kind === 'Absent')) {
    matching = await call(token, 'PUT', `/exams/${exam.id}/matching/absent`, {
      importedStudentId: suggestion.importedStudentId,
    });
  }
  await call(token, 'POST', `/exams/${exam.id}/matching/confirm`);
  await call(token, 'POST', `/exams/${exam.id}/grades/calculate`);

  const page = await call(token, 'GET', `/exams/${exam.id}/learning-outcomes`);
  await addQuestionPaper(token, exam.id, course.name, page.outcomes);
  const mappings = page.outcomes.map((outcome, index) => ({
    learningOutcomeId: outcome.id,
    questionNumbers: KEY.map((_, question) => question + 1)
      .filter(number => (number - 1) % page.outcomes.length === index),
    shares: [],
  }));
  await call(token, 'POST', `/exams/${exam.id}/complete`, {
    bookletMappings: {
      mappings: [{
        referenceBookletCode: 'A',
        bookletCode: 'B',
        items: KEY.map((_, index) => ({ referenceQuestionNumber: index + 1, bookletQuestionNumber: index + 1 })),
      }],
    },
    learningOutcomeMappings: { mappings },
  });
  console.log(`  ${course.code} ${examType} tamamlandı`);
  return exam.id;
}

async function createAccount(token, account) {
  const created = await call(token, 'POST', '/system/users', account);
  const username = created.user.username;
  return { id: created.user.id, token: await signIn(username, created.temporaryPassword), username };
}

async function main() {
  const system = await signIn(ADMIN, BOOTSTRAP_PASSWORD);
  const systemOrganization = await call(system, 'GET', '/system/organization');
  const faculty = systemOrganization.faculties[0];
  if (faculty.departments.some(item => item.name === DEPARTMENT)) {
    console.log('Demo verisi zaten var; atlandı.');
    return;
  }

  const dean = await createAccount(system, {
    firstName: 'Nuri',
    lastName: 'Karaaslan',
    username: DEAN_USERNAME,
    personnelNumber: '900001',
    role: 'Dean',
    facultyId: faculty.id,
  });
  const admin = dean.token;
  const department = await call(admin, 'POST', `/organization/faculties/${faculty.id}/departments`, { name: DEPARTMENT });
  const head = await createAccount(system, {
    firstName: 'Sevgi',
    lastName: 'Altınbaş',
    username: HEAD_USERNAME,
    personnelNumber: '900002',
    role: 'DepartmentHead',
    departmentId: department.id,
  });

  const catalogFile = await readFile(`${DATA}/bologna/bologna-demo-anonim.json`);
  const catalog = JSON.parse(catalogFile.toString('utf8'));
  const coordinatorOf = code => catalog.courses.find(course => course.code === code).coordinatorUsername;

  const preview = await call(head.token, 'POST', `/bologna/departments/${department.id}/preview/file`,
    fileForm('file', 'bologna.json', catalogFile));
  await call(head.token, 'POST', `/bologna/departments/${department.id}/apply`, {
    previewId: preview.previewId,
    courseCodes: preview.courses.map(course => course.code),
  });
  console.log(`Bologna: ${preview.courses.length} ders aktarıldı`);

  const usernames = [...new Set([PRIMARY, SECOND, THIRD, ASSISTANT_COURSE].map(coordinatorOf))];
  const accounts = await call(head.token, 'POST', `/catalog/departments/${department.id}/coordinators/accounts`, { usernames });
  const tokens = {};
  const userIds = {};
  for (const account of accounts.created) {
    tokens[account.username] = await signIn(account.username, account.temporaryPassword);
    userIds[account.username] = account.userId;
  }

  const years = {};
  const terms = {};
  for (const [name, isActive] of [['2025-2026', false], ['2026-2027', true]]) {
    years[name] = await call(admin, 'POST', '/organization/academic-years', { name, isActive });
    terms[name] = await call(admin, 'POST', '/organization/terms', { academicYearId: years[name].id, season: 'Fall' });
  }
  await call(admin, 'PUT', '/admin/grading-policy', {
    aaMinimum: 88, baMinimum: 80, bbMinimum: 73, cbMinimum: 66, ccMinimum: 60, dcMinimum: 50,
    midtermWeight: 40, finalWeight: 60, makeUpWeight: 60,
    makeUpPolicy: 'ReplacesFinal',
    facultyId: faculty.id,
    effectiveTermId: terms['2025-2026'].id,
    reason: 'Demo başlangıç kuralı',
  });

  const template = await call(admin, 'POST', '/optical-templates', {
    name: 'Demo optik formu (25 soru)',
    studentNumberStart: 0, studentNumberLength: 9,
    bookletTypeStart: 9, bookletTypeLength: 1,
    answersStart: 10, answersLength: QUESTION_COUNT,
    encodingMode: 'Utf8',
    facultyId: faculty.id,
  });

  const optical = await readFile(`${DATA}/synthetic-exam-25/Optik_Sinav_25.txt`, 'utf8');
  const context = {
    templateId: template.id,
    studentNumbers: optical.split(/\r?\n/).filter(line => /^\d{9}[AB]/.test(line)).map(line => line.slice(0, 9)),
    classLists: await Promise.all(['Ogrenci_Listesi_1.xlsx', 'Ogrenci_Listesi_2.xlsx'].map(async name => ({
      name,
      content: await readFile(`${DATA}/synthetic-exam-25/${name}`),
    }))),
  };

  const catalogCourses = await call(head.token, 'GET', `/catalog/departments/${department.id}/courses`);
  async function openCourse(code, termName) {
    const entry = catalogCourses.find(item => item.code === code);
    const course = await call(head.token, 'POST', '/courses', {
      catalogCourseId: entry.id,
      termId: terms[termName].id,
      responsibleUserId: userIds[coordinatorOf(code)],
    });
    return { course, token: tokens[coordinatorOf(code)] };
  }

  async function fillCourse(code, termName, examTypes, seed, skill) {
    const { course, token } = await openCourse(code, termName);
    const examIds = [];
    for (const [index, examType] of examTypes.entries()) {
      examIds.push(await buildExam(token, course, examType, context, seed + index * 101, skill + index * 0.05));
    }
    await call(token, 'PUT', `/courses/${course.id}/evaluation`, {
      evaluation: `${termName} güz döneminde sınavlar tamamlandı; öğrenme çıktısı başarıları raporlardan izlendi.`,
      measures: 'Başarısı düşük çıktılar için uygulama saatleri ve ek alıştırmalar planlandı.',
    });
    return { course, token, examIds };
  }

  async function approveCommentary({ course, token, examIds }, termName) {
    for (const examId of examIds) {
      await call(token, 'PUT', `/exams/${examId}/commentary`, { text: EXAM_COMMENTARY });
    }
    await call(token, 'PUT', `/courses/${course.id}/term-commentary`, { text: `${termName} dönemi: ${TERM_COMMENTARY}` });
  }

  await fillCourse(PRIMARY, '2025-2026', ['Midterm', 'Final'], 1103, 0.5);
  await call(admin, 'PUT', `/organization/terms/${terms['2025-2026'].id}/status`, { status: 'Closed', confirmIncomplete: true });
  await call(admin, 'PUT', `/organization/terms/${terms['2025-2026'].id}/status`, { status: 'Archived', confirmIncomplete: true });
  console.log('2025-2026 güz arşivlendi');

  const primary = await fillCourse(PRIMARY, '2026-2027', ['Midterm', 'Final'], 2207, 0.62);
  const second = await fillCourse(SECOND, '2026-2027', ['Midterm', 'Final'], 3301, 0.57);
  await fillCourse(THIRD, '2026-2027', ['Midterm'], 4409, 0.6);

  await approveCommentary(primary, '2026-2027');
  await approveCommentary(second, '2026-2027');
  await call(primary.token, 'POST', `/courses/${primary.course.id}/assistants`, { userId: userIds[coordinatorOf(ASSISTANT_COURSE)] });
  await call(primary.token, 'POST', `/courses/${primary.course.id}/report-submission/submit`);
  console.log('Rapor durumları: ilk ders Gönderildi, diğerleri Taslak');
  console.log('Demo verisi hazır.');
}

main().catch(error => {
  console.error(error.message);
  process.exit(1);
});
