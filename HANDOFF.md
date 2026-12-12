# Növbəti sessiya üçün vəziyyət (12.12.2026)

Repolar: `MimEduAz` (backend, .NET 8, Render), `MimEduAzWeb` (React/Vite, Cloudflare — `origin` və `cf`
remote-larına push), `MimEduAzMobile` (React Native, Play). Ətraflı dəyişikliklər `CHANGELOG_*.md`-dədir.
Şifrə və açarlar bu faylda YOXDUR — onlar yalnız Render env və lokal user-secrets-dədir.

## Açıq qərar — fayl saxlama (ən vacib)

Render diski hər restart-da silinir; prod-dakı **32 fayllı materialın hamısının faylı itib** (10-u təsdiqlənmiş,
20-si moderasiya gözləyir, 1 sınaq sual şəkli). Kod hazırdır: `SupabaseFileStorageService` — Render-də
`SupabaseStorage__ServiceKey` qoyulanda işə düşür. Açar qoyulmayana qədər yeni fayllar da itir.

İstifadəçi **Supabase hesabına girişi itirib** (layihə işləyir, panel yoxdur). Təklif olunan variantlar:
1. Hesabı bərpa etmək (GitHub ilə giriş / "Forgot password" / support@supabase.com, layihə `jaeqhfnbzfjapkyvfnpt`).
2. **Faylları bazanın özündə saxlamaq** (yeni `IFileStorageService` implementasiyası, `stored_files` cədvəli,
   bytea). Baza 76 MB / 500 MB. Panel və açar lazım deyil. İstifadəçi hələ cavab verməyib.

Seçilən həll işə düşəndən sonra müəllimlər materiallarını yenidən yükləməlidir.

## Gözləyən işlər

- **KSQ "bir-bir eyni"**: istifadəçi claude.ai artifact linki verdi (`K1XPBNwQDKejzvyUXp1tnu`) — linki nə docs
  alətləri, nə web-fetch aça bilir. İstifadəçidən artifaktın kodunu (Copy code / .html fayl) istəmək lazımdır.
- **Mobil tətbiq**: hibrid format düzəlişi `MimEduAzMobile`-dədir, Play-ə yeni versiya çıxmayıb. Köhnə
  versiya naməlum formatda təlimlər ekranında çökür — yeni versiyaya qədər saytda **hibrid təlim yaratmayın**.
- **Təhlükəsizlik**: baza şifrəsi çatda bir neçə dəfə paylaşılıb — Supabase paneli bərpa olunanda dəyişdirilməli,
  Render-də `ConnectionStrings__DefaultConnection` yenilənməli. OpenRouter açarı da dəyişdirilməli.
- **AzeriCard** (`CHANGELOG_PAYMENTS.md`, bölmə 3–4, 6): terminal + açarlar, sandbox yoxlaması, sonra
  `Payment__Enabled=true`. ABB-yə marketplace modelini bildirmək. Cloudflare HTTPS/TLS/www.
- Reklam (AdMob) — yalnız məsləhət verildi; istifadəçi tətbiq/sayt seçimini və yerləri hələ deməyib.
- Köhnə E2E skriptləri (`admin-and-purchases-test.mjs`, `exam-test.mjs`, `link-and-certificate-test.mjs`)
  demo checkout ilə alırdı — indi alış addımında uğursuz olur.

## Render env (adlar; dəyərlər Render-dədir)

`ConnectionStrings__DefaultConnection`, `OPENROUTER_API_KEY`, `GoogleAuth__ClientId`,
`SupabaseStorage__ServiceKey` (hələ yoxdur), `AzeriCard__*` və `Payment__Enabled` (terminal gələndən sonra),
`Seller__Email` (varsa → `muelliminkisafi@gmail.com`).

## Yoxlama

Lokal: `docker compose up -d` (Postgres 5434), API `ASPNETCORE_ENVIRONMENT=Development dotnet run --project
src/MimeduAz.Api --urls http://localhost:5297`. Testlər: `dotnet test` (162), `node scripts/files-and-trainings-test.mjs`
(26), `node scripts/payment-test.mjs` (26), `node scripts/ksq-test.mjs` (43).

## Qeydlər

- Frontend faylların bir qismi CRLF-dir; uzun redaktələr üçün node skriptləri (`%TEMP%\mimedu-scripts`) rahatdır —
  bash heredoc bu məzmunda pozulurdu.
- Sayt əlaqə e-poçtu: `muelliminkisafi@gmail.com`; satıcı: FS Vəfa Kərimli Zeyqəm, VÖEN 4002166852,
  "Bakı şəhəri, Xətai rayonu, Lütfi Zadə küçəsi 24", +994 55 861 60 88 (`src/data/legal.ts` və `Seller` bölməsi).
