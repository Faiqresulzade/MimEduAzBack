# MIMEDU.AZ backend — iş qaydaları

İstifadəçi ilə Azərbaycan dilində danışılır. Layihənin tam vəziyyəti: `HANDOFF.md`.

## Test və GitHub Actions

- **Yeni test yazılmır, GitHub Actions istifadə olunmur** (istifadəçinin qərarı, dekabr 2026). Repoda workflow yoxdur — yenisini əlavə etmə.
  Mövcud `tests/` layihəsi qalır, amma işlətmək məcburi deyil.
- Dəyişiklik birbaşa `main`-ə push olunur. `main` Render-ə deploy olunur və **startup-da migration-lar avtomatik
  tətbiq olunur** — `main`-ə düşən hər şey dərhal canlı bazaya və API-yə təsir edir. Ona görə push-dan əvvəl
  dəyişikliyi diqqətlə oxu; `dotnet build` işləyən mühitdə build et.

## Migration (bazaya dəyişiklik)

- Yalnız **əlavə (additive)** migration: yeni sütun/cədvəl. Sütun silmək, adını dəyişmək — əvvəl istifadəçidən soruş.
- Migration `dotnet ef migrations add Ad -p src/MimeduAz.Infrastructure -s src/MimeduAz.Api -o Persistence/Migrations`
  ilə yaradılır (Development mühitində). `dotnet ef` işləməyən mühitdə (məs. NuGet əlçatan deyil) migration-u
  özün uydurma — istifadəçiyə de ki, öz kompüterində bu əmri işlətsin və ya migration-u əllə, model snapshot-u ilə
  birlikdə diqqətlə yaz.

## Sayt ilə ardıcıllıq

API dəyişikliyi sayta lazımdırsa: əvvəl backend `main`-ə keçir (Render deploy bitsin), sonra sayt.
Mövcud endpoint-lərin cavab formatını sındırma — mobil tətbiqin Play-dəki köhnə versiyası da onları işlədir.

## Sirlər

Açar, şifrə, token, bağlantı sətri repoya yazılmır — yalnız Render env və ya `dotnet user-secrets`.
