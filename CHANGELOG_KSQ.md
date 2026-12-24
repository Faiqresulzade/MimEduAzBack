# Dəyişiklik siyahısı — KSQ Cavab Kartı Yoxlama

Müəllim KSQ testinin açarını (A/B variant) bir dəfə qeyd edir, şagird kartlarının şəklini
çəkir — vision model (OpenRouter) cavabları oxuyur, bal avtomatik hesablanır, nəticələr
saxlanır və CSV kimi yüklənir. Frontend: `/panel/ksq-yoxlama` (müəllim paneli + header linki).

---

## 1. Qəbul edilmiş qərarlar

| Sual | Qərar |
|---|---|
| Kim istifadə edir | **Teacher + Admin** (`AuthorRoles`). Şagird 403 alır. |
| Məlumatın sahibi | Hər test və nəticə `UserId`-yə bağlıdır; başqasının qeydi `404` kimi görünür. |
| Test silinəndə | **Nəticələri də silinir** (cascade). |
| Massivlər | PostgreSQL **`jsonb`** sütunları (ballar, açarlar, cavablar, səhv suallar). |
| Bal | Server client-in balına güvənmir — saxlayanda açara görə **yenidən hesablayır**. |
| Şəkil | **Saxlanmır** — nə diskə, nə bazaya, nə loga. Yaddaşda oxunur, OpenRouter-ə gedir, atılır. |
| AI modeli | `anthropic/claude-haiku-5.5`, ehtiyat: pulsuz `nvidia/nemotron-3.5-super-vl:free` (`OpenRouter:VisionModel`, `OpenRouter:FallbackModels`). 23 modelin benchmark-ında yalnız bu ikisi və gemini-3.7-flash 100% verdi; Haiku 1000 kart ≈ $0.5. |
| Limit | Müəllim başına **dəqiqədə 20, sutkada 500** şəkil (`429`). Timeout **60 s** (`504`). |

Orijinal artifact HTML-i əlçatan olmadığı üçün prompt, JSON sxemi, CSV formatı və UI mətnləri
tapşırıqdakı spesifikasiya əsasında yazılıb.

---

## 2. Verilənlər bazası

Migration: `AddKsq` — `ksq_tests`, `ksq_results`. Tətbiq qalxanda avtomatik tətbiq olunur.

## 3. Endpoint-lər (`[Authorize(Roles = "Teacher,Admin")]`)

| Metod | Yol | Qeyd |
|---|---|---|
| GET | `/api/v1/ksq/tests` | Öz testləri |
| POST / PUT | `/api/v1/ksq/tests[/{id}]` | Ad, `closedPoints`, `openPoints`, `keyA`, `keyB` |
| DELETE | `/api/v1/ksq/tests/{id}` | Nəticələri ilə birlikdə |
| GET | `/api/v1/ksq/results?testId=&sinif=` | `{ items, classes }` |
| POST | `/api/v1/ksq/results` | Bir nəticə; bal serverdə |
| POST | `/api/v1/ksq/results/bulk` | "Hamısını saxla" — hamısı və ya heç biri |
| DELETE | `/api/v1/ksq/results/{id}` | |
| POST | `/api/v1/ksq/scan` | multipart: `image`, `closedCount`, `openCount` |

Nəticə sahələri: `id, test, testId, sinif, ad, variant, kod, cavablar[], aciq[], bal, max, sehv[], ts`.

Scan xətaları: `400` (format/ölçü), `429` (limit), `502` (AI səhv cavab), `503` (açar yoxdur /
balans bitib), `504` (60 s keçdi).

## 4. Konfiqurasiya

```bash
# Lokal
dotnet user-secrets set "OpenRouter:ApiKey" "<açar>" --project src/MimeduAz.Api
```

Production (Render və s.): env dəyişəni **`OPENROUTER_API_KEY`** (və ya `OpenRouter__ApiKey`).
Açar yoxdursa scan `503` qaytarır, qalan hər şey işləyir — müəllim cavabları əl ilə qeyd edə bilər.

## 5. Test

- Unit: `KsqServiceTests` (bal, sahiblik, cascade, toplu saxlama, limit, parser).
- Uçdan-uca: `node scripts/ksq-test.mjs [kart.jpg]` — şəkil verilsə real OpenRouter oxuması da yoxlanır.

---

## 6. Artifaktla eyniləşdirmə (12.12.2026)

KSQ aləti claude.ai-dəki "KSQ Cavab Kartı Yoxlama" artifaktının bütün imkanlarına çatdırıldı.
Bütün AI işləri kart oxuma ilə eyni model ilə (`OpenRouter:VisionModel`, Haiku 5.5) və eyni limitlə
(dəqiqədə 20 / sutkada 500 sorğu, hər AI sorğusu 1 sayılır) gedir. Şəkillər heç yerdə saxlanmır.

### Baza (migration `KsqArtifactFeatures`, yalnız əlavə)

- `ksq_tests`: `ClosedStandards`, `OpenStandards`, `OpenQuestions` (jsonb, default `[]`), `Fenn`, `KsqNo`.
- Yeni `ksq_profiles` (müəllim başına bir sətir): `School`, `Teacher`, `ClassSizes` (jsonb).

### Testə yeni sahələr (hamısı istəyə bağlı)

`closedStandards[]`, `openStandards[]`, `openQuestions[{sual, meyar, cavab}]`, `fenn`, `ksqNo`.
Göndərilməsə (null) **mövcud dəyər dəyişmir** — bu sahələri bilməyən köhnə mobil versiya testi
yeniləyəndə məlumat itmir. Cavabda siyahılar həmişə sual sayı qədərdir.

### Yeni endpoint-lər

| Metod | Yol | Qeyd |
|---|---|---|
| POST | `/ksq/results/assign-class` | `{testId, sinif}` — sinif yazılmamış nəticələri sinfə aid edir → `{updated}` |
| GET / PUT | `/ksq/profile` | `{school, teacher, classSizes:[{sinif, count}]}` — təhlil sənədi üçün |
| POST | `/ksq/ai/key` | multipart: `mode` (`extract` — sənəddəki açarı oxu / `solve` — sualları həll et), `images[]` (0–10), `text` (Word mətni) |
| POST | `/ksq/ai/criteria` | `images[]`, `questionNo`, `maxPoints` — meyar cədvəlini şəkildən oxuyur |
| POST | `/ksq/ai/grade` | `images[]`, `questionNo`, `maxPoints`, `meyar`, `sual?`, `cavab?` — açıq sualı meyara görə ballayır |
| POST | `/ksq/ai/standards` | `images[]`, `text?` — sualların yanındakı standart kodlarını oxuyur |

AI endpoint-ləri modelin JSON obyektini olduğu kimi qaytarır (formatlar `KsqAiPrompts.cs`-dədir,
artifaktdakı ilə eyni). Word faylının mətnini frontend çıxarır — fayl serverə getmir.

### Kart oxuma (`/ksq/scan`)

Təlimat artifaktdakı ilə eynidir. Cavaba yeni sahələr əlavə olundu, köhnələr qalır:
- `bos[]` — şagirdin boş buraxdığı suallar ("boş", 0 bal; şübhəli sayılmır),
- `aciqBal[]` — müəllimin kartda açıq suallara yazdığı bal,
- `eminlik` — `yüksək` / `orta` / `aşağı`.
İki işarəli ("X") və görünməyən suallar `unsure`-dadır. `aciqCavablar` artıq boş gəlir.

---

## 7. AI limitləri və xərc nəzarəti (13.12.2026)

Sayt pulsuz reklam versiyasıdır — AI xərci nəzarətdə saxlanır. **Bütün AI çağırışları `IAiQuotaService`-dən keçir**
(`KsqService.ScanAsync`, `KsqAiService`, `TrainingSyllabusAiService`):

1. Sorğudan **əvvəl** bazada yoxlanır: saytın gündəlik ümumi limiti, sonra müəllimin limiti. Bitibsə 429, sorğu AI-a getmir.
2. **Yalnız uğurlu** sorğu müəllimin sayğacına düşür. Göndərilib xəta qaytaran sorğu yalnız xərc qeydinə yazılır.
3. Hər sorğu `ai_usage_logs`-a yazılır: tarix, müəllim, funksiya, model, token, xərc (OpenRouter `usage.cost`; yoxdursa token qiymətinə görə təxmini), şəkil sayı. Şəkil/mətn saxlanmır.

### Limitlər — `appsettings.json` → `AiLimits` (Render-də `AiLimits__Ad=dəyər`)

| Ayar | Default | Qeyd |
|---|---|---|
| `CardsPerMonth` | 250 | kart oxuma, ayda |
| `OpenGradeTotal` | 5 | açıq sual yoxlaması, ümumilikdə (təkrar yoxlama da sayılır) |
| `SolveTotal` | 2 | sual vərəqindən açar, ümumilikdə |
| `KeyExtractPerMonth` / `CriteriaPerMonth` / `StandardsPerMonth` | 20 | ayda |
| `GlobalDailyRequests` | 300 | bütün sayt, gündə; dolanda AI hamı üçün dayanır |
| `MaxImagesPerRequest` | 3 | bir sorğuya şəkil |
| `TimeZoneOffsetHours` | 4 | gün/ay sərhədi Bakı vaxtı ilə (ay 1-də 00:00) |
| `Input/OutputPricePerMillionTokens` | 1 / 5 | yalnız təxmini xərc üçün |

Admin rolu müəllim limitlərinə tabe deyil, gündəlik ümumi limitə tabedir.

### Endpoint-lər

- `GET /ksq/ai/quota` — müəllimin hər funksiya üzrə limiti, istifadəsi, qalanı; `globalPaused`, `unlimited`.
- `GET /admin/ai-usage` — bu gün/həftə/ay xərc, funksiyalar, müəllimlər, son 40 sorğu, gündəlik limit qeydi.
- `POST /admin/ai-usage/grants` — `{email, feature, amount, note}`; aylıq funksiyada yalnız cari ay, ümumidə daimi (`ai_quota_grants`).

### Sayt

Hər AI düyməsinin yanında qalan say; limit bitəndə düymə bağlanır və izah yazılır. Açıq sual artıq
avtomatik yoxlanmır — yalnız "AI ilə yoxla" basılanda. Kart limiti bitəndə şəkil AI-a getmir, cavablar əllə
qeyd olunur; "Kartı əllə daxil et" düyməsi də var. Şəkillər 1600 px / JPEG 80%. Admin: `/admin/ai-xerci`.

---

## 8. Hazır nəticələri daxil etmək (24.12.2026)

Vərəqləri özü yoxlayan müəllim sinfin nəticəsini birbaşa yazır (sayt: Nəticələr → «Hazır nəticələri daxil et»).
Migration yoxdur.

- `POST /ksq/results` və `/ksq/results/bulk`: yeni istəyə bağlı `sehv: number[]` — səhv qapalı sualların nömrələri
  (`[]` — səhvi yoxdur). Göndəriləndə **açar tələb olunmur**, `cavablar` boş olmalıdır; bal serverdə hesablanır.
- Belə nəticədə `cavablar` boş siyahıdır — hazır nəticənin əlaməti budur; düz/səhv `sehv`-dən götürülür.
  `sehv` olmadan boş `cavablar` 400 qaytarır (köhnə tətbiq hazır nəticəni 0 balla əvəz etməsin).
- `POST /ksq/ai/class-results`: `images[]`, `closedCount`, `openCount` — sinif siyahısını şəkildən oxuyur, saxlamır.
  Limit: `AiLimits:ClassResultsPerMonth` (default 20, `classResults`), paneldən dəyişmir, əlavə vermək olar.
