# Müəllim qovluqlarının sənədləri saytda + gizli iz (20.12.2026)

**Məqsəd:** qrup sənədləri başqa qruplara yayılırdı. İndi qovluğun sənədləri saytda görünür və hər endirilən
nüsxədə müəllimin izi olur; yayılan nüsxəni admin yükləyib kimin olduğunu tapır. Drive əsas yer olaraq qalır —
sayt onu güzgü kimi göstərir (köçürmə yoxdur). Migration yoxdur.

## Necə işləyir
- Backend Drive-ı **xidmət hesabı** ilə yalnız oxuyur (`GoogleDriveClient`, Drive API v3 REST, metadata 3 dəq. keş).
  Qovluğun kökü `TeacherFolder.DriveUrl`-dan götürülür (`/folders/{id}` və ya `?id=`).
- Giriş: yalnız aktiv üzv (`FolderMembership.ExpiresAt > now`) və admin. Hər fayl/qovluq üçün valideyn zənciri
  köka qədər yoxlanılır — başqa qovluğun faylı Id ilə endirilə bilməz.
- Endirmə formatları: PDF, docx, xlsx, pptx; Google Sənəd → docx/pdf, Cədvəl → xlsx/pdf, Təqdimat → pptx/pdf.
  Başqa növlər (şəkil, .doc, video) saytdan verilmir. Maks. 40 MB (`GoogleDrive:MaxFileMb`).
- İz qoyulmazsa fayl **verilmir** (izsiz orijinal getməsin).

## İz (`DocumentMarker`)
- Kod: istifadəçiyə məxsus dəyişməz 8 simvol, `HMAC-SHA256(TraceSecret, userId)` → Crockford base32
  (`TraceCodes`). Görünən forma `MM-XXXX-XXXX`. `TraceSecret` yoxdursa `Jwt:SecretKey` — **sirri dəyişmək köhnə
  nüsxələrin kodunu tanınmaz edir** (faylın xassəsindəki userId ilə yenə tapılır).
- PDF: Info-da `/MimeduTrace` = `MIMEDU|kod|userIdN`; hər səhifənin sağ-alt küncündə 5.5pt boz kod; şəffaf 1pt mətn.
  Şrift: daxil edilmiş NotoSans (PDFsharp `IFontResolver`).
- docx: xüsusi xassə `MimeduTrace`; mətnin 8 yerinə sıfır enli simvollarla kod (U+2060 U+200D, 40 bit U+200B/U+200C,
  U+2060) — mətni kopyalayıb başqa fayla atsalar da qalır; sonda gizli (vanish) mətn.
- pptx: xassə + hər slaydın (12-yə qədər) mətnində sıfır enli kod. xlsx: yalnız xassə. Köhnə .ppt/.doc saytdan verilmir.

## Endpoint-lər
- `GET /api/v1/folders/{id}/library?parent=` → `FolderLibraryDto` (`Available=false` + mesaj: qoşulmayıb / Drive oxunmadı)
- `GET /api/v1/folders/{id}/library/{fileId}/download?format=` → izli fayl
- `GET /api/v1/admin/folders/library-status` → bağlıdırmı, xidmət hesabının e-poçtu
- `POST /api/v1/admin/folders/trace` (multipart `file`), `POST /api/v1/admin/folders/trace-text` `{text}` → `TraceResultDto`

## Qurulum (bir dəfə)
1. Google Cloud (Google girişi üçün istifadə olunan layihə) → Drive API-ni aktiv et → Service account yarat →
   Keys → JSON açar endir.
2. Render env: `GoogleDrive__ServiceAccountJson` = JSON-un tam mətni. İstəyə bağlı `GoogleDrive__TraceSecret`.
3. Drive-da hər qovluğu xidmət hesabının e-poçtu ilə «Baxan» kimi paylaş (admin panelində e-poçt görünür).
Bağlantı yoxdursa bölmə müəllimlərə görünmür, yoxlama paneli işləyir.
