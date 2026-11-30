/**
 * MIMEDU.AZ — fayl saxlama, moderasiyada faylın açılması, hibrid təlim, poster və sertifikat loqosu.
 *
 * API işləyərkən (Development, seed data ilə):
 *   node scripts/files-and-trainings-test.mjs
 * PNG sertifikat nümunəsi MIMEDU_CERT_OUT ünvanına yazılır (verilibsə).
 */
import { writeFileSync } from 'node:fs';

const BASE = process.env.MIMEDU_API ?? 'http://localhost:5297/api/v1';
const ORIGIN = BASE.replace(/\/api\/v1$/, '');

let passed = 0;
let failed = 0;

function check(name, condition, detail = '') {
  if (condition) {
    passed++;
    console.log(`  PASS  ${name}`);
  } else {
    failed++;
    console.log(`  FAIL  ${name}${detail ? ` — ${detail}` : ''}`);
  }
}

async function call(method, path, { token, body, form } = {}) {
  const headers = {};
  if (token) headers.Authorization = `Bearer ${token}`;
  if (body) headers['Content-Type'] = 'application/json';
  const res = await fetch(`${BASE}${path}`, {
    method,
    headers,
    body: form ?? (body ? JSON.stringify(body) : undefined),
  });
  const text = await res.text();
  let parsed;
  try {
    parsed = text ? JSON.parse(text) : undefined;
  } catch {
    parsed = undefined;
  }
  return { status: res.status, body: parsed, text, headers: res.headers };
}

async function login(email, password) {
  return (await call('POST', '/auth/login', { body: { email, password } })).body?.accessToken;
}

// Minimal etibarlı PDF və 1x1 PNG.
const PDF = Buffer.from('%PDF-1.4\n1 0 obj<</Type/Catalog>>endobj\ntrailer<</Root 1 0 R>>\n%%EOF');
const PNG = Buffer.from(
  'iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==',
  'base64',
);

async function main() {
  const admin = await login('admin@mimedu.az', 'Admin123!');
  const teacher = await login('nigar@mimedu.az', 'Teacher123!');
  const student = await login('sevinc@mimedu.az', 'Student123!');
  check('girişlər', Boolean(admin && teacher && student));

  console.log('\nMaterial yükləmə və moderasiya');
  const form = new FormData();
  form.append('name', `Kimya testi ${Date.now()}`);
  form.append('subject', 'Kimya');
  form.append('grade', '8');
  form.append('type', 'Test');
  form.append('isPaid', 'false');
  form.append('price', '0');
  form.append('file', new Blob([PDF], { type: 'application/pdf' }), '8-ci sinif Kimya ə.pdf');
  const upload = await call('POST', '/resources', { token: teacher, form });
  check('müəllim PDF yüklədi — 201/200', upload.status === 201 || upload.status === 200, upload.text);
  const resource = upload.body;

  const pending = await call('GET', '/admin/resources/pending', { token: admin });
  check('material moderasiya növbəsində', pending.body?.some((r) => r.id === resource.id));

  const file = await fetch(`${BASE}/admin/resources/${resource.id}/file`, {
    headers: { Authorization: `Bearer ${admin}` },
  });
  const fileBytes = Buffer.from(await file.arrayBuffer());
  check('admin gözləyən materialın faylını açır — 200', file.status === 200, String(file.status));
  check('fayl PDF kimi, brauzerdə (inline)', file.headers.get('content-type') === 'application/pdf'
    && (file.headers.get('content-disposition') ?? '').startsWith('inline'), file.headers.get('content-disposition'));
  check('məzmun eynidir', fileBytes.equals(PDF));

  const asTeacher = await fetch(`${BASE}/admin/resources/${resource.id}/file`, {
    headers: { Authorization: `Bearer ${teacher}` },
  });
  check('müəllim admin fayl endpoint-inə girə bilmir — 403', asTeacher.status === 403);
  check('olmayan resurs — 404', (await call('GET', '/admin/resources/00000000-0000-0000-0000-000000000001/file', { token: admin })).status === 404);

  const approve = await call('POST', `/admin/resources/${resource.id}/approve`, { token: admin });
  check('təsdiqləndi', approve.status === 200);

  const download = await call('POST', `/resources/${resource.id}/download`, { token: student });
  check('başqa istifadəçi endirmə linki alır', download.status === 200 && download.body?.downloadUrl?.startsWith('/uploads/resources/'), download.text);
  check('saxlanan ad ASCII-dir (boşluq, ə yoxdur)', /^[\x21-\x7e]+$/.test(download.body?.downloadUrl ?? ''), download.body?.downloadUrl);

  const opened = await fetch(`${ORIGIN}${download.body.downloadUrl}`);
  check('fayl /uploads ünvanından açılır — 200 PDF', opened.status === 200
    && opened.headers.get('content-type') === 'application/pdf', `${opened.status} ${opened.headers.get('content-type')}`);
  check('köhnə/olmayan fayl — 404', (await fetch(`${ORIGIN}/uploads/resources/yoxdur.pdf`)).status === 404);
  check('qovluqdan kənara çıxmaq olmur', [400, 404].includes((await fetch(`${ORIGIN}/uploads/..%2Fappsettings.json`)).status));

  console.log('\nHibrid təlim və poster');
  const created = await call('POST', '/trainings', {
    token: admin,
    body: {
      name: 'Hibrid metodika təlimi', format: 'Hybrid', description: 'Əyani və onlayn',
      price: 30, durationHours: 6, metaLabel: '2 gün · 6 saat', seatLimit: null, syllabus: ['Giriş'],
    },
  });
  check('hibrid təlim yaradıldı', created.status === 201 && created.body?.format === 'Hybrid', created.text);
  check('poster yoxdur — null', created.body?.posterUrl === null);
  const trainingId = created.body.id;

  const posterForm = new FormData();
  posterForm.append('file', new Blob([PNG], { type: 'image/png' }), 'Təlim posteri.png');
  const poster = await call('POST', `/trainings/${trainingId}/poster`, { token: admin, form: posterForm });
  check('poster yükləndi', poster.status === 200 && poster.body?.posterUrl?.startsWith('/uploads/trainings/'), poster.text);

  const posterFile = await fetch(`${ORIGIN}${poster.body.posterUrl}`);
  check('poster açılır — image/png', posterFile.status === 200 && posterFile.headers.get('content-type') === 'image/png');

  const list = await call('GET', '/trainings');
  check('siyahıda poster ünvanı var', list.body?.find((t) => t.id === trainingId)?.posterUrl === poster.body.posterUrl);

  const badForm = new FormData();
  badForm.append('file', new Blob([PDF], { type: 'application/pdf' }), 'poster.pdf');
  check('PDF poster qəbul edilmir — 400', (await call('POST', `/trainings/${trainingId}/poster`, { token: admin, form: badForm })).status === 400);

  const teacherForm = new FormData();
  teacherForm.append('file', new Blob([PNG], { type: 'image/png' }), 'p.png');
  check('müəllim poster yükləyə bilmir — 403', (await call('POST', `/trainings/${trainingId}/poster`, { token: teacher, form: teacherForm })).status === 403);

  const removed = await call('DELETE', `/trainings/${trainingId}/poster`, { token: admin });
  check('poster silindi', removed.status === 200 && removed.body?.posterUrl === null);
  check('silinən poster faylı da yoxdur — 404', (await fetch(`${ORIGIN}${poster.body.posterUrl}`)).status === 404);

  check('təlim silindi', (await call('DELETE', `/trainings/${trainingId}`, { token: admin })).status === 204);

  console.log('\nSertifikat loqosu');
  const me = await call('GET', '/auth/me', { token: student });
  const certificate = await call('POST', '/certificates/issue', {
    token: admin,
    body: { userFullName: me.body?.fullName, trainingId: list.body.find((t) => t.id !== trainingId).id },
  });
  check('sertifikat verildi', certificate.status === 201 || certificate.status === 200, certificate.text);
  const png = await fetch(`${BASE}/certificates/${certificate.body.code}/download?format=png`);
  const pngBytes = Buffer.from(await png.arrayBuffer());
  check('sertifikat PNG — 200', png.status === 200 && pngBytes.subarray(1, 4).toString() === 'PNG', String(png.status));
  if (process.env.MIMEDU_CERT_OUT) writeFileSync(process.env.MIMEDU_CERT_OUT, pngBytes);

  console.log(`\n${passed} PASS, ${failed} FAIL`);
  process.exit(failed ? 1 : 0);
}

main().catch((error) => {
  console.error(error);
  process.exit(1);
});
