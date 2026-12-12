# MIMEDU.AZ backend — iş qaydaları

İstifadəçi ilə Azərbaycan dilində danışılır. Layihənin tam vəziyyəti: `HANDOFF.md`.

## main-ə push qaydası (məcburi)

`main` Render-ə deploy olunur və **startup-da migration-lar avtomatik tətbiq olunur** — yəni `main`-ə düşən
hər şey dərhal canlı bazaya və API-yə təsir edir. Ona görə **heç nə birbaşa `main`-ə push olunmur.**

1. `main`-dən budaq aç: `git checkout -b <qısa-ad>`.
2. Dəyişikliyi et, commit et (mesaj Azərbaycanca, sonunda `Co-Authored-By` sətri).
3. Budağı push et: `git push -u origin <qısa-ad>`.
4. GitHub Actions-da **CI** (`.github/workflows/ci.yml`) işə düşür:
   - `dotnet restore` + `dotnet build` (Release)
   - `dotnet test tests/MimeduAz.Tests` — bütün unit testlər
   - `dotnet ef migrations has-pending-model-changes` — entity dəyişib, migration unudulubsa qırmızı olur
5. Nəticəni gözlə: repo → **Actions**, və ya `gh run list --branch <qısa-ad>`.
6. **Yalnız CI yaşıl olanda** `main`-ə keçir: `git checkout main && git merge --ff-only <qısa-ad> && git push origin main`.
   Sonra budağı sil.
7. CI qırmızıdırsa `main`-ə heç nə keçmir — budaqda düzəlt, yenidən push et.

## Migration (bazaya dəyişiklik)

- Yalnız **əlavə (additive)** migration: yeni sütun/cədvəl. Sütun silmək, adını dəyişmək — əvvəl istifadəçidən soruş.
- Lokalda `dotnet ef` işləmirsə (məs. NuGet əlçatan deyil): entity/konfiqurasiyanı dəyiş, commit mesajına
  `[ef-migration: MigrationAdi]` yaz və budağa push et. `.github/workflows/ef-migration.yml` migration-u yaradıb
  həmin budağa commit edir; sonra `git pull` et və CI-nin yaşıl olmasını gözlə.

## Sayt ilə ardıcıllıq

API dəyişikliyi sayta lazımdırsa: əvvəl backend `main`-ə keçir (Render deploy bitsin), sonra sayt.
Mövcud endpoint-lərin cavab formatını sındırma — mobil tətbiqin Play-dəki köhnə versiyası da onları işlədir.

## Sirlər

Açar, şifrə, token, bağlantı sətri repoya yazılmır — yalnız Render env və ya `dotnet user-secrets`.
