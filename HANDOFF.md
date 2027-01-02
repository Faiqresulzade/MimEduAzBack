# MIMEDU.AZ — növbəti sessiya üçün tam vəziyyət

Yenilənmə: 12.12.2026. Bu fayl əvvəlki uzun Claude sessiyasının yekunudur: nə edilib, harada durur,
nə gözləyir. **Şifrə, açar, token bu faylda yoxdur** — onlar yalnız Render env-də və lokal
`dotnet user-secrets`-dədir. İstifadəçi ilə Azərbaycan dilində danışılır; suallar klikləniləcək
variantlarla (AskUserQuestion) verilməlidir — istifadəçi bunu açıq istəyib.

---

## 0. İlk növbədə oxu — açıq qərar və təcili problemlər

### 0.1 Yüklənmiş fayllar itir (yeni fayllar üçün həll olunub)

> **20.12.2026:** yeni yüklənən fayllar deploy və restartdan sonra qalır (canlıda yoxlanılıb). Noyabra qədərki
> fayllar isə itib. Moderasiyada belə material "faylı serverdə yoxdur" kimi göstərilir və təsdiqlənmir
> (`GET /admin/resources/{id}/file-info`); faylı olmayan ödənişli material səbətə əlavə olunmur, endirmə 404 qaytarır.
> Aşağıdakı mətn tarixçə üçün saxlanılır.

- **Səbəb:** backend Render-dədir (Docker, pulsuz plan). Konteynerin diski hər deploy/restart-da
  silinir; pulsuz plan 15 dəq. boş qalanda yatır və yenidən başlayır. Fayllar əvvəllər
  `wwwroot/uploads/...` altında saxlanırdı → hamısı itdi.
- **Prod vəziyyəti (30.11.2026 sorğusu, yalnız oxuma):** 32 fayllı materialın **hamısının** faylı yoxdur
  (bazada qeyd var, `/uploads/...` 404 verir). 10-u təsdiqlənmiş (ən çox endirilənlər: Nigar Əliyeva — 2
  material/740 endirmə, Aysel Hüseynova 401, Elvin Məmmədov 197, Rəşad Quliyev 193, Suqra Kərimova 80,
  "chemical" 72, Platforma Admini 63, Məhərrəmova Günay 52), 20-si moderasiya gözləyir, 2-si rədd edilib.
  3 link-resursa (video/xarici link) toxunulmayıb. 1 sınaq sualının şəkli də itib.
- **Kodda hazır olan həll:** `SupabaseFileStorageService` (bax bölmə 3.1). Render-də
  `SupabaseStorage__ServiceKey` qoyulanda avtomatik işə düşür. **Açar qoyulmayana qədər yeni yüklənən
  fayllar da itir.**
- **Problem:** istifadəçi **Supabase hesabına girişi itirib** (layihə `jaeqhfnbzfjapkyvfnpt` işləyir,
  baza işləyir, amma panelə girə bilmir → `service_role` açarını götürə bilmir).
- **İstifadəçiyə təklif olunan iki yol (cavab gözlənilir):**
  1. Hesabı bərpa etmək: https://supabase.com/dashboard/sign-in → "Continue with GitHub" (GitHub
     istifadəçisi `Faiqresulzade`), alınmasa "Forgot password" (istifadəçinin e-poçtları), alınmasa
     support@supabase.com + layihə kodu.
  2. **Faylları Postgres-in özündə saxlamaq** (tövsiyə edildi — dərhal işləyir, açar lazım deyil):
     yeni `DatabaseFileStorageService : IFileStorageService`, yeni cədvəl (məs. `stored_files`: `Path`
     PK/unikal, `Content bytea`, `ContentType`, `Size`, `CreatedAt`), DI-də seçim (Supabase açarı varsa
     Supabase, yoxdursa production-da DB, development-də lokal disk). Baza ölçüsü 76 MB, Supabase pulsuz
     limiti 500 MB; fayl limiti 25 MB. `FilesController` (`/uploads/{**path}`) dəyişmədən işləyəcək,
     çünki `IFileStorageService.GetAsync`-dən oxuyur. Böyük faylı yaddaşa tam yükləməmək üçün oxumada
     diqqət (Render pulsuz planında 512 MB RAM).
- Həll işə düşəndən sonra: müəllimlərə materiallarını **yenidən yükləmələrini** bildirmək.
- Faydalı yoxlama sorğusu (baza bağlantısı ilə, yalnız oxuma): fayllı resurslar
  `select u."FullName", r."Status", count(*) from resources r join users u on u."Id"=r."AuthorId" where r."FilePath" is not null group by 1,2;`
  Lokal maşında `psql` yoxdur — `docker exec ... mimedu-postgres psql "host=... sslmode=require"` ilə işlədilib.

### 0.2 Mobil tətbiq hibrid formatda çökür

Tətbiqin Play-dəki köhnə versiyası naməlum təlim formatını (`Hybrid`) görəndə təlimlər ekranında çökür
(`formatTones[format]` undefined → `tone.bg`). Düzəliş `MimEduAzMobile`-də commit olunub (`6b5f338`), amma
**Play-ə yeni versiya çıxmayıb**. Yeni versiyaya qədər saytda **hibrid təlim yaratmamaq** lazımdır.

**22.12: saytdakı bütün yeniliklər mobilə köçürüldü** (kod `MimEduAzMobile` `main`-dədir, Play-ə hələ çıxmayıb).
**1.1.0 (22.12, `7be8f6e`)**: Drive videolarına giriş kartı, açıq suallar, yekun imtahan kartı; `APP_VERSION_CODE=9`, növbəti yığma 10. GitHub Action hesabın Actions büdcəsi dolduğu üçün başlamır («Actions budget is preventing further use»); açarsız da AAB yığır, onu lokal upload açarı ilə imzalamaq lazımdır.
Proqramçı: `git pull`, `npm install` (yeni paket `jszip`), `.\build-aab.ps1`, real telefonda yoxlama, Play Console-da
Data safety formasını `play-store/app-content.md` ilə yeniləmək. Play-dəki köhnə versiyada **qeydiyyat işləmir**
(`acceptTerms` göndərilmir) — yeni versiya düzəldir.

### 0.3 Təhlükəsizlik

- Supabase baza şifrəsi çatda bir neçə dəfə açıq paylaşılıb və **dəyişdirilməyib**. Panel bərpa olunanda:
  Project Settings → Database → Reset database password, sonra Render-də
  `ConnectionStrings__DefaultConnection` yenilənməli.
- OpenRouter açarı da çatda paylaşılıb (yalnız lokal user-secrets-də saxlanılıb) — dəyişdirilməsi tövsiyə olunub.
- Heç bir açarı git-ə yazma, çata çıxarma. İstifadəçinin e-poçtları məxfidir.

### 0.4 KSQ-ni "bir-bir eyni" etmək

İstifadəçi KSQ alətinin claude.ai artifaktdakı versiya ilə **eyni** olmasını istəyir:
`https://claude.ai/artifact/K1XPBNwQDKejzvyUXp1tnu`. Link nə Claude Docs alətləri (access deny), nə web-fetch
(yalnız "Claude Artifact" sarğı mətni gəlir — JS ilə render olunur) ilə açılmır. **İstifadəçidən artifaktın
kodunu istəmək lazımdır** (artifaktda Copy code → çata yapışdırmaq və ya .html fayl kimi Downloads-a
saxlayıb adını vermək). Kod gələndən sonra mövcud KSQ ilə müqayisə edib UI/məntiqi eyniləşdirmək.

---

## 1. Layihə xəritəsi

| Repo | Yol | Stack | Deploy |
|---|---|---|---|
| Backend | `C:\Users\Honor\Desktop\MimEduAz` | .NET 8, EF Core, PostgreSQL (Supabase), QuestPDF, FluentValidation | Render (Docker), `https://mimeduazback.onrender.com` |
| Sayt | `C:\Users\Honor\Desktop\MimEduAzWeb` | React + Vite + TypeScript + Tailwind | Cloudflare Workers static assets (`wrangler.jsonc`, `dist`), domen `mimedu.az` |
| Mobil | `C:\Users\Honor\Desktop\MimEduAzMobile` | React Native 0.86 | Google Play (`az.mimedu.app`), `build-aab.ps1` |

- Git: hamısı `main` budağı. Sayt **iki remote-a** push olunur: `git push origin main && git push cf main`.
  Backend və mobil yalnız `origin`. İstifadəçi "commit push hər ikisi" deyib — dəyişiklikdən sonra commit + push
  gözlənilir. Commit mesajının sonunda `Co-Authored-By` sətri.
- Backend arxitekturası: `Domain` → `Application` (servislər, validatorlar, options, interfeyslər) →
  `Contracts` (DTO-lar) → `Infrastructure` (EF, storage, AI, ödəniş, sertifikat) → `Api` (controllers, Program.cs).
  Xətalar `AppException` alt sinifləri (`NotFoundException`, `ValidationFailedException`, `ConflictException`...).
- **EF migration-lar startup-da avtomatik tətbiq olunur** (hər mühitdə, prod daxil) — deploy = migration.
  Yalnız əlavə (additive) migration yazmağa çalış. Seed data yalnız Development-da.
- Audit log: hər sorğu `request_logs` cədvəlinə yazılır (multipart gövdəsi yazılmır). Analitika üçün istifadə olunub.
- Sayt API ünvanı: `VITE_API_ORIGIN` (default `http://localhost:5297`); fayl linkləri `fileUrl()` ilə
  (`src/api/client.ts`) API origin-ə bağlanır.
- Sayt mobil görünüşü: `lg`-dən kiçik ekranda header/footer gizlidir (`AppShell.tsx`), əvəzində
  `MobileAppBar` + `BottomTabBar`. Footer məlumatları mobildə görünmür — ona görə hüquqi linklər
  Profil səhifəsinə ("Hüquqi" menyusu) və rekvizitlər Haqqımızda səhifəsinə əlavə edilib.

## 2. Lokal işə salma və testlər

```bash
# Docker Desktop açıq olmalıdır (lazım olsa: Start-Process "C:\Program Files\Docker\Docker\Docker Desktop.exe")
docker compose up -d                       # Postgres 16, port 5434, baza mimedu_dev
ASPNETCORE_ENVIRONMENT=Development dotnet run --project src/MimeduAz.Api --no-launch-profile --urls http://localhost:5297
```

- Seed istifadəçilər (yalnız lokal): `admin@mimedu.az / Admin123!`, `nigar@mimedu.az / Teacher123!`,
  `sevinc@mimedu.az / Student123!`.
- Unit testlər: `dotnet test tests/MimeduAz.Tests` → **162 keçir**.
- E2E skriptlər (API işləyərkən, `scripts/`):
  - `files-and-trainings-test.mjs` → 26/26 (yükləmə, moderasiyada açma, /uploads, hibrid, poster, sertifikat;
    `MIMEDU_CERT_OUT=yol` verilsə sertifikat PNG-ni yazır)
  - `payment-test.mjs` → 26/26
  - `ksq-test.mjs` → 43/43 (şəkil arqumentləri ilə real kart oxuma da sınanır; OpenRouter açarı lazımdır)
  - Köhnə `admin-and-purchases-test.mjs`, `exam-test.mjs`, `link-and-certificate-test.mjs` ödənişli alışı
    "demo checkout" ilə edirdi — demo checkout silindiyi üçün **alış addımında uğursuz olur** (yenilənməyib).
- Sayt: `npm run build` (və ya `npx tsc -b`). Mobil: `npx tsc --noEmit`.
- Lokal sirr: `dotnet user-secrets` (proyekt `src/MimeduAz.Api`) — yalnız `OpenRouter:ApiKey` var.
- Maşında Python yoxdur (yalnız Store stub). Node var. `sharp` sayt reposunun `node_modules`-undadır
  (loqo kəsmək üçün istifadə olunub).
- **Redaktə qeydi:** saytın bəzi faylları CRLF-dir. Bash heredoc içində uzun JS/TS mətnləri pozulurdu —
  uzun redaktələr üçün Write aləti ilə `%TEMP%\mimedu-scripts\*.cjs` node skripti yazıb işlətmək və ya Edit
  alətindən istifadə etmək daha etibarlıdır.

## 3. Bu sessiyada edilənlər (xronoloji, ətraflı)

### 3.1 Fayl saxlama, moderasiya, hibrid, poster, sertifikat loqosu (backend `abf47bb`, sayt `7663859`, mobil `6b5f338`)

Ətraflı: `CHANGELOG_FILES_AND_TRAININGS.md`.

**Fayl saxlama**
- `Infrastructure/Storage/SupabaseFileStorageService.cs` — Supabase Storage REST API (service_role ilə):
  POST `/storage/v1/object/{bucket}/{key}` (yükləmə), GET (oxuma, stream cavabla birlikdə dispose olunur),
  DELETE `/storage/v1/object/{bucket}` `{prefixes:[key]}`; 404/400 → `FileNotFoundException`.
  `EnsureBucketAsync` — bucket yoxdursa **private** yaradır (Program.cs-də migration-dan sonra çağırılır).
- `Application/Common/Options/SupabaseStorageOptions.cs` — `SupabaseStorage` bölməsi: `Url`
  (appsettings-də `https://jaeqhfnbzfjapkyvfnpt.supabase.co`), `ServiceKey` (boş — env-dən), `Bucket`
  (`mimedu-files`), `TimeoutSeconds`.
- `Infrastructure/DependencyInjection.cs` — `ServiceKey` varsa Supabase, yoxdursa `LocalFileStorageService`.
- `Infrastructure/Storage/StorageKeys.cs` — açar formatı `{qovluq}/{guid}-{ASCII ad}` (ə→e, ş→sh, ç→ch, ğ→g,
  ı→i, ö→o, ü→u; digərləri `_`); `Normalize` `..` və boş yolu rədd edir; `ContentType` xəritəsi.
  Lokal storage da bunu istifadə edir. Orijinal fayl adı bazada ayrıca (`OriginalFileName`) qalır.
- `Api/Controllers/FilesController.cs` — `GET /uploads/{**path}` faylı storage-dən verir (köhnə statik
  ünvanlar dəyişməyib), `Cache-Control: public, max-age=31536000, immutable`, yoxdursa 404.
  `UseStaticFiles()` hələ də var (lokal rejimdə əvvəl o cavab verir).
- Qeyd: ödənişli resursun faylı da `/uploads/...` ünvanında açıqdır (GUID-li yol yalnız alana verilir) —
  bu əvvəldən belə idi; gələcəkdə imzalı/müddətli link və ya auth-lu endpoint düşünülə bilər.

**Moderasiyada faylı görmək**
- `GET /api/v1/admin/resources/{id}/file` (yalnız Admin, istənilən status) — PDF `inline`, digərləri
  `attachment`, `Cache-Control: no-store`. Servis: `AdminService.GetResourceFileAsync` → `StoredFile`
  (`Application/Common/Interfaces/IFileStorageService.cs`-də record). Fayl yoxdursa aydın 404 mesajı.
- Sayt: `ModerationTab.tsx` — "Faylı aç" (PDF yeni tabda blob kimi) / "Faylı endir" (DOCX/PPTX);
  `adminApi.resourceFile`.

**Endirmə düyməsi (mobil brauzerdə açılmırdı)**
- `src/hooks/useDownload.ts` — tab klik anında açılır, URL cavab gələndə tabın özünə yazılır (əvvəl
  `window.open` `await`-dən sonra çağırılırdı və mobil brauzerlər popup kimi bloklayırdı). Yol `encodeURI` olunur.

**Hibrid format**
- `Domain/Enums/TrainingFormat.cs` — `Hybrid = 3` (bazada string kimi saxlanılır, migration lazım olmadı).
  Yer limiti yalnız `Live`-da qalır (hibriddə null). Admin icmalında hibrid "canlı" sayına daxildir.
- İstifadəçi qərarı: hibrid **yalnız etiket**dir (ünvan/link sahəsi yoxdur).
- Sayt: `types/index.ts`, `lib/format.ts` (label "Hibrid", rəng `paid`), admin formaları.
- Mobil: `types`, `lib/format.ts`, `components/ui/Badge.tsx` (naməlum format üçün fallback), `TrainingsScreen`.

**Təlim posteri (istəyə bağlı)**
- `Training.PosterPath` (migration `20261130171644_AddTrainingPoster`, yalnız sütun əlavəsi, max 500).
- `POST /api/v1/trainings/{id}/poster` (multipart `file`, Admin; jpg/jpeg/png/webp, maks. 5 MB —
  `FileStorageOptions.MaxImageSizeBytes`), `DELETE /api/v1/trainings/{id}/poster`. Köhnə poster faylı
  silinir; təlim silinəndə də. Qovluq `uploads/trainings`.
- DTO-larda `PosterUrl` (`TrainingDto`, `TrainingDetailDto`; nisbi yol, yoxdursa null).
- Sayt: `TrainingCard.tsx` (kartda `object-contain`, h-56), `TrainingDetailPage.tsx`, admin tabında
  poster yüklə/dəyiş/sil.
- **Saytda yeni təlim yaratma forması yox idi** — `components/workspace/admin/NewTrainingForm.tsx` əlavə
  edildi ("+ Yeni təlim": ad, təsvir, format, meta etiket, qiymət, saat, yer sayı, proqram maddələri, poster).
  Dərslər bu formada yoxdur (API-də `POST /trainings/{id}/lessons` var, saytda UI yoxdur).

**Sertifikat loqosu**
- `Infrastructure/Certificates/Assets/logo-mark.png` (EmbeddedResource), `CertificateDocumentService` —
  `Certificate:LogoPath` boşdursa daxili loqo, hündürlük 72. Nəticə gözlə yoxlanılıb (yaxşı görünür).

**Geri qaytarma qeydi**
- `src/components/legal/RefundContactNote.tsx` — "Alışı geri qaytarmaq üçün bizimlə əlaqə saxlayın:
  e-poçt / telefon, sifariş nömrəsi və səbəb". Məxfilik siyasəti (bölmə 9), İstifadə şərtləri (bölmə 7),
  Geri qaytarma səhifəsinin başında.
- Profil səhifəsində (mobil) "Hüquqi" menyusu — `LEGAL_LINKS`.

### 3.2 Bankın səsli mesajı və loqo (sayt `e89d840`, `fd99532`, `18dd991`; backend `1fe7e3b`, `3caf79a`)

İstifadəçi bankdan (ABB/AzeriCard yoxlaması) gələn WhatsApp səsli mesajını göndərdi (OpenRouter
`google/gemini-2.5-flash` ilə transkripsiya edildi). Tələblər və edilənlər:
- **Haqqımızda** (`src/pages/AboutPage.tsx`): loqo + "MIMEDU.AZ — Müəllimlərin İnkişaf Mərkəzi (MİM)";
  "Ödənişi kim edir?" bölməsi (qeydiyyatlı istifadəçi özü — müəllim və ya tələbə; təlim, ödənişli material,
  ödənişli sınaq; qeydiyyat pulsuzdur, abunə yoxdur); "Rekvizitlər və əlaqə" (`SellerDetails`).
  İstifadəçinin istəyi ilə "ofisimiz yoxdur, ünvan VÖEN üzrədir" cümləsi **silindi**.
- **Yalnız ölkədaxili kartlar:** `CARD_ACCEPTANCE_NOTE` — Haqqımızda, səbət, İstifadə şərtləri, Ödəniş təhlükəsizliyi.
- Ünvan VÖEN formatında: "Bakı şəhəri, Xətai rayonu, Lütfi Zadə küçəsi 24".
- Əlaqə e-poçtu dəyişdi: **`muelliminkisafi@gmail.com`** (sayt `src/data/legal.ts` `SUPPORT_EMAIL` +
  backend `Seller:Email`).
- **Loqo** (MİM — kitab + M): `public/logo.png` (tam, mətnli), `public/logo-mark.png` (nişan),
  `public/favicon.png`, `public/apple-touch-icon.png`; header/footer-də nişan, `index.html` favicon və
  `og:image`. Köhnə `favicon.svg` faylı qalıb (istifadə olunmur).
- Telefon: +994 55 861 60 88 (bank "korporativ nömrə" deyir — istifadəçi başqa nömrə verməyib).

### 3.3 AzeriCard ödənişi və bank uyğunluğu (backend `8c1da15`, sayt `f427c67`)

Ətraflı: `CHANGELOG_PAYMENTS.md`. Qısaca:
- Əvvəl "demo checkout" ödənişli sifarişi dərhal `Paid` edirdi (pulsuz alış boşluğu) — bağlandı.
- Hosted redirect (TRTYPE=1), RSA-SHA256 P_SIGN, callback imza/məbləğ/terminal/valyuta/INT_REF unikallığı
  yoxlaması, TRTYPE=21 tamamlama, 90 status, 22 qaytarma, `PaymentStatusWorker`, `payment_logs`.
- `Payment:Enabled=false` — terminal gələnə qədər ödənişli checkout **409** "Kartla ödəniş tezliklə aktiv
  olacaq"; pulsuz məhsullar işləyir.
- Müəllif ödənişləri: IBAN + ad + FİN (`PayoutService`, minimum 20 ₼, admin "Müəllif ödənişləri" tabı).
- Hüquqi səhifələr: `/istifade-sertleri`, `/geri-qaytarma`, `/xidmetin-teqdimi`, `/odenis-tehlukesizliyi`,
  `/elaqe`, `/mexfilik`, `/odenis/ugurlu|ugursuz`. Qeydiyyatda şərtlərə razılıq məcburi.
- Uydurma rəylər və statistika silindi → `GET /api/v1/stats`.
- HSTS/CSP header-ləri (backend Program.cs, sayt `public/_headers`).
- Prod təmizliyi: 3 test resursu silindi, "testssa" sınağı Rejected (sertifikatlar qorunur).

### 3.4 Daha əvvəlki işlər (bu sessiyada)

- **KSQ cavab kartı yoxlama** (`/panel/ksq-yoxlama`, `CHANGELOG_KSQ.md`): açar, AI ilə kart oxuma
  (OpenRouter, model `anthropic/claude-haiku-5.5`, ehtiyat pulsuz nemotron), nəticələr + CSV, "Sərbəst"
  format, limit 20/dəq və 500/gün, şəkil heç yerdə saxlanılmır. Prod-da `OPENROUTER_API_KEY` Render-də
  qoyulmalıdır (yoxdursa 503).
- **Google ilə giriş** (`CHANGELOG_GOOGLE_AUTH.md`): ID token, mövcud hesabla avtomatik birləşmə, yeni
  istifadəçiyə hesab növü seçimi ("Müəlliməm" default). Render-də `GoogleAuth__ClientId` lazımdır.
- **Hesabın silinməsi** `DELETE /api/v1/auth/me` (Google Play tələbi).
- Analitika (noyabr): ~380 istifadəçi, girişlərin ~90%-i uğursuz (parol bərpası yoxdur), KSQ əsas cəlbedici
  alət (10 noyabra 41 müəllim ~968 kart), sessiya bitəndə KSQ 401-ləri.

## 4. Gözləyən işlər (prioritetlə)

1. **Fayl saxlama qərarı** (bölmə 0.1) — istifadəçinin cavabı ilə DB storage yazmaq və ya Supabase açarı.
2. **KSQ artifakt kodu** (0.4) — istifadəçidən istə.
3. **Mobil yeni versiya** Play-ə (0.2) — `APP_VERSION_CODE=4` artıq commit olunub (`64c107e`).
4. **AzeriCard terminalı** — ABB-dən test/prod terminal ID, onların public key-i; bizim açar cütü
   (`openssl genrsa ...`, `CHANGELOG_PAYMENTS.md` bölmə 3); sandbox yoxlama siyahısı (bölmə 4); sonra
   `Payment__Enabled=true`. Prod gateway domeni `public/_headers` `form-action`-a əlavə olunmalı.
5. **ABB-yə marketplace modeli** yazılı bildirilməli (başqa müəllimlərin materialı satılır, 70% onlara).
6. **Cloudflare**: Always Use HTTPS, TLS ≥ 1.2, Full (strict), `www.mimedu.az` DNS + 301.
7. Rəsmi **Visa/Mastercard** loqo faylları (indi mətn nişanları, `CardBrands.tsx`).
8. **Reklam (AdMob)** — yalnız məsləhət verildi: AdMob yalnız mobil tətbiq üçündür, sayt üçün AdSense
   lazımdır. Tövsiyə olunan yerlər: KSQ nəticə ekranı (banner) + limit dolanda rewarded (+N yoxlama),
   resurs siyahısında native (hər 8–10 elementdən bir), resurs səhifəsində "Endir"dən aşağıda banner,
   prompt/blog, sınaq nəticəsi, ana səhifədə 1 banner. **Qoyulmamalı:** səbət/ödəniş/hüquqi səhifələr,
   Haqqımızda, sınaq gedərkən, ödənişli təlim dərsləri, giriş, panellər; interstitial yox. İstifadəçi
   variant (tətbiq/sayt) və yerləri hələ seçməyib. `public/app-ads.txt` AdMob publisher ID ilə mövcuddur.
9. Köhnə 3 E2E skriptini yeni ödəniş axınına uyğunlaşdırmaq.
10. Əvvəl təklif edilib, cavabsız: parol bərpası (girişlərin 90%-i uğursuz), KSQ nəticələrinin avtomatik
    saxlanması, KSQ-də sessiya bitməsinin (401) düzəldilməsi, refresh token-in cookie-yə köçürülməsi
    (`api.mimedu.az` domeni lazımdır).
11. Yoxlanmalı mətnlər: iş saatları (`SUPPORT_HOURS` = "Bazar ertəsi – Cümə, 10:00–18:00" — fərziyyədir),
    ƏDV ifadəsi (neytral yazılıb, mühasiblə dəqiqləşdirilməli).
12. Prod-da 5 köhnə "demo" sifariş `Paid` qalıb (MIM-9995 daxil) — real ödəniş olmayıb.

## 5. Render env dəyişənləri (yalnız adlar)

| Dəyişən | Vəziyyət |
|---|---|
| `ConnectionStrings__DefaultConnection` | var (Supabase pooler; şifrə dəyişdirilməlidir) |
| `OPENROUTER_API_KEY` (və ya `OpenRouter__ApiKey`) | yoxlanmalı — KSQ üçün |
| `GoogleAuth__ClientId` | Google ilə giriş üçün |
| `SupabaseStorage__ServiceKey` | **yoxdur** — fayllar itir (bölmə 0.1) |
| `Seller__Email` | qoyulubsa `muelliminkisafi@gmail.com` olmalıdır (yoxdursa appsettings-dəki işləyir) |
| `AzeriCard__Terminal`, `AzeriCard__PrivateKeyPem`, `AzeriCard__GatewayPublicKeyPem`, `AzeriCard__GatewayUrl` | terminal gələndən sonra |
| `Payment__Enabled` | `false` (default) — sandbox testlərindən sonra `true` |

## 6. Rekvizitlər (saytda göstərilir, `src/data/legal.ts` + backend `Seller` bölməsi — ikisi eyni olmalıdır)

- Satıcı: Fərdi sahibkar Vəfa Kərimli Zeyqəm, VÖEN 4002166852
- Ünvan: Bakı şəhəri, Xətai rayonu, Lütfi Zadə küçəsi 24
- Telefon: +994 55 861 60 88 · E-poçt: muelliminkisafi@gmail.com
- Brend: MIMEDU.AZ — Müəllimlərin İnkişaf Mərkəzi (MİM); sertifikatda imza "VƏFA KƏRİMLİ, Müəllimlərin
  İnkişaf Mərkəzinin Direktoru".

## 7. Son commit-lər

| Repo | Commit | Məzmun |
|---|---|---|
| MimEduAz | `abf47bb` | Supabase storage, moderasiyada fayl, hibrid, poster, sertifikat loqosu |
| MimEduAz | `3caf79a`, `1fe7e3b` | Satıcı e-poçtu və ünvanı |
| MimEduAz | `8c1da15` | AzeriCard, müəllif ödənişləri, bank uyğunluğu |
| MimEduAzWeb | `7663859` | Hibrid, poster, yeni təlim forması, moderasiyada fayl, geri qaytarma qeydi, mobil hüquqi menyu |
| MimEduAzWeb | `18dd991`, `fd99532`, `e89d840` | E-poçt, Haqqımızda rekvizitləri, loqo |
| MimEduAzMobile | `6b5f338`, `64c107e` | Hibrid format düzəlişi, versiya kodu 4 |

## 8. Yeni kompüterdə qurulma

Git-də OLMAYAN və köhnə kompüterdən köçürülməli olanlar:

| Nə | Köhnə kompüterdə yeri | Yeni kompüterdə yeri |
|---|---|---|
| **Android imza açarı** (itsə Play-ə yeniləmə çıxmaq olmur) | `Desktop\MimEduAzMobile\android\app\mimedu-upload.keystore` (ehtiyat: `Desktop\MimEduAz-imza-acari-EHTIYAT\`) | eyni yol |
| Açarın parolları | `Desktop\MimEduAzMobile\android\keystore.properties` (ehtiyat qovluğunda da var) | `MimEduAzMobile\android\keystore.properties` |
| OpenRouter açarı (KSQ lokal test) | `dotnet user-secrets` | `dotnet user-secrets set "OpenRouter:ApiKey" "<açar>" --project src/MimeduAz.Api` |
| `.env` faylları (yalnız API ünvanı, sirr yoxdur) | sayt və mobil kökündə | `.env.example`-dan köçürüb doldurmaq |

Quraşdırılmalı: Git, Node 24, .NET 8 SDK (layihə net8.0; maşında 11 da işləyir), `dotnet tool install -g dotnet-ef --version 8.0.8`,
Docker Desktop, GitHub CLI (`gh auth login`), mobil üçün Android Studio + SDK + JDK 17. Klonlama:

```bash
git clone https://github.com/Faiqresulzade/MimEduAz.git
git clone https://github.com/Faiqresulzade/MimEduAzWeb.git
cd MimEduAzWeb && git remote add cf https://github.com/Faiqresulzade/mimeduazwebs.git && npm install && cd ..
git clone https://github.com/Faiqresulzade/MimEduAzMobile.git && cd MimEduAzMobile && npm install
```

Üç qovluq yan-yana olmalıdır (skriptlər `../MimEduAzWeb` kimi nisbi yollar işlədir).

## 9. 18–20 dekabr 2026 dəyişiklikləri

Backend:
- **Təlim arxivi** (`TrainingArchive` migration): `POST/DELETE /trainings/{id}/archive`; qeydiyyatlar: `GET /trainings/{id}/enrollments`, `DELETE /trainings/{id}/enrollments/{enrollmentId}` (Admin).
- **Resurs silmə**: `DELETE /resources/{id}` — müəllif və ya Admin. Satışı/imtahan nəticəsi varsa `ResourceStatus.Removed` olur (kataloqdan çıxır, alanlarda qalır), yoxdursa tam silinir. Migration yoxdur (status mətn kimi saxlanılır).
- **Təlim tarixləri** (`TrainingDates` migration): `StartDate`, `EndDate` (`date`, null ola bilər).
- `GET /stats` → `trainingCount` arxivdəkiləri saymır.
- **Əlaqə nömrəsi**: təlim səbətə atılanda sayt nömrəni məcburi istəyir (`users.PhoneNumber`, migration yoxdur). Server məcbur etmir — köhnə mobil tətbiqdə nömrə sahəsi yoxdur. Admin → Təlimlər → Qeydiyyatlar: nömrələr və «Səbətində olanlar». Ödəniş yalnız saytda olur; kənar forma/link bilərəkdən qoyulmayıb (istifadəçinin qərarı, bank yoxlaması).
- **Ana səhifə statistikası**: «80% müəllif payı» kartı çıxarıldı (istifadəçinin qərarı); yerinə müvəqqəti satışdakı qovluq sayı göstərilir. Bazadakı 21 sertifikat proqramçının test sertifikatlarıdır; sertifikat bölməsi yenidən qurulacaq (admin siyahısı yoxdur, test sertifikatlarının ləğvi istifadəçinin razılığı ilə), sonra «Verilmiş sertifikat» kartı qayıdacaq. Əl ilə sertifikat indi e-poçt üzrə verilir (eyni adlı hesablar qarışmasın), eyni təlimə təkrar sertifikat bloklanır. 80% məlumatı müəllif səhifələrində qalır.
- **Mobil alt menyu bütün səhifələrdədir** (`sectionOf` aktiv bölməni yoldan tapır); yalnız `noBack` (gedən sınaq) səhifəsində gizlənir. Səbəb: daxili səhifədən ana səhifəyə qayıtmaq olmurdu.
- **Posterlər serverdə sıxılır** (`IPosterImageProcessor`, SkiaSharp): təlim və qovluq posteri yüklənəndə uzun tərəfi ≤1200 px WEBP olur (iPhone brauzeri sıxmırdı, 1,9 MB PNG düşürdü). `PosterBackfillWorker` başlanğıcda .webp olmayan köhnə posterləri çevirir. API hər cavabda `X-Build: <commit>` göndərir — Render-də hansı versiyanın canlı olduğunu yoxlamaq üçün. Diqqət: Supabase saxlaması `SaveAsync`-dən sonra axını bağlayır, sonra `.Length` oxumaq olmaz. Saytda `index.html` API-yə preconnect edir və yadda qalan ilk posteri JS-dən əvvəl preload edir.
- **Qovluğa kim qoşula bilər** (`FolderTeacherRules`, migration `TeacherVideoCheck`): diplomu admin təsdiqləyib + video zəng qeyd olunub (`VideoCheckedAt`) + təsdiqlənmiş fənni qovluğun fənni ilə eynidir (`Subject` + adminin əlavə etdiyi `ExtraSubjects`). Səbətdə, checkout-da, əl ilə giriş verəndə və hər açılışda yoxlanılır; təsdiq və ya zəng qeydi ləğv olunsa saytda giriş dərhal bağlanır, adminə «Drive-dan çıxarın» gedir. Satış üçün video zəng tələb olunmur. Drive/Gmail/WhatsApp qoşulma qaydası və video təlimat yalnız yoxlamadan keçmiş (`eligibility: Ok`) müəllimə göstərilir; digərləri yalnız öz növbəti addımını görür (istifadəçinin qərarı).
- **Müəllim qovluqları** (`TeacherFolders` migration: `teacher_folders`, `folder_memberships`): Drive qovluğuna müddətli giriş, ümumi səbət və ödənişlə satılır (`CatalogItemType.Folder`). Avtomatik ödəniş YOXDUR — hər alış `DurationDays` qədər uzadır, qaytarma həmin günləri geri alır. Platformanın öz məhsuludur (müəllif payı 0). Drive linki və `ContactPhone` yalnız aktiv üzvə qayıdır; WhatsApp qrupunun linki bilərəkdən paylaşılmır (istifadəçinin qərarı) — müəllim hazır mesajla həmin nömrəyə yazır, köməkçi onu siyahı ilə tutuşdurub əlavə edir (`GroupUrl` sütunu istifadəsiz qalıb, migration `FolderContactPhone`); nömrəsiz alınmır. Drive-da icazəni admin əl ilə verir/alır: ödəniş və müddət bitməsi adminə bildiriş yaradır (`FolderExpiryWorker`, saatda bir; bitməyə 3 gün qalmış müəllimə xatırlatma). Müəllim ödənişdən sonra Gmail-ini ayrıca yazır (saytdakı e-poçtla eyni olmaya bilər), onda adminə «Drive girişi verin» bildirişi gedir. `GuideVideoUrl` — video təlimat (`FolderGuideVideo` migration). Google Forms paralel qalır: oradan gələnlərə admin saytdakı e-poçta görə əl ilə giriş verir.
- **Sayt bildirişləri** (`UserNotifications` migration: `user_notifications`): `db.AddNotification(...)` əməliyyatla birlikdə yazır. Hadisələr: material/sınaq təsdiqi və rəddi, adminin sildiyi material, müəllim təsdiqi, ödəniş, admin mesajı; adminə — baxılmalı yeni iş. Migration faylı itdiyi üçün rədd edilmiş materialların müəlliflərinə də bildiriş yazıb. Təsdiqsiz müəllimin ödənişli materialını/sınağını admin təsdiqləyə bilmir (409) — əvvəl «Sənəd istə».
- **Müəllim təsdiqi** (bank tələbi, `TeacherVerification` migration: `teacher_verifications` cədvəli, `users.TeacherVerifiedAt`): ödənişli resurs/sınaq yaratmaq üçün ixtisas təsdiqi lazımdır (Admin istisna; pulsuz material sərbəstdir, əvvəlki ödənişli materiallar dəyişmir). Müəllim sənəd göndərir → admin təsdiq/rədd edir → **sənəd saxlamadan silinir**, yalnız nəticə və tarix qalır. Sənəd `private/verifications/` altındadır: `/uploads/...` ilə açılmır, yalnız `GET /admin/verifications/{id}/file`. Hesab silinəndə müraciət də silinir.

Sayt:
- Əsas rəng posterdəki və loqodakı göydür: `#014572` (`tailwind.config.js`). Ad "mimedu.az"; hüquqi səhifələrdə və ödənişdə `MERCHANT_NAME` = "MIMEDU.AZ" qalır (bank sənədləri).
- Ana səhifə: `PosterCarousel` (aktiv, bitməmiş, posteri olan ən yeni 5 təlim; 4 saniyə), `Testimonials` (`src/data/testimonials.ts`), `InstagramBand`; `WhatsAppButton` yalnız açıq səhifələrdə. Keçidlər: `src/data/social.ts`.
- **Qiymət limiti** (yalnız yeni materiallar): min 0,50 ₼; Test/KSQ və iş vərəqi 1,50; təqdimat 3; metodik vəsait və video 5. Backend `ResourcePriceLimits`, sayt `RESOURCE_PRICE_MAX` — birlikdə dəyişdirilir.
- Yükləmə: 22 məktəb fənni + "Digər" (`SUBJECTS`, `SubjectSelect`); fənn və sinif əvvəlcədən seçilmir. Kataloq filtrində yalnız materialı olan fənlər çıxır.
- **Bildirişlər**: `/bildirisler`, başlıqda `NotificationBell` (2 dəqiqədən bir yoxlanır), Moderasiyada `SellerCheck`, İstifadəçilərdə axtarış və «Mesaj yaz».
- **Müəllim qovluqları**: `/qovluqlar`, `/qovluqlar/:id`, `/panel/qovluqlarim`, `/admin/qovluqlar`; ana səhifədə təlim posterlərindən sonra `FoldersSection` sürüşən posterləri (`FolderPoster` migration; posteri olmayan qovluq üçün `FolderCover` üzlüyü çəkilir; satışda qovluq yoxdursa görünmür). Telefonun alt menyusunda «Sınaqlar» yerinə «Qovluqlar» durur; bütün bölmələr ana səhifədəki `homeSections` kartlarındadır.
- **Müəllim təsdiqi**: `/panel/tesdiq` (müəllim), `/admin/muellim-tesdiqi` (admin), `VerifiedBadge` nişanı; `useSellerState` + `SellerGate` ödənişli satışı təsdiqsiz bağlayır.
- Ana səhifə: təlimlər yüklənənə qədər `PosterPlaceholder` durur, sonuncu posterlər `localStorage`-də (`mimedu.home.posters`) saxlanılır — köhnə düzülüş gözə görünmür.
- `formatDate` ay adlarını özü yazır (Chrome-da `az` dili yoxdur, "2026 M12 20" çıxırdı).
- Poster yüklənəndə brauzerdə kiçildilir (`src/lib/posterImage.ts`, maks. 1500 px, WEBP/JPEG).

- **Müəllim Drive-ı görmür** (30.12, migration yoxdur): qovluq səhifəsində Drive düyməsi, Gmail xanası və Drive qaydası yoxdur, `FolderDto.DriveUrl` müəllimə null gedir. Sənədlər yalnız saytdan izlə endirilir (Drive-dan götürülən faylda iz olmur). WhatsApp mesajında saytdakı e-poçt yazılır. Aşağıdakı köhnə Drive/Gmail qeydlərini bu əvəz edir.
- **Qovluq sənədləri saytda + gizli iz** (20.12): ətraflı `CHANGELOG_FOLDER_LIBRARY.md`. Drive xidmət hesabı ilə oxunur (`GoogleDrive__ServiceAccountJson` Render env-də olmalıdır), hər endirmədə müəllimin izi; admin yayılmış faylı yükləyib sahibini tapır. Müəllimlərin birbaşa Drive girişi hələ açıqdır — istifadəçi əvvəl sayt variantını yoxlayıb sonra bağlayacaq. 21.12: Word/PowerPoint-ə də çapda qalan kod əlavə olundu (Word footer-də kilidli, PPT slayd küncündə), PDF-də sol kənarda ikinci kod.

- **Şifrəni dəyiş** (22.12): `POST /auth/change-password`, saytda `/sifre` (Profil → «Şifrəni dəyiş»). Köhnə şifrə tələb olunur, digər sessiyalar bağlanır. Migration yoxdur. Google ilə açılmış hesabın şifrəsi yoxdur — 400.

- **AI xərci mobil menyuda** (22.12): `/admin/ai-xerci` telefondakı admin menyusunda yox idi (`PanelMenu.tsx`), əlavə olundu. Yeni admin tabı həm `AdminPanelPage.tsx`, həm `PanelMenu.tsx`-ə yazılmalıdır.

- **AI limitləri paneldən və aylıq xərc həddi** (22.12, migration `AiSettings`: `ai_settings`, tək sətir, null = konfiqurasiyadakı dəyər): `PUT /admin/ai-usage/limits`. Hədd bütün sayt üzrədir (default 10 $, `AiLimits:MonthlyBudgetUsd`), 80%-də və dolanda adminə sayt bildirişi (ayda bir dəfə), dolanda AI növbəti ayın 1-nə (Bakı vaxtı) qədər hamı üçün, admin daxil, dayanır. Kvota cavabında `budgetPaused` (`globalPaused` da true olur — köhnə tətbiq üçün).
- **Şifrənin bərpası** (22.12, migration yoxdur): `/sifre-unutdum` → `POST /auth/forgot-password`; `Email__*` qurulubsa 1 saatlıq link gedir, qurulmayıbsa WhatsApp/e-poçt ilə dəstəyə yönləndirir. Admin → İstifadəçilər → «Şifrə linki» (`POST /admin/users/{id}/password-reset`, 24 saat, admin hesabı üçün yox). Link `/sifre-berpa#KOD`; kod SecurityStamp + şifrə hash-i ilə HMAC imzalıdır, ona görə birdəfəlikdir. `Jwt__SecretKey` dəyişsə açıq linklər etibarsız olur.
- Canlıda `GoogleAuth__ClientId` boşdur (22.12-də yoxlanıb): Google ilə giriş düyməsi görünmür.

- **Sınaq sifarişini silmək** (22.12, migration yoxdur): prod-dakı köhnə demo sifarişləri istifadəçi özü silir — Satış və komissiya → «Sil» (`DELETE /admin/orders/{id}/demo`, yalnız `Order.IsDemo`: Paid, məbləğ > 0, PaymentNumber/Rrn/IntRef boş). Bazada `Cancelled` + `Order.DemoMarker` kimi qalır, admin siyahısında gizlidir. «Ödənişli sifariş» yalnız məbləği 0-dan çox olanları sayır.
- **Vergi hesabı hələ yoxdur**: müəllif payı vergidən əvvəl göstərilir; dərəcələri istifadəçinin vergi məsləhətçisi təsdiqləyəndən sonra əlavə olunacaq.

**Sonraya saxlanılıb** (istifadəçi sayt işləri bitəndə xatırlatmağı istəyib): köməkçi (Əsrə xanım) üçün yalnız qovluqları və üzvləri görən ayrıca giriş.

- **Şagird hesabı** (22.12, migration `StudentVisibility`: `resources.VisibleToStudents` + `Pupil` rolu): qeydiyyatda «Müəlliməm»/«Şagirdəm». 22.12-dən «Şagirdəm» seçənlərə `Student` + `Pupil` verilir; cavablarda `Pupil` rol kimi yox, `isPupil` kimi gedir (köhnə tətbiqlər tanımır). Köhnə `Student` hesablarının çoxu müəllimdir — onlara məhdudiyyət **yoxdur**, çevirməyin. Qaydalar `PupilAccess.cs`-dədir: şagird təlim, qovluq, fayl görmür; sınaq (ödənişli də) və müəllifin şagirdlərə açdığı pulsuz video/linklər açıqdır. Xarici link default açıq, video default bağlı (`PUT /resources/{id}/student-visibility`). Yeni video/link yalnız pulsuzdur. Şagird «Müəllif ol» edə bilməz (403) — `PUT /admin/users/{id}/account-type` (Admin → İstifadəçilər → «Hesab növü»). Qeyd: pulsuz fayllar qonağa onsuz da açıqdır, hesabdan çıxan şagird onları görər.

- **Sınaqlar: sinif kodu və nəticələr** (22.12, migration `ExamClasses`: `exams.IsPrivate`, `exam_classes`, `exam_class_attempts`). Müəllim sınağı sinfə verir (`POST /exams/{id}/classes`), şagird saytda `/sinif/KOD` açıb **hesabsız**, yalnız adla işləyir (`ClassExamsController`; cəhdə giriş yalnız gizli `token` ilə). Cavablar gedişdə saxlanır (`PUT .../answers`), vaxtı bitən cəhd saxlanmış cavablarla qiymətləndirilir. `IsPrivate` sınaq moderasiyaya və kataloqa düşmür, statusu Pending qalır. `GET /exams/{id}/results` — hesabla və kodla işləyənlər birlikdə; `GET /exams/{id}/content` — suallar cavablarla (müəllif və admin moderasiyası). Şagird adları sorğu jurnalına yazılmır (`RequestLoggingMiddleware.IsClassExamData`) — belə qalsın.

- **Hazır sınağı öz sinfinə vermək** (22.12, migration `ExamClassOwner`: `exam_classes.OwnerId`; null — müəllifinindir): istənilən müəllim başqasının **təsdiqlənmiş pulsuz** sınağını «Sinfimə ver» ilə öz sinfinə verir (`POST /exams/{id}/classes`), siyahısı — `GET /exams/assigned`. Sinfi və şagirdlərin nəticəsini **yalnız sinfi yaradan** görür, müəllif və admin görmür (`MyClasses`, `RequireClassOwner`); hesabla işləyənləri yalnız müəllif və admin. Suallara `content` və redaktə başqasına bağlıdır. Başqa müəllimin şagirdləri işləyibsə müəllif sınağı silə, sinfə verilibsə «yalnız sinif üçün» edə bilmir. Müəllim hesabını siləndə sinifləri də silinir. Ödənişli sınaqları sinfə vermək hələ yoxdur — bank təsdiqindən sonra qərar veriləcək. Mobil tətbiqdə düymə yoxdur. «Sinfimə ver» yalnız `canPublishResources` olan hesabda görünür (qonağa və şagirdə «müəllimsiniz?» sualı verilmir — istifadəçinin qərarı). Nəticələr KSQ-dakı kimi hər sinif üçün ayrıcadır, «Hamısı» siyahısı yoxdur; Excel və Word yalnız seçilmiş sinfindir (`lib/examExport.ts`, qiymət KSQ şkalası ilə).

- **Açıq suallar (DİM formatı)** (22.12, migration `ExamOpenQuestions`: `exam_questions.Kind/CorrectAnswer/AnswerHint/OrderMatters`, `exam_answers.AnswerText`, `exam_class_attempts.TextAnswers`): sual tipi `Closed` (qapalı), `Number` (məsələ: 12,5), `Choice` (seçim: 1,2,4; `OrderMatters` — sıra vacibdir), `Match` (uyğunluq: 1-a,c; 2-b). Yoxlama AI-sız `OpenAnswer.cs`-dədir, saytda eyni qaydalar `lib/openAnswer.ts` — birini dəyişəndə o birini də dəyişin. Yazılış fərqi (boşluq, vergül, böyük hərf) səhv deyil, **natamam cavab 0 baldır** (istifadəçinin qərarı). Şagird xanada və altında nümunə görür: müəllimin yazdığı və ya hazır; nümunə düzgün cavabın özü ola bilməz. Nəticə cədvəlində açıq sualın `answers`-i 0 — düz, 1 — səhv, -1 — cavabsız, mətn `texts`-dədir. AI idxalı dörd tipi yerləşdirir, açarı yalnız sənəddən götürür. Mobil tətbiqdə açıq suallar 1.1.0-dan işləyir; Play-dəki köhnə versiyada göstərilmir.

- **Yazılı cavab: balı müəllim verir** (23.12, migration `ExamWrittenAnswers`: `exam_questions.Points`, `exam_answers.Points`, `exam_class_attempts.GivenPoints`, hər iki cəhd cədvəlində `PendingCount`, yeni cədvəl `exam_answer_photos`; `CorrectAnswer` 2000, `AnswerText` 4000 simvola genişləndi): sual tipi `Written` (situasiya, izah, həll). Müəllim ən yüksək balı (susmaya görə 2) seçir və istəsə nümunə cavab yazır. Qalan suallar 1 baldır; «Sualların balını özüm seçim» işarələnsə, hər sualın balı ayrıca seçilir (`points`, bütün tiplərdə). Şagird cavabı yazır və ya dəftərin şəklini yükləyir (`exam_answer_photos`, sualda ən çox 3; `ExamService.Photos.cs`): fayl `private/exam-answers/` altındadır, açıq ünvanı yoxdur, yalnız cavabı yazan və yoxlayan müəllim görür (sinif cavabını admin də görmür); cəhd, sinif, sınaq və ya hesab silinəndə fayl da silinir. Məxfilik səhifəsində yazılıb. Faiz = yığılan bal / ümumi bal (`ExamScore.cs`); yazılı sual yoxdursa əvvəlki kimi. Boş cavab 0-dır, yoxlama gözləmir. `PendingCount > 0` — nəticə yekun deyil: keçdi/keçmədi və sertifikat gözləyir. Bal: `PUT /exams/class-attempts/{id}/grades` (sinfi yaradan müəllim), `PUT /exams/attempts/{id}/grades` (müəllif/admin; yekunda sertifikat və iştirakçıya bildiriş; sertifikat veriləndən sonra 409). Təlim imtahanında yazılı sual olmur (sertifikat dərhal verilir). Mobil 1.1.0-da belə sual adi xana kimi (100 simvol) açılır, bal vermək və yaratmaq yalnız saytdadır.
- **DİM qəbul sınağı** (24.12, migration `ExamDimScore`: `exam_sections.DimMax`, 100 və ya 150, null — adi sınaq; ya bütün bölmələrdə olur, ya heç birində): bal `DimScoring`-dədir (`ExamScore.cs`), DİM-in II mərhələ düsturu: NBq = (düz − səhv/4)·100/33 (mənfi olmur), NBa = (kod + 2·yazılı)·100/33, hər biri 0,1-ə yuvarlaq, sonra əmsal 1 və ya 1,5. **4 səhv qapalı 1 düzü aparır, boş sual aparmır** — ona görə şagird seçimini təkrar toxunuşla geri götürə bilir. Yazılı 0, 1/3, 1/2, 2/3, 1 ilə qiymətləndirilir (sualın balı 2, bazada 0,67 kimi). 22+5+3 formatı məcburi deyil: başqa sayda 33-ün yerinə xam balın cəmi götürülür. `scorePercent` — nisbi baldır; DİM balı `points` / `dimScore`, ən çoxu `dimMax`. Bir neçə bölmə toplanır (3 fənlik blok = 400).
- **Buraxılış sınağı və ortaq mətn** (24.12, migration `ExamGraduationAndPassage`: `exam_sections.IsGraduation`, `exam_questions.Passage`): `IsGraduation` olanda `DimMax` həmişə 100-dür, səhv düzü aparmır, NB = (düz qapalı + kod + 2·yazılı)·100/xam bal, 0,1-ə yuvarlaq (DİM I mərhələ). Format (saytda `lib/dim.ts`): 11-ci sinif tədris dili 20 qapalı + 10 yazılı, riyaziyyat 13+5 kod+7; 9-cu sinif tədris dili 26+4, riyaziyyat 15+6+4. Server fənni və sayı məcbur etmir, sayt fənni və sinfi yoxlayır. **Xarici dil yoxdur**: 9-cu sinifdə esse ayrı şkaladır, 11-ci sinifdə 2027-də format dəyişir, düstur dərc olunmayıb. `Passage` (oxu mətni, ən çox 8000 simvol) hər sualda eyni saxlanır, ardıcıl eyni mətn ekranda bir dəfə göstərilir. AI idxalında `passages=true` göndərməyən köhnə tətbiqə mətn sualın əvvəlində gedir. Mobil tətbiq `passage` sahəsini hələ göstərmir.
- **Sınaq satışı və köçürmə** (24.12, migration `ExamSalesAndReports`: `users.ExamSalesAllowedAt/ExamSalesRequestedAt`, cədvəl `exam_reports`; istifadəçinin qərarı): **blok və buraxılış sınaqları yalnız pulsuzdur** (`DimMax` olan sınağa qiymət qoyulmur). Adi sınağı satmaq üçün diplom təsdiqindən əlavə adminin ayrıca icazəsi lazımdır (`ExamSaleRules`, `ExamRightsService.cs`); icazə geri alınanda satış dayanır (səbət və ödənişdə yenidən yoxlanılır), alanların girişi qalır. Moderasiyada `GET /admin/exams/{id}/origin` sualları başqa müəllimlərin sınaqları ilə tutuşdurur (`ExamSimilarity`: söz oxşarlığı ≥ 80%, AI-sız; şəkil sualları və kitabdan köçürməni tutmur). Kataloqda «Şikayət et» (`POST /exams/{id}/report`), admin `/admin/sinaqlar`-da sınağı gizlədir və ya saxlayır.
- **Cədvəl və qrafik şəkil kimi** (23.12): `POST /exams/ai/import` artıq cədvəli mətnə çevirmir. PDF/şəkildə AI yalnız yerini verir (`area`: səhifə + 0–1000 koordinat), sayt brauzerdə kəsir (`lib/pageCrop.ts`, kənarları boş yerə özü çəkir); Word-də `[CƏDVƏL n]` → `tableNo`, sayt cədvəli özü çəkir (`lib/tableImage.ts`; kəsr/kök düsturu və ya iç-içə cədvəl varsa çəkmir). Alınmayanda sualda «Cədvəl və ya qrafiki şəkil kimi yükləyin» çıxır: `PageCropper.tsx` ilə səhifədən əl ilə kəsmək və ya şəkil yükləmək. Forma sahəsi `written=true` göndərilməsə yazılı suallar buraxılır (köhnə tətbiqlər).

- **Hazır testi AI ilə yerləşdirmə** (22.12, migration `ExamImportLimit`: `ai_settings.ExamImportPerMonth`): `POST /exams/ai/import` (multipart: `images[]` ən çox 8 səhifə, `text` — Word mətni). Yalnız variantlı sualları köçürür, sual həll etmir və heç nə saxlamır: suallar müəllimin qaralamasına düşür, açarı olmayanda düzgün variantı müəllim seçir. Limit: müəllimə ayda 5 (`AiLimits:ExamImportPerMonth`, paneldən dəyişir), sual tapılmayan cəhd sayılmır; kvota açarı `examImport`. Təlimat və cavabın yoxlanması `ExamImport.cs`. Word faylını sayt/tətbiq oxuyur (`lib/examDocx.ts`, iki repoda **eyni fayl**: indekslər, Word düsturları → LaTeX, nömrələr, rənglənmiş cavab, şəkillər); PDF-i sayt səhifə şəkillərinə çevirir (`lib/pdfImages.ts`), tətbiqdə PDF yoxdur. MathType düsturlu Word oxunmur — PDF istənilir. Sıfırdan sual yaratmaq qəsdən yoxdur.

- **«AI xərci» açılmırdı** (22.12): icmal hər müəllim üçün 14 ayrı baza sorğusu göndərirdi (15 müəllimdə ~220), canlıda səhifə dəqiqələrlə fırlanırdı. İndi `AiQuotaService.ComputeAsync` hamısını iki sorğuda sayır, icmal cəmi ~9 sorğudur. Canlıda bir sorğu təxminən 0,2-0,4 san çəkir (Render–Supabase məsafəsi) — siyahılarda dövr içində sorğu yazmayın.

- **Düstur yazmaq** (22.12): x₂/x² Word-dəki kimi rejimdir (bas, yaz, yenidən bas), «Riyaziyyat» — kəsr, kök, loqarifm, limit, inteqral, sistem və s. Şablonlar sualda `$LaTeX$` kimi saxlanılır (`lib/formula.ts`).

- **Təlim bitəndə: arxiv və ya videoyazı** (22.12): Admin → Təlimlər → «Keçirilib». Təkrar olunacaqsa arxivə (`POST /trainings/{id}/archive`), olunmayacaqsa `POST /trainings/{id}/recording` `{ videoUrl, price? }`: arxivdən çıxır, format `Video`, yer limiti yox, link «Təlimin videoyazısı» dərsi olur; əvvəl yazılanlar pulsuz baxır. «Videolar» paneli dərsləri idarə edir: `POST /trainings/{id}/lessons` `replace` rejimində dərsin `id`-si göndərilsə yerində yenilənir (baxanların işarəsi qalır). Yeni təlim formasında da video izah linki var.
- **Təlimin yekun imtahanı** (22.12, migration `TrainingExam`: `exams.TrainingId`, unikal): bir təlimin bir imtahanı. Yalnız admin yaradır (`POST /exams` + `trainingId`), `Approved` + `IsPrivate`, kataloqda yoxdur, yalnız yazılanlar verir. Qaydalar `TrainingExamRules.cs`: təlimin son günündən və bütün dərslərdən sonra açılır; keçməyən 24 saatdan sonra yenidən verir (köhnə cəhd silinir) və cavab açarını görmür. İmtahanı olan təlimdə sertifikatı dərslər yox, imtahan verir (təlim sertifikatı). `GET /trainings/{id}/lessons` → `exam`. AI: `POST /trainings/{id}/ai/exam` (`images[]`, `text`) 15 sual təklif edir, saxlamır (`TrainingExamAi.cs`); adminə say limiti yoxdur, aylıq xərc həddi və gündəlik ümumi limit işləyir. Yuxarıdakı «sıfırdan sual yaratmaq yoxdur» qaydası müəllim sınaqlarına aiddir. Mobil tətbiqdə bu ekranlar hələ yoxdur.

- **Köhnə tarixli poster xatırlatması** (22.12, migration `TrainingPosterOutdated`: `trainings.PosterOutdated`): videoyazıya çevrilən və ya arxivdən qaytarılan təlimin posteri «köhnə» sayılır; poster dəyişəndə, silinəndə və ya `POST /trainings/{id}/poster/keep` ilə sönür. `TrainingReminderWorker` saatda bir yoxlayır, adminə sayt bildirişi yazır (vaxtı bitib, hələ satışdadır / posteri dəyişin) və iş görülənə qədər 3 gündən bir təkrarlayır. Saytda `PosterEditor.tsx`: tarixin üstünə «Videoyazını al» lövhəsi, endirmə və birbaşa posteri əvəzləmə.

- **Drive-dakı təlim videoları** (22.12, migration `TrainingDriveAccess`: `enrollments.DriveEmail/DriveRequestedAt/DriveGrantedAt`): istifadəçinin qərarı ilə videolar Drive-da «Məhdud» qalır, saytın içində açılmır. Yazılan müəllim Gmail-ini yazır (`PUT /trainings/{id}/drive-email`), adminə bildiriş gedir, admin Drive-da paylaşıb «Giriş verildi» basır (`POST/DELETE /trainings/{id}/enrollments/{eid}/drive-access`), onda `drive.google.com` linkləri görünür. YouTube/Vimeo linklərinə aid deyil. Bir gündən çox gözləyən varsa hər gün xatırladılır; ödəniş qaytarılanda «Drive-dan çıxarın» gəlir. Diplom və video zəng tələb olunmur. Qaydalar `DriveVideos.cs`. Mobil tətbiqdə Gmail xanası yoxdur — orada video linki boş görünür.

- **Çap kitabları** (şagird hesabına da açıqdır — `PupilAccess.PupilCanBuy`; şagird səbətdə valideyn razılığını işarələyir) (29.12, migration `Books`: `books`, `cart_items.Quantity`, `order_items.Quantity`, `orders.DeliveryAmount/Shipping*/ShippedAt/TrackingCode`): kitab ümumi səbət və ödənişlə satılır (`CatalogItemType.Book`), poçtla göndərilir, müəllif payı 0. Çatdırılma qiymətə daxildir (istifadəçinin qərarı): `DeliveryFee`, `ExtraDeliveryFee`, `DeliveryAmount` sütunları istifadəsiz qalıb, həmişə 0. Ödənişdən sonra adminə bildiriş gedir, `/admin/kitablar`-da ünvan görünür, «Göndərildi» alıcıya bildiriş yazır. Hesab silinəndə göndərilmiş sifarişin ünvanı da silinir. Saytdakı rayon indeksləri (`src/lib/regions.ts`) açıq mənbələrdəndir — Azərpoçtun rəsmi siyahısı ilə tutuşdurulmalı, kənd indeksləri əlavə olunmalıdır. Sifariş tətbiqinə avtomatik ötürmə hələ yoxdur.

- **Müəllif payı 70%, komissiya 30%** (30.12, istifadəçinin qərarı): `Commission:ResourcePercent` və `Commission:ExamPercent` = 0.30. Köhnə sifarişlərin payı snapshot-dır, dəyişmir. Render env-də `Commission__ResourcePercent` varsa, o üstündür — silinməlidir. ABB-yə göndərilən təklifdə 80% yazılıb, yenisi göndərilməlidir.

- **Qeydiyyatda müəllimin nömrəsi** (30.12, istifadəçinin qərarı, migration yoxdur): `RegisterRequest.Phone` və `GoogleLoginRequest.Phone`. Saytda müəllim üçün məcburidir, server köhnə mobil versiyaya görə null qəbul edir. Şagirddən saxlanılmır. SMS təsdiqi yoxdur. `AdminUserDto.PhoneNumber` — Admin → İstifadəçilər.

- **MİM təlim sertifikatı** (02.01.2027, istifadəçi görünüşü təsdiqlədi; migration `TrainingCertificateDesign`: `trainings.CertificateText`, yeni cədvəl `certificate_seals`): dalğalı firuzəyi çərçivə, loqo, imza, möhür, QR (`CertificateDocumentService.Training.cs`, `CertificateService.Design.cs`). Yalnız **təlim** sertifikatına aiddir və 01.01.2027-dən sonra verilənlərə: əvvəlkilər proqramçının test sertifikatlarıdır, onlara real imza və möhür vurulmur. Adi sınaq və resurs imtahanı köhnə görünüşdədir (istifadəçi sonra qərar verəcək). **Repo publikdir: möhür və imza şəkli repoya əlavə edilmir**, admin paneldən yüklənir və yalnız bazada saxlanır. Adminin mətni yalnız imtahandan keçənə yazılır; imtahanı verməyənə əl ilə verilən sertifikatda hazır mətn çıxır. Görünüş hər açılışda yenidən çəkilir: mətn, möhür və ya ad dəyişsə, verilmiş sertifikat da yeni görünür. Admin: bütün sertifikatların siyahısı, nümunə.

- **Təlimə əl ilə yazmaq** (02.01.2027, istifadəçinin qərarı, migration yoxdur): saytda ödəniş açılana qədər ödənişi kənarda edən müəllimləri admin e-poçtla yazır (Admin → Təlimlər → yazılanlar → «Müəllim əlavə et», bir neçə e-poçt birlikdə olar). Yekun imtahanı yalnız yazılanlar verir. Müəllim əvvəl saytda qeydiyyatdan keçməlidir; şagird hesabı yazılmır. Sifariş yaranmır, satış hesabatına düşmür, yer limiti yoxlanılmır.
