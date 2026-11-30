# Dəyişiklik siyahısı — fayl saxlama, moderasiya, hibrid təlim, poster

## 1. Fayllar itirdi (PDF açılmırdı) — səbəb və həll

**Səbəb:** fayllar Render konteynerinin diskində saxlanırdı. Bu disk hər restart/deploy-da silinir
(pulsuz planda xidmət 15 dəq. boş qalanda da yatır və yenidən başlayır). 30.11.2026 yoxlamasında
prod-dakı bütün yüklənmiş PDF/DOCX faylları 404 qaytarırdı — bazada qeyd var, fayl yoxdur.

**Həll:** `SupabaseFileStorageService` — fayllar Supabase Storage-in **private** bucket-ində
(`mimedu-files`) saxlanılır, API onları köhnə ünvanla (`/uploads/...`) verir. Bucket tətbiq açılanda
avtomatik yaradılır. Açar verilməyibsə (development) lokal disk işləyir.

Render env (açar git-ə düşmür):

| Dəyişən | Dəyər |
|---|---|
| `SupabaseStorage__ServiceKey` | Supabase → Project Settings → API → `service_role` açarı |
| `SupabaseStorage__Url` | `https://jaeqhfnbzfjapkyvfnpt.supabase.co` (appsettings-də var) |

Yeni yüklənən faylların adı ASCII-yə çevrilir (`Kimya ə.pdf` → `Kimya_e.pdf`); istifadəçiyə orijinal ad
göstərilir. **İtmiş köhnə fayllar bərpa olunmur** — müəlliflər onları yenidən yükləməlidir.

Frontend: endirmə tabı klikdən dərhal açılır (əvvəl cavabdan sonra açılırdı və mobil brauzerlər onu
popup kimi bloklayırdı).

## 2. Moderasiyada materialı görmək

`GET /api/v1/admin/resources/{id}/file` (yalnız Admin, istənilən status) — PDF brauzerdə açılır,
DOCX/PPTX endirilir. Admin → Moderasiya → «Faylı aç / Faylı endir».

## 3. Hibrid format və poster

- `TrainingFormat.Hybrid = 3` (bazada mətn kimi saxlanılır — migration lazım deyil). Yer limiti yalnız
  canlı təlimdə qalır.
- `trainings.PosterPath` (migration `AddTrainingPoster`, yalnız əlavə). `POST/DELETE
  /api/v1/trainings/{id}/poster` (Admin; jpg/png/webp, maks. 5 MB). DTO-larda `posterUrl`.
- Admin → Təlimlər: «+ Yeni təlim» forması (format, poster daxil) və hər təlimdə poster yüklə/dəyiş/sil.
- **Mobil tətbiq:** köhnə versiyada naməlum format təlimlər ekranını çökdürür. Düzəliş
  `MimEduAzMobile`-dədir — **Play-ə yeni versiya çıxmadan hibrid təlim yaratmayın.**

## 4. Digər

- Sertifikatda MİM loqosu (`Certificates/Assets/logo-mark.png`, assembly-yə daxildir).
- Hüquqi səhifələrdə «Alışın geri qaytarılması — bizimlə əlaqə saxlayın» bloku; mobil Profil-də «Hüquqi» menyusu.

Test: `dotnet test` (162), `node scripts/files-and-trainings-test.mjs` (26/26), payment (26/26), KSQ (43/43).
