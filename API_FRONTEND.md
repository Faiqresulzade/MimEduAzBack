# MIMEDU.AZ — Frontend üçün API bələdçisi

Bu sənəd backend API-sinin frontend inteqrasiyası üçün lazım olan hər şeyi izah edir:
endpoint-lər, request/response formatları, auth axını və xəta idarəetməsi.

- **Base URL (dev):** `http://localhost:5297/api/v1`
- **Swagger UI:** `http://localhost:5297/swagger`
- **Format:** JSON (fayl yükləmə istisna — `multipart/form-data`)
- **Enum-lar** JSON-da **mətn** kimi gəlir (`"Approved"`, `"WorkSheet"`), rəqəm kimi yox.
- **Tarixlər** ISO 8601 UTC formatındadır (`"2026-03-14T12:00:00Z"`).
- **`null` sahələr** cavabda saxlanılır (məs. `seatLimit: null`) — `JSON.stringify` ilə silinmir.

> ⚠️ **Ödəniş demo rejimdədir.** Checkout heç bir kart məlumatı qəbul etmir.
> Kart forması tamamilə frontend-də qalır, backend-ə yalnız `{ customerName? }` göndərilir.

---

## 1. Autentifikasiya

### Token axını

1. `POST /auth/login` və ya `/auth/register` → `{ accessToken, refreshToken, accessTokenExpiresAt, user }`
2. Hər qorunan sorğuda header: `Authorization: Bearer <accessToken>`
3. Access token bitəndə (`401` alınanda) → `POST /auth/refresh` ilə yenisini al
4. Çıxışda → `POST /auth/logout` ilə refresh token-i ləğv et

**Saxlama tövsiyəsi:** `accessToken`-i yaddaşda (memory/state), `refreshToken`-i `httpOnly` cookie mümkün deyilsə `localStorage`-da saxlayın. Access token qısa ömürlüdür (dev: 60 dəq, prod: 15 dəq).

**Refresh rotasiyası:** hər `/auth/refresh` çağırışı **yeni** refresh token qaytarır və köhnəsini ləğv edir. Köhnə token-lə təkrar sorğu `401` verir — hər dəfə ən son gələni saxlayın.

### `POST /auth/register`
Qeydiyyat. `admin@mimedu.az` ilə qeydiyyatdan keçən avtomatik Admin rolu alır (seed davranışı).

**Hesab növü:** `accountType` göndərilməsə **`Student`** yaradılır — yəni default istifadəçi
təlim alan/keçən şagirddir. Material satmaq istəyən üçün `"Teacher"` göndərilir.

```ts
// Request
{
  fullName: string,
  email: string,
  password: string,
  phone?: string,          // müəllimin nömrəsi; saytda məcburi, səhvdirsə 400 (phone)
  subject?: string,
  accountType?: "Student" | "Teacher"   // default: "Student"
}

// 200 OK
{
  accessToken: string,
  refreshToken: string,
  accessTokenExpiresAt: string, // ISO date
  user: {
    id: string, fullName: string, email: string,
    subject: string | null,
    roles: string[],              // ["Student"] | ["Teacher"] | ["Admin"]
    canPublishResources: boolean, // Resurs yükləyə bilirmi (Teacher/Admin)
    createdAt: string
  }
}
```

Xətalar: `400` (zəif şifrə/format — `errors` obyektində sahə üzrə mesajlar), `409` (e-poçt artıq var).

### `POST /auth/become-author` 🔒
Şagird hesabını müəllif hesabına yüksəldir — bundan sonra Resurs Bankına material yükləyə bilər.
Artıq müəllifdirsə heç nə dəyişmir (idempotent).

```ts
// Request
{ subject?: string }   // müəllimin əsas fənni

// 200 OK — UserDto (roles: ["Student","Teacher"], canPublishResources: true)
```
⚠️ Yeni rol **mövcud access token-də əks olunmur** — çağırışdan sonra `POST /auth/refresh`
edin, əks halda `POST /resources` hələ də 403 verəcək.

### `POST /auth/login`
```ts
// Request
{ email: string, password: string }
// 200 OK → yuxarıdakı AuthResponse
```
Xəta: `401` (yanlış e-poçt/şifrə — hansının səhv olduğu bildirilmir).

### `POST /auth/refresh`
```ts
// Request
{ refreshToken: string }
// 200 OK → AuthResponse (yeni access + yeni refresh)
```
Xəta: `401` (token etibarsız/bitib/artıq istifadə olunub).

### `POST /auth/logout`
```ts
{ refreshToken: string }
// 204 No Content
```

### `POST /auth/change-password` 🔒
```ts
{ currentPassword: string, newPassword: string }
// 200 OK → AuthResponse (yeni access + yeni refresh — köhnələrin yerinə saxlayın)
```
Bütün digər sessiyalar bağlanır. Xətalar: `400` (hazırkı şifrə yanlışdır, yeni şifrə zəifdir və ya hesab
Google ilə açılıb, şifrəsi yoxdur), `429` (5 səhv cəhd — 5 dəqiqə gözləmə).

### `POST /auth/forgot-password`
```ts
{ email: string }
// 200 OK → { emailAvailable: boolean }   // false: e-poçt göndərişi qurulmayıb, dəstəyə yönləndirin
```
Hesabın olub-olmadığı bildirilmir.

### `POST /auth/reset-password`
```ts
{ token: string, newPassword: string }   // token: /sifre-berpa#TOKEN
// 204 No Content — bütün sessiyalar bağlanır. 400: link etibarsız/bitib və ya zəif şifrə
```

### `GET /auth/me` 🔒
Cari istifadəçinin profili. `Authorization` header tələb olunur.
```ts
// 200 OK
{ id, fullName, email, subject, roles: string[], canPublishResources: boolean, createdAt }
```

---

## 2. Resurslar (Resurs Bankı)

### `GET /resources`
Publik. Default olaraq yalnız `Approved` statuslu resurslar qayıdır.

**Query parametrləri (hamısı opsional):**
| Parametr | Tip | Qeyd |
|---|---|---|
| `subject` | string | dəqiq uyğunluq, məs. `Riyaziyyat` |
| `grade` | int | 1–11 |
| `type` | `WorkSheet\|Presentation\|Test\|MethodGuide\|Video\|ExternalLink` | |
| `status` | `Pending\|Approved\|Rejected` | **yalnız Admin token-lə işləyir**, digərləri həmişə Approved görür |
| `isPaid` | bool | |
| `search` | string | ada görə axtarış, hərfə həssas deyil |
| `page` | int | default `1` |
| `pageSize` | int | default `20`, max `100` |

```ts
// 200 OK — PagedResult<ResourceDto>
{
  items: [{
    id, name, subject, grade,
    type: "WorkSheet",           // enum mətn kimi
    authorId, authorName,
    downloads: number,
    isPaid: boolean,
    price: number,               // AZN, pulsuzda 0
    status: "Approved",
    hasQuiz: boolean,
    isLinkBased: boolean,        // Video / ExternalLink — faylı yoxdur
    isPurchased: boolean,        // cari istifadəçi bunu satın alıb
    canAccess: boolean,          // pulsuzdur VƏ YA alınıb VƏ YA sizin materialınızdır —
                                  // "Səbətə at" düyməsini bunun tərsinə görə göstərin
    createdAt, approvedAt: string | null
  }],
  page: number, pageSize: number, totalCount: number, totalPages: number
}
```

### `GET /resources/{id}`
Publik (amma Pending/Rejected resurs yalnız müəllifi/admin görür — başqasına `404`).
```ts
// 200 OK — ResourceDetailDto
{
  id, name, subject, grade, type,
  authorId, authorName, authorSubject: string | null,
  downloads, isPaid, price,
  status: "Pending" | "Approved" | "Rejected",
  rejectionReason: string | null,   // yalnız Rejected-də dolu
  hasQuiz: boolean, quizId: string | null,
  originalFileName: string | null,
  isLinkBased: boolean,
  externalUrl: string | null,   // pulsuzda həmişə dolu; ödənişlidə YALNIZ satın alana,
                                 // müəllifə və admin-ə göstərilir, digərinə null gəlir
  isPurchased: boolean,
  canAccess: boolean,
  createdAt, approvedAt
}
```

### `POST /resources` 🔒 (yalnız Teacher / Admin)
Yeni resurs yükləmə. **`multipart/form-data`** — JSON deyil!

⚠️ Şagird (`Student`) hesabı bu endpoint-ə **403** alır. Frontend "Material yüklə"
düyməsini `user.canPublishResources` sahəsinə görə göstərməlidir; şagirdə isə
`POST /auth/become-author` təklif olunmalıdır.

```
FormData:
  Name: string
  Subject: string
  Grade: number
  Type: "WorkSheet" | "Presentation" | "Test" | "MethodGuide"
  IsPaid: "true" | "false"
  Price: number          // IsPaid=false olarsa 0-a məcburi çevrilir
  file: File             // PDF/DOCX/PPTX, maks. 25 MB
```
⚠️ `Video` və `ExternalLink` bu endpoint-də **qəbul edilmir** (400) — onlar üçün
aşağıdakı `POST /resources/link` istifadə olunur.
```ts
// 201 Created — ResourceDetailDto (Status: "Pending")
```
Xəta: `400` (format/ölçü səhvdir — `errors.file` içində mesaj).

**React nümunəsi:**
```ts
const form = new FormData();
form.append('Name', name);
form.append('Subject', subject);
form.append('Grade', String(grade));
form.append('Type', type);
form.append('IsPaid', String(isPaid));
form.append('Price', String(price));
form.append('file', fileInput.files[0]);

await fetch(`${BASE}/resources`, {
  method: 'POST',
  headers: { Authorization: `Bearer ${accessToken}` }, // Content-Type QOYMAYIN, browser özü qoyur
  body: form,
});
```

### `POST /resources/link` 🔒 (yalnız Teacher / Admin)
Fayl yükləmədən **link əsaslı** resurs yaradır — JSON, multipart deyil.

| Tip | Nə üçün | Ödənişli ola bilər? |
|---|---|---|
| `Video` | YouTube/Vimeo video dərsi | ✅ Bəli |
| `ExternalLink` | Başqa saytda hazırlanmış material (Wordwall, Canva, Drive...) | ❌ Yalnız pulsuz |

```ts
// Request
{
  name: string,
  subject: string,
  grade: number,                       // 1–11
  type: "Video" | "ExternalLink",
  externalUrl: string,                 // tam URL (http:// və ya https://)
  isPaid?: boolean,                    // ExternalLink-də mütləq false
  price?: number
}
// 201 Created — ResourceDetailDto (status: "Pending")
```

Xətalar: `400` (səhv URL / ödənişli `ExternalLink` / fayl tipi göndərilib), `403` (şagird).

> **Niyə `ExternalLink` pulsuzdur:** link bir dəfə paylaşıldıqdan sonra ona nəzarət
> etmək mümkün deyil. Ödənişli satış üçün video dərs və ya fayl yükləmə istifadə olunur.

**Link necə açılır:**
- **Pulsuz** resursda `externalUrl` birbaşa `GET /resources/{id}` cavabındadır — video-nu
  dərhal embed edə bilərsiniz.
- **Ödənişli** videoda `externalUrl` **null** gəlir. Link yalnız satın alandan sonra
  `POST /resources/{id}/download` ilə alınır.

### `POST /resources/{id}/download`
Endirmə/açılış sayını artırır və linki qaytarır. Pulsuz resurs üçün token lazım deyil.
Ödənişli resurs üçün: token tələb olunur **və** həmin resurs əvvəlcə satın alınmalıdır (əks halda `403`).

```ts
// 200 OK
{
  resourceId, fileName,
  downloadUrl: string,      // fayl yolu VƏ YA xarici link
  isExternal: boolean,      // true → endirmə yox, yeni tabda aç
  downloads: number
}
```
`downloadUrl` API origin-ə nisbətdir — tam linki `${API_ORIGIN}${downloadUrl}` kimi qurun (`/api/v1` prefiksi olmadan, çünki statik fayllar `wwwroot`-dan verilir).

> **Qiymət limiti** (`isPaid: true`, yeni resurs): min 0,50 ₼; maks. `Test`/`WorkSheet` 1,50, `Presentation` 3,
> `MethodGuide`/`Video` 5. Kənar qiymət → `400` (`errors.Price`).

### `DELETE /resources/{id}` 🔒
Resursu silir — yalnız müəllifi və ya Admin. Cavab: `204 No Content`.
- Sifarişi və ya imtahan nəticəsi **yoxdursa** — qeyd, imtahan və fayl tam silinir.
- **Varsa** — kataloqdan, axtarışdan və "Resurslarım"dan çıxır, yeni satış olmur; əvvəl alanlar
  onu `GET /resources/purchased` və `POST /resources/{id}/download` ilə açmağa davam edir.

Xəta: `403` (başqasının resursu), `404` (mövcud deyil və ya artıq silinib).

### `GET /resources/mine` 🔒
Cari istifadəçinin bütün resursları (bütün statuslar daxil) — `ResourceDto[]`.

### `GET /resources/purchased` 🔒
Cari istifadəçinin ödənişini tamamladığı resurslar — `ResourceDto[]` (hamısında
`isPurchased: true`, `canAccess: true`). "Aldıqlarım" səhifəsini bununla qurun.

### `GET /resources/author/{userId}`
Publik müəllif profili — yalnız təsdiqlənmiş resurslarla.
```ts
{ id, fullName, subject, resourceCount, totalDownloads, resources: ResourceDto[] }
```

### `GET /resources/{resourceId}/quiz`
Resursa bağlı imtahanın metadata-sı (suallar yoxdur).
```ts
{ id, resourceId, resourceName, passPercent: number, questionCount: number, createdAt }
```
`404` — resursda quiz yoxdursa.

### `POST /resources/{resourceId}/quiz` 🔒
Yalnız resursun müəllifi və ya Admin. Quiz yoxdursa yaradır, varsa sual əlavə edir/əvəz edir.
```ts
// Request
{
  passPercent: number,        // 1-100
  mode: "append" | "replace", // append: əlavə edir, replace: hamısını silib yenidən yazır
  questions: [{
    questionText: string,
    options: string[],        // ən azı 2
    correctOptionIndex: number
  }]
}
// 200 OK — QuizDto (yuxarıdakı kimi, suallar yenə də yoxdur)
```
Xəta: `403` (başqasının resursu).

---

## 3. Təlimlər

### `GET /trainings`
Publik. Bütün təlimlər.
```ts
// 200 OK — TrainingDto[]
[{
  id, name,
  format: "Live" | "Online" | "Video",
  description, price, durationHours,
  metaLabel: string,          // "2 gün · 8 saat"
  isArchived: boolean,        // arxivdədirsə kataloqda göstərilmir
  startDate: string | null, endDate: string | null,  // "2026-12-22" — təlimin günləri
  seatLimit: number | null,   // yalnız Live-da rəqəm, digərlərində null (limitsiz)
  seatsTaken: number,
  seatsLeft: number | null,   // seatLimit null-dursa bu da null
  lessonCount: number,        // təlimdə neçə dərs var
  createdAt
}]
```

### `GET /trainings/{id}`
Publik. `TrainingDetailDto` — yuxarıdakı + `syllabus: [{ id, orderIndex, text }]`,
`lessonCount: number` və `isEnrolled: boolean` (token göndərilibsə — "Dərslərə keç"
düyməsini göstərmək üçün).

### `POST /trainings` 🔒 (yalnız Admin)
```ts
{
  name, format: "Live"|"Online"|"Video", description,
  price: number, durationHours: number, metaLabel: string,
  startDate?: string | null, endDate?: string | null,   // yyyy-MM-dd; PUT-da göndərilməsə silinir
  seatLimit: number | null,   // Live üçün məcburidir
  syllabus: string[]
}
// 201 Created — TrainingDetailDto
```

### `PUT /trainings/{id}` 🔒 (yalnız Admin)
Təlimin əsas məlumatlarını yeniləyir. Dərslər bura daxil deyil — onlar üçün
`POST /trainings/{trainingId}/lessons` istifadə edin.
```ts
{
  name, format: "Live"|"Online"|"Video", description,
  price: number, durationHours: number, metaLabel: string,
  startDate?: string | null, endDate?: string | null,   // yyyy-MM-dd; PUT-da göndərilməsə silinir
  seatLimit: number | null,     // Live üçün məcburidir; mövcud qeydiyyat
                                 // sayından aşağı ola bilməz (400)
  syllabus: string[] | null     // göndərilsə tam əvəz olunur, null buraxılsa toxunulmur
}
// 200 OK — TrainingDetailDto
```
Xəta: `404` (mövcud deyil), `400` (validasiya və ya limit ixtisarı).

### `DELETE /trainings/{id}` 🔒 (yalnız Admin)
Təlimi silir. Cavab: `204 No Content`.

Xəta: `409 Conflict` — **təlimə heç olmasa bir qeydiyyat varsa silinmir** (istifadəçinin
aldığı məzmun və sertifikat tarixçəsi qorunur). Belə halda əvvəlcə `PUT` ilə
redaktə edin. Silinən təlim kiminsə açıq səbətindəsə həmin sətir avtomatik silinir.

### `GET /trainings/mine` 🔒
Cari istifadəçinin yazıldığı təlimlər (enrollment məlumatı ilə).
```ts
// MyTrainingDto[]
[{
  enrollmentId, trainingId, name, format, metaLabel, durationHours,
  progressPercent: number,
  completedLessonCount: number,
  totalLessonCount: number,
  status: "InProgress" | "Completed",
  enrolledAt,
  completedAt: string | null,
  certificateCode: string | null   // Completed olub sertifikat verilibsə dolu
}]
```

---

## 3a. Dərslər — istifadəçinin təlim keçmə axını 🔒

Bu, "istifadəçi girib təlimə baxır" hissəsidir. Ardıcıllıq:

```
GET  /trainings/{id}                          → isEnrolled: false, lessonCount: 4
POST /cart/items  { Training, id }            → səbətə at
POST /orders/checkout                         → enrollment yaranır
GET  /trainings/{id}/lessons                  → videolar açılır
POST /trainings/{id}/lessons/{lessonId}/complete   → hər dərsdən sonra
     ... sonuncu dərsdə → certificateCode qayıdır
```

### `GET /trainings/{trainingId}/lessons` 🔒
Təlimin dərsləri və irəliləyiş. **Yalnız bu təlimə yazılmış istifadəçi (və admin)** —
əks halda `403`. Token yoxdursa `401`.

```ts
// TrainingLessonsDto
{
  trainingId: string,
  trainingName: string,
  lessons: [{
    id: string,
    orderIndex: number,          // 0-dan başlayır, sıralı gəlir
    title: string,
    description: string,
    videoUrl: string | null,     // YouTube/Vimeo linki
    durationMinutes: number | null,
    isCompleted: boolean,
    completedAt: string | null
  }],
  completedLessonCount: number,
  totalLessonCount: number,
  progressPercent: number,
  status: "InProgress" | "Completed",
  certificateCode: string | null
}
```

### `POST /trainings/{trainingId}/lessons/{lessonId}/complete` 🔒
Dərsi tamamlanmış işarələyir. **Bütün dərslər bitəndə təlim avtomatik tamamlanır və
sertifikat verilir** — kodu cavabdakı `certificateCode`-da gəlir.

```ts
// LessonProgressDto
{
  trainingId: string,
  lessonId: string,
  isCompleted: boolean,
  completedLessonCount: number,
  totalLessonCount: number,
  progressPercent: number,        // avtomatik hesablanır
  status: "InProgress" | "Completed",
  certificateCode: string | null  // yalnız 100%-də dolu
}
```
Eyni dərsi təkrar göndərmək faizi artırmır (idempotent).

### `DELETE /trainings/{trainingId}/lessons/{lessonId}/complete` 🔒
"Tamamlandı" işarəsini geri götürür. Eyni `LessonProgressDto` qayıdır.

### `POST /trainings/{trainingId}/lessons` 🔒 (yalnız Admin)
Mövcud təlimə dərs əlavə edir və ya hamısını əvəz edir.
```ts
{
  mode: "append" | "replace",
  lessons: [{ title, description, videoUrl?, durationMinutes? }]
}
// 200 OK — TrainingLessonsDto
```
Dərs sayı dəyişəndə bütün yazılmış istifadəçilərin faizi avtomatik yenidən hesablanır.

---

## 4. Səbət və sifariş (demo checkout)

Bütün endpoint-lər 🔒 (Authorize).

### `GET /cart`
```ts
// CartDto
{
  id,
  items: [{ id, itemType: "Resource"|"Training"|"Exam"|"Folder", itemId, name, price, addedAt }],
  total: number
}
```

### `POST /cart/items`
```ts
// Request
{ itemType: "Resource" | "Training" | "Exam" | "Folder", itemId: string }
// 200 OK — CartDto (yenilənmiş)
```
Qaydalar (xəta halları):
- Pulsuz resurs səbətə əlavə oluna bilməz → `400`
- Öz resursunu almaq olmaz → `400`
- Təsdiqlənməmiş resurs → `400`
- Artıq səbətdədirsə → `409`
- Artıq satın alınıb / yazılıbsa → `409`
- Canlı təlimdə yer qalmayıbsa → `409`

### `DELETE /cart/items/{id}`
`{id}` — cart item id-si (resurs/təlim id-si deyil!). `200 OK` → yenilənmiş `CartDto`.

### `POST /orders/checkout`
Səbəti sifarişə çevirir, "Paid" statusunda tamamlayır, təlimlər üçün enrollment yaradır, səbəti boşaldır.
**Kart məlumatı göndərilmir!**
```ts
// Request (boş obyekt də olar)
{ customerName?: string }

// 201 Created — OrderDto
{
  id, code: "MIM-7113", customerName, totalAmount,
  status: "Paid",
  createdAt,
  items: [{ id, itemType, itemId, name, price }]
}
```
Xəta: `400` (səbət boşdur), `409` (təlimdə yer bitib).

### `GET /orders/mine`
Sifariş tarixçəsi — `OrderDto[]`.

---

## 5. İmtahan (Quiz)

### `GET /quiz/{quizId}/questions` 🔒
```ts
// QuizQuestionDto[] — correctOptionIndex HEÇ VAXT yoxdur!
[{ id, orderIndex, questionText, options: string[] }]
```

### `POST /quiz/{quizId}/submit` 🔒
```ts
// Request
{ answers: [{ questionId: string, selectedIndex: number }] }

// 200 OK — QuizResultDto
{
  attemptId, scorePercent: number, correctCount, totalQuestions,
  passPercent: number, passed: boolean,
  certificateCode: string | null   // passed=true olarsa avtomatik doludur
}
```
Keçid balı toplananda backend avtomatik sertifikat yaradır — ayrıca çağırış lazım deyil, cavabdakı `certificateCode`-u göstərin.

---

## 6. Sertifikatlar

### `GET /certificates/mine` 🔒
```ts
// CertificateDto[]
[{ id, code: "MIM-2026-4417", holderName, description, trainingId, trainingName, issuedAt }]
```

### `GET /certificates/verify/{code}`
**Publik** — token lazım deyil. Sertifikat doğrulama səhifəsi üçün.
Kod tapılmasa da `200` qaytarır, `isValid: false` ilə (404 yox!).
```ts
// 200 OK
{
  isValid: boolean,
  code: string,
  holderName: string | null,
  description: string | null,
  issuedAt: string | null
}
```

### `GET /certificates/{code}/download`
**Publik.** Sertifikatın A4 (landşaft) sənədini endirir — QR kod və MIMEDU.AZ imzası ilə.

| Query | Dəyər | Nəticə |
|---|---|---|
| `format` | `png` (default) | `image/png`, A4 landşaft, 150 DPI |
| `format` | `pdf` | `application/pdf`, çap üçün |

```
GET /api/v1/certificates/MIM-2026-4417/download          → PNG
GET /api/v1/certificates/MIM-2026-4417/download?format=pdf → PDF
```

Cavab fayl axınıdır (`Content-Disposition: attachment`), JSON deyil. Kod böyük/kiçik
hərfə həssas deyil. Mövcud olmayan kod → `404` (standart xəta formatında).

**Frontend nümunəsi:**
```ts
// Endirmə
window.location.href = `${BASE}/certificates/${code}/download?format=pdf`;

// Səhifədə göstərmək
<img src={`${BASE}/certificates/${code}/download`} alt="Sertifikat" />
```

Sertifikatdakı QR kod `Certificate:VerificationUrlTemplate` konfiqurasiyasındakı ünvana
aparır (default: `https://mimedu.az/sertifikat-yoxla/{code}`) — **bu marşrut frontend-də
mövcud olmalıdır**, əks halda QR skan edən 404 alacaq.

### `POST /certificates/issue` 🔒 (yalnız Admin)
```ts
{ userFullName: string, trainingId: string }
// 201 Created — CertificateDto
```
Xəta: `404` (istifadəçi tapılmadı), `409` (eyni adda bir neçə istifadəçi var).

---

## 7. Admin panel

Bütün endpoint-lər 🔒 yalnız Admin rolu.

| Endpoint | Cavab |
|---|---|
| `GET /admin/dashboard` | `AdminDashboardDto` — panelin baş səhifəsi (aşağıda) |
| `GET /admin/resources/pending` | `ResourceDetailDto[]` — moderasiya növbəsi (link/fayl adı daxil) |
| `GET /admin/resources/{id}/file-info` | `{ exists, url, fileName }` — fayl serverdə varmı, birbaşa ünvanı |
| `POST /admin/resources/{id}/approve` | `ResourceDetailDto` |
| `POST /admin/resources/{id}/reject` `{ reason?: string }` | `ResourceDetailDto` (`rejectionReason` dolu) |
| `GET /admin/exams/pending` | `ExamDetailDto[]` — sınaq moderasiya növbəsi |
| `POST /admin/exams/{id}/approve` | `ExamDetailDto` |
| `POST /admin/exams/{id}/reject` `{ reason?: string }` | `ExamDetailDto` |
| `GET /admin/users` | `AdminUserDto[]` (aşağıda) |
| `GET /admin/sales` | `SalesSummaryDto` (aşağıda) |
| `GET /admin/orders` | `OrderDto[]` — bütün sifarişlər |
| `GET /admin/logs` | `PagedResult<RequestLogDto>` — HTTP audit log (aşağıda) |

> ⚠️ `GET /admin/resources/pending` `ResourceDetailDto` qaytarır (əvvəllər
> `ResourceDto` idi) — moderator təsdiqdən əvvəl ödənişli video/xarici linki
> və fayl adını görməlidir. Digər `ResourceDto` istifadə edən yerlərə təsir etmir.

### `GET /admin/dashboard`
Panelin baş səhifəsi üçün bütün icmal göstəriciləri **tək sorğuda**.
```ts
// AdminDashboardDto
{
  traffic: {
    totalRequests: number, requestsLast24Hours: number,
    failedRequests: number,        // statusCode >= 400
    clientErrors: number,          // 4xx
    serverErrors: number,          // 5xx
    serverErrorsLast24Hours: number,
    averageDurationMs: number,
    errorRatePercent: number       // failedRequests / totalRequests * 100
  },
  content: {
    totalUsers, totalResources, pendingResources, approvedResources,
    rejectedResources, totalDownloads, blogPosts, issuedCertificates
  },
  trainings: {
    totalTrainings, liveTrainings, onlineTrainings, videoTrainings,
    totalLessons, totalEnrollments, completedEnrollments,
    soldTrainings: number,         // ödənişi tamamlanmış sifarişlərdəki təlim sayı
    trainingRevenue: number
  },
  sales: {
    gmv, commissionTotal, authorPayoutTotal,
    paidOrders: number, pendingOrders: number,
    soldResources: number, resourceRevenue: number
  },
  exams: {
    totalExams, pendingExams, approvedExams, rejectedExams,
    totalQuestions,
    totalAttempts, attemptsInProgress, passedAttempts,
    averageScorePercent: number,
    soldExams: number, examRevenue: number
  },
  topErrors: [{ method, path, statusCode, count: number, lastOccurredAt: string }],
  topTrainings: [{ trainingId, name, enrollmentCount: number, revenue: number }],
  generatedAt: string
}
```
`topErrors`/`topTrainings` ən çox 10 sətirlik siyahılardır (say üzrə azalan).

**Audit log** (`GET /admin/logs`) — bütün API sorğularının tarixçəsi.
Query: `method`, `path`, `statusCode`, `userId`, `onlyErrors`, `from`, `to`, `page`, `pageSize` (default 50, max 200).

```ts
// RequestLogDto
{
  id: number, traceId: string,
  method: string, path: string, queryString: string | null,
  statusCode: number, durationMs: number,
  userId: string | null, userEmail: string | null,
  ipAddress: string | null, userAgent: string | null,
  requestContentType: string | null,
  requestBody: string | null,    // şifrə/token sahələri "***" ilə maskalanıb
  responseBody: string | null,   // eyni maskalama tətbiq olunur
  exceptionType: string | null,
  createdAt: string
}
```

```ts
// AdminUserDto
{
  id, fullName, email, subject,
  roles: string[],
  resourceCount, approvedResourceCount, totalDownloads,
  enrollmentCount, certificateCount,
  createdAt
}

// SalesSummaryDto
{
  gmv: number,                 // ümumi dövriyyə
  commissionTotal: number,     // platformanın payı
  authorPayoutTotal: number,   // müəlliflərə ödənəcək
  orderCount: number,
  itemCount: number,
  resourceRevenue: number,
  trainingRevenue: number,
  commissionPercent: number    // 0.30 = 30%
}
```

---

## 7a. Sınaqlar (imtahan)

Müəllimlər sınaq yaradıb satır. Sınağın **vaxt limiti** var, **fənn bölmələrinə** ayrılır,
keçid balından yuxarı nəticəyə **sertifikat** verilir. Resurslar kimi moderasiyadan keçir.

### `GET /exams`
Publik. Default olaraq yalnız `Approved`.

Query: `subject`, `grade`, `isPaid`, `search`, `page`, `pageSize`
(+ `status` — **yalnız Admin token-lə** işləyir).

```ts
// 200 OK — PagedResult<ExamDto>
{
  items: [{
    id, name, subject,
    grade: number | null,
    authorId, authorName,
    durationMinutes: number,      // vaxt limiti
    passPercent: number,          // sertifikat üçün minimum faiz
    isPaid, price,
    status: "Approved",
    sectionCount: number,
    questionCount: number,
    attemptCount: number,         // neçə nəfər verib
    isPurchased: boolean,
    canAccess: boolean,           // false → "Səbətə at", true → "Sınağa başla"
    createdAt, approvedAt
  }],
  page, pageSize, totalCount, totalPages
}
```

### `GET /exams/{id}`
Bölmələr və hər bölmədəki sual sayı. **Sualların özü burada YOXDUR** — onlar yalnız
`start` ilə açılır.

```ts
// ExamDetailDto
{
  id, name, description, subject, grade,
  authorId, authorName,
  durationMinutes, passPercent, isPaid, price,
  status, rejectionReason: string | null,
  sections: [{ id, orderIndex, subject, questionCount }],
  questionCount, attemptCount,
  isPurchased, canAccess,
  myAttempt: ExamAttemptSummaryDto | null,   // doludursa "Davam et"/"Nəticəyə bax"
  createdAt, approvedAt
}
```

### `POST /exams` 🔒 (Teacher / Admin)
Sınağı bölmə və suallarla birlikdə yaradır → `Pending` (moderasiyaya düşür,
adminlərə e-poçt gedir).

```ts
{
  name, description, subject,
  grade: number | null,
  durationMinutes: number,        // 1-600
  passPercent: number,            // 1-100
  isPaid: boolean, price: number,
  sections: [{
    subject: string,              // məs. "Riyaziyyat"
    questions: [{
      questionText: string,       // LaTeX ola bilər: "$x^2 = 49$ ..."
      imagePath?: string | null,  // POST /exams/{id}/images cavabındakı dəyər
      options: string[],          // ən azı 2; variantlar da LaTeX ola bilər
      correctOptionIndex: number
    }]
  }]
}
// 201 Created — ExamDetailDto
```

> **Sual ya mətn, ya şəkil ehtiva etməlidir** — ikisi də boşdursa `400`.

**Açıq sual:** sualda `kind`: `Closed` (susmaya görə) | `Number` | `Choice` | `Match`, `correctAnswer`, `answerHint?`, `orderMatters?`;
`options` boş göndərilir. Sınaq gedərkən sualda `kind`, `answerHint`, `orderMatters`, `matchKeys` gəlir; cavab `{ questionId, answerText }`
(uyğunluqda `"1-a,c; 2-b"`). Sinif cəhdində saxlanmış cavablar `savedTexts`-dədir.

### `PUT /exams/{id}` 🔒 (müəllif / Admin)
Meta məlumatları yeniləyir (**suallara toxunmur**). Rədd edilmiş sınaq redaktədən
sonra yenidən `Pending` olur.

```ts
{ name, description, subject, grade, durationMinutes, passPercent, isPaid, price }
// 200 OK — ExamDetailDto
```

### `PUT /exams/{id}/sections` 🔒 (müəllif / Admin)
Bütün bölmə və sualları **əvəz edir**.

```ts
{ sections: [ /* POST /exams ilə eyni struktur */ ] }
// 200 OK — ExamDetailDto
```
Xəta: `409` — kimsə sınağı artıq veribsə (keçmiş nəticələr etibarsız olardı).
Təsdiqlənmiş sınağın məzmunu dəyişsə status yenidən `Pending` olur.

### `DELETE /exams/{id}` 🔒 (müəllif / Admin)
`204 No Content`. Xəta: `409` — cəhd varsa silinmir.

### `POST /exams/{id}/images` 🔒 (müəllif / Admin)
Düstur/qrafik olan suallar üçün şəkil yükləyir. `multipart/form-data`, sahə adı: `file`.
Max **5 MB**, `.jpg/.jpeg/.png/.webp`.

```ts
// 200 OK
{ imagePath: string, imageUrl: string }
```
`imagePath` sual yaradılarkən `imagePath` sahəsinə yazılır; `imageUrl` isə göstərmək
üçündür (`${API_ORIGIN}${imageUrl}`).

### `GET /exams/mine` 🔒
Müəllimin öz sınaqları (bütün statuslar daxil) — `ExamDto[]`.

### `GET /exams/assigned` 🔒 (Teacher / Admin)
Başqa müəllimlərin pulsuz sınaqları ki, cari müəllim öz sinfinə verib — `ExamDto[]` (`attemptCount` yalnız öz şagirdləri).
Sinfə vermək: `POST /exams/{id}/classes` — öz sınağı və ya təsdiqlənmiş pulsuz sınaq (ödənişli → 403).
`GET /exams/{id}/results` və `/classes` hər müəllimə yalnız öz siniflərini qaytarır.

### `GET /exams/purchased` 🔒
Satın alınmış sınaqlar — `ExamDto[]`.

---

### `POST /exams/{id}/start` 🔒
Sınağı başladır və **sualları** qaytarır. Sayğac server tərəfdə qeyd olunur.

```ts
// 200 OK — ExamRunDto
{
  attemptId, examId, examName,
  durationMinutes,
  startedAt: string,
  expiresAt: string,            // cavabların qəbul olunduğu son an
  remainingSeconds: number,     // SAYĞACI BUNDAN QURUN (lokal saatdan yox)
  sections: [{
    id, orderIndex, subject,
    questions: [{
      id, orderIndex,
      questionText: string,     // LaTeX ola bilər
      imageUrl: string | null,
      options: string[]
      // correctOptionIndex BURADA YOXDUR
    }]
  }],
  questionCount
}
```

- Səhifə yenilənsə təkrar çağırmaq **təhlükəsizdir** — eyni cəhd qayıdır, vaxt sıfırlanmır.
- Xətalar: `403` (ödənişlidir, alınmayıb), `400` (təsdiqlənməyib / öz sınağınızdır),
  `409` (artıq vermisiniz və ya vaxtı bitib).

### `POST /exams/attempts/{attemptId}/submit` 🔒
```ts
{ answers: [{ questionId: string, selectedIndex: number | null }] }
// 200 OK — ExamResultDto
```
Cavabsız sual üçün `selectedIndex: null` göndərin (və ya sualı ümumiyyətlə göndərməyin) —
səhv sayılır. Keçid balından yuxarı nəticədə **sertifikat avtomatik verilir**.

Xəta: `409` — vaxt bitibsə (cəhd `Expired` olur, bal 0) və ya cəhd artıq bağlanıbsa.
Şəbəkə gecikməsi üçün **30 saniyə güzəşt** var.

### `GET /exams/attempts/{attemptId}` 🔒
Tamamlanmış cəhdin nəticəsi — fənn üzrə bal və **cavab açarı**.

```ts
// ExamResultDto
{
  attemptId, examId, examName,
  status: "Submitted" | "Expired",
  scorePercent, correctCount, questionCount,
  passPercent, passed: boolean,
  startedAt, submittedAt,
  elapsedSeconds: number,
  sections: [{
    sectionId, subject,
    correctCount, questionCount, scorePercent,   // FƏNN ÜZRƏ BAL
    questions: [{
      questionId, orderIndex, questionText, imageUrl, options,
      correctOptionIndex: number,    // nəticə ekranında AÇIQ gəlir
      selectedIndex: number | null,
      isCorrect: boolean
    }]
  }],
  certificateCode: string | null
}
```
Cəhdin sahibi, sınağın müəllifi və admin görə bilər; başqasına `403`.

### `GET /exams/attempts/mine` 🔒
```ts
// ExamAttemptSummaryDto[]
[{
  id, examId, examName,
  status, scorePercent, correctCount, questionCount, passed,
  startedAt, expiresAt, submittedAt,
  certificateCode: string | null
}]
```

---

## 8. Blog

### `GET /blog` — Publik
```ts
// BlogPostDto[]
[{ id, title, tag, readTime: "6 dəq", excerpt, createdAt }]
```

### `GET /blog/{id}` — Publik
`BlogPostDetailDto` — yuxarıdakı + `body: string[]` (paraqraflar).

### `POST /blog` 🔒 (Admin)
```ts
{ title, tag, readTime, excerpt, body: string[] }
// 201 Created — BlogPostDetailDto
```

### `PUT /blog/{id}` 🔒 (Admin)
Eyni body, `200 OK` — `BlogPostDetailDto`.

### `DELETE /blog/{id}` 🔒 (Admin)
`204 No Content`.

---

## 9. Xəta formatı (bütün endpoint-lər üçün ortaq)

```ts
// Uğursuz cavab body-si (status kodundan asılı olmayaraq eyni forma)
{
  statusCode: number,
  message: string,
  errors?: { [field: string]: string[] },  // yalnız validasiya xətalarında
  traceId?: string
}
```

**Status kodları:**
| Kod | Məna |
|---|---|
| `400` | Sorğu formatı/biznes qaydası səhvdir → `errors` obyektinə bax |
| `401` | Token yoxdur/etibarsızdır/bitib → refresh cəhd et, alınmasa login-ə yönləndir |
| `403` | Token düzgündür, amma icazə yoxdur (rol/sahiblik) |
| `404` | Resurs tapılmadı |
| `409` | Konflikt (dublikat, artıq mövcud, yer bitib) |
| `500` | Server xətası (dev-də detal, prod-da ümumi mesaj) |

**Tövsiyə olunan fetch wrapper nümunəsi:**
```ts
async function apiFetch(path: string, options: RequestInit = {}) {
  const res = await fetch(`${BASE}${path}`, {
    ...options,
    headers: {
      ...(options.body && !(options.body instanceof FormData)
        ? { 'Content-Type': 'application/json' }
        : {}),
      ...(accessToken ? { Authorization: `Bearer ${accessToken}` } : {}),
      ...options.headers,
    },
  });

  if (res.status === 401 && accessToken) {
    const refreshed = await tryRefresh();
    if (refreshed) return apiFetch(path, options); // bir dəfə təkrar cəhd
  }

  if (!res.ok) {
    const error = await res.json().catch(() => null);
    throw new ApiError(res.status, error?.message ?? 'Xəta baş verdi', error?.errors);
  }

  return res.status === 204 ? null : res.json();
}
```

---

## 10. Enum dəyərləri (dəqiq mətn — böyük/kiçik hərfə həssasdır)

| Enum | Dəyərlər |
|---|---|
| `ResourceType` | `WorkSheet`, `Presentation`, `Test`, `MethodGuide`, `Video`, `ExternalLink` |
| `ResourceStatus` | `Pending`, `Approved`, `Rejected` |
| `TrainingFormat` | `Live`, `Online`, `Video` |
| `EnrollmentStatus` | `InProgress`, `Completed` |
| `ExamStatus` | `Pending`, `Approved`, `Rejected` |
| `ExamAttemptStatus` | `InProgress`, `Submitted`, `Expired` |
| `CatalogItemType` | `Resource`, `Training`, `Exam`, `Folder` |
| `OrderStatus` | `Paid` (demo rejimdə yeganə istifadə olunan) |

---

## 11. Seed test hesabları (yalnız Development)

| E-poçt | Şifrə | Rol |
|---|---|---|
| `admin@mimedu.az` | `Admin123!` | Admin |
| `nigar@mimedu.az` | `Teacher123!` | Teacher |
| `elvin@mimedu.az` | `Teacher123!` | Teacher |
| `sevinc@mimedu.az` | `Student123!` | Student |
| `tural@mimedu.az` | `Student123!` | Student |

Test sertifikat kodu: **`MIM-2026-4417`** (`/certificates/verify/MIM-2026-4417` ilə sınayın).

## Müəllim təsdiqi (20.12.2026)

| Endpoint | Kim | Təsvir |
|---|---|---|
| `GET /verification/mine` | Teacher/Admin | Öz müraciəti; göndərilməyibsə `204` |
| `POST /verification` | Teacher/Admin | multipart: `FullName`, `Subject`, `School?` (boş = hələ işləmir), `Note?`, `DocumentType` (`Diploma`/`Certificate`/`Employment`), `file` (JPG/PNG/WEBP/PDF, 10 MB). Gözləyən/təsdiqli müraciət varsa `409` |
| `GET /admin/verifications` | Admin | Bütün müraciətlər |
| `GET /admin/verifications/{id}/file` | Admin | Sənəd (yalnız qərara qədər) |
| `POST /admin/verifications/{id}/approve` | Admin | Təsdiq |
| `POST /admin/verifications/{id}/reject` | Admin | `{ reason }` məcburidir; təsdiqlənmiş müəllimdə təsdiqi ləğv edir |

Təsdiqsiz müəllim ödənişli resurs/sınaq yaratmaq istəsə `403` və izahedici `message` qayıdır.
Yeni sahələr: resurslarda `authorVerified`, müəllif profilində `isVerified`, `dashboard.content.pendingVerifications`.

## Bildirişlər (20.12.2026)

| Endpoint | Kim | Təsvir |
|---|---|---|
| `GET /notifications` | Daxil olmuş | Son 50: `{ id, kind, title, body, link, createdAt, isRead }`; `link` saytdaxili ünvandır və ya null |
| `GET /notifications/unread-count` | Daxil olmuş | `{ count }` |
| `POST /notifications/read` | Daxil olmuş | Hamısını oxunmuş edir, `204` |
| `POST /admin/users/{id}/message` | Admin | `{ text }` (1–1000 simvol): bildiriş + e-poçt |
| `POST /admin/users/{id}/request-verification` | Admin | İxtisas sənədi istəyir; 24 saatda bir dəfə, yoxsa `409` |
| `GET /admin/seller-statuses` | Admin | `[{ userId, requestedAt, seenAt, verification }]` |

`kind`: `approved`, `rejected`, `removed`, `verification`, `verification-request`, `payout`, `message`, `admin`.
Təsdiqsiz müəllimin ödənişli resursu/sınağı üçün `approve` `409` qaytarır. `ExamDetailDto.authorVerified` əlavə olundu.

## Əlaqə nömrəsi (20.12.2026)

- `PUT /auth/me/phone` `{ phone }` → `UserDto`; `+994XXXXXXXXX` formatına salınır, səhvdirsə `400`. `UserDto.phoneNumber` əlavə olundu (null ola bilər).
- `GET /trainings/{id}/enrollments` cavabında `phone`; `GET /trainings/{id}/cart-interest` (Admin) → `[{ userId, fullName, email, phone, addedAt }]`.

`POST /certificates/issue` indi `userEmail` də qəbul edir (verilsə ad yox, e-poçt üzrə tapılır); eyni təlimə təkrar sertifikat 409.

`GET /stats` cavabına `certificateCount` və `folderCount` əlavə olunub (21.12.2026).

## Müəllim qovluqları (20.12.2026)

Alış ümumi axınla: `POST /cart/items` `{ "itemType": "Folder", "itemId": "…" }` → `POST /orders/checkout`. Profildə nömrə yoxdursa səbətə əlavə 400 qaytarır. Girişi aktiv olan da ala bilər (müddət uzanır).

- `GET /folders`, `GET /folders/{id}` — publik. `FolderDto`: `id, name, subject, description, contents[], price, durationDays, myAccessUntil, hasAccess, posterUrl, guideVideoUrl, driveUrl, contactPhone, driveEmail`. Son üç sahə yalnız `hasAccess: true` olanda dolur; `driveEmail: null` — müəllim Gmail-ini hələ yazmayıb, sayt Drive düyməsindən əvvəl onu istəyir.
- **Hüquq:** `eligibility`: `Ok | NotSubmitted | Pending | Rejected | WrongSubject | VideoCallNeeded` (daxil olmayıbsa `null`). `Ok` deyilsə səbət, checkout, sənədlər və Drive linki bağlıdır (403), üzvlüyün müddəti bitməsə də. `mySubjects`, `rejectionReason` izah üçündür.
- `PUT /admin/verifications/{id}/video-check` 🔒 Admin `{ "done" }`; `PUT /admin/verifications/{id}/subjects` 🔒 Admin `{ "extraSubjects": [] }`.
- `GET /folders/mine` 🔒 — aldıqlarım (bitmişlər də).
- `PUT /folders/{id}/drive-email` 🔒 `{ "email" }` — Drive girişi veriləcək Google hesabı.
- `GET|POST /admin/folders`, `PUT|DELETE /admin/folders/{id}` 🔒 Admin — üzvü/satışı olan silinmir (409).
- `POST /admin/folders/{id}/poster` (multipart `file`), `DELETE /admin/folders/{id}/poster` 🔒 Admin.
- `GET|POST /admin/folders/{id}/members`, `DELETE /admin/folders/{id}/members/{membershipId}` 🔒 Admin — `{ members[], inCarts[] }`; POST `{ "email", "days" }` əl ilə giriş verir və ya uzadır.

## Çap kitabları (29.12.2026)

Alış ümumi axınla: `POST /cart/items` `{ "itemType": "Book", "itemId": "…" }` → `POST /orders/checkout`.

- `GET /books`, `GET /books/{id}` — publik. `BookDto`: `id, title, subject, description, contents[], price, coverUrl, isPublished`.
- `PUT /cart/items/{id}` 🔒 `{ "quantity" }` (1–20, yalnız kitab). `CartItemDto.quantity` əlavə olundu, `price` sətrin cəmidir. Çatdırılma qiymətə daxildir, ayrıca haqq yoxdur.
- Səbətdə kitab varsa checkout-da `shipping` məcburidir: `{ name, phone, region, address, postalCode? }`. İndeks `AZ0400` və ya `0400`, boş ola bilər.
- `OrderDto`: `shipping`, `shippedAt`, `trackingCode`; `OrderItemDto.quantity`.
- `GET|POST /admin/books`, `PUT|DELETE /admin/books/{id}`, `POST|DELETE /admin/books/{id}/cover` 🔒 Admin — sifarişi olan kitab silinmir (409).
- `GET /admin/book-orders`, `PUT /admin/book-orders/{id}/shipped` `{ "trackingCode"? }`, `DELETE /admin/book-orders/{id}/shipped` 🔒 Admin.

## Təlimə əl ilə yazmaq (02.01.2027)

- `POST /trainings/{id}/enrollments` 🔒 Admin `{ "emails": string[] }` (ən çox 300) → `{ added, alreadyEnrolled[], notFound[], pupilAccounts[], enrollments[] }`. Hesab yaratmır; yazılana sayt bildirişi gedir, təlim səbətindən çıxır.

## Sertifikat: admin (02.01.2027)

Hamısı 🔒 Admin, prefiks `/certificates/admin`.

- `GET /all` → `AdminCertificateDto[]` (`code, holderName, holderEmail, kind: "Training"|"Exam"|"Resource", title, issuedAt`), ən çox 1000.
- `GET /seal` → `{ hasStamp, hasSignature }`; `POST|DELETE /seal/{stamp|signature}` (multipart `file`, fonsuz PNG, ən çox 2 MB). Şəkillər geri qaytarılmır.
- `GET|PUT /trainings/{id}/text` `{ "text": string | null }` → `{ text, defaultText, hasExam }`. Null — hazır mətn. Ən çox 400 simvol.
- `POST /trainings/{id}/preview` `{ "text" }` → PNG nümunə, heç nə saxlanmır.
