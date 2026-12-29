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
- **Çapda qalan kod (21.12.2026):** müəllimlər sənədi çap edib paylayır, vərəqin şəkli yayılanda fayl izləri itir.
  Ona görə `MM-XXXX-XXXX` kodu (ad yox, yalnız kod) kağızda da görünür:
  - PDF: sağ-alt küncdən əlavə sol kənarda şaquli, daha açıq ikinci nüsxə (künc kəsilsə də qalsın).
  - docx: hər bölmənin footer-ində (default, titlePg varsa first, evenAndOddHeaders varsa even) sağda 5.5pt
    açıq-boz kod, **kilidli content control** (`sdtContentLocked`, tag `MimeduTrace`) içində — adi istifadəçi silə bilmir.
    Mövcud footer-in sonuna əlavə olunur; footer yoxdursa yaradılır.
  - pptx: hər slaydın sağ-alt küncündə 6pt açıq-boz mətn qutusu (`spLocks`: seçmə/köçürmə/redaktə qadağası).
  - Oxuma: docx footer mətni və slayd mətni də `LabelRegex` ilə yoxlanır.
  - Admin yayılmış vərəqin şəklindən kodu oxuyub `trace-text`-ə yazır → müəllim tapılır.

## Endpoint-lər
- `GET /api/v1/folders/{id}/library?parent=` → `FolderLibraryDto` (`Available=false` + mesaj: qoşulmayıb / Drive oxunmadı)
- `GET /api/v1/folders/{id}/library/{fileId}/download?format=` → izli fayl
- `POST /api/v1/folders/{id}/library/{fileId}/prepare?format=` → `{path, fileName}`: izli nüsxə 10 dəqiqəlik birbaşa linklə
  (`GET /api/v1/folders/library/files/{token}`, girişsiz, 256 bitlik açar; `PreparedFiles`, müvəqqəti qovluq). Sayt bunu işlədir:
  iPhone-da Chrome/Google brauzeri blob faylı saxlamırdı (30.12.2026). Siyahı təbii sıra ilədir (2. dərs 10-dan əvvəl)
- `GET /api/v1/admin/folders/library-status` → bağlıdırmı, xidmət hesabının e-poçtu, `problem` (açar yoxdur / səhv
  köçürülüb), `folders[]` (hər qovluq oxunurmu, oxunmursa səbəbi) — admin panelində «Drive bağlantısını yoxla» düyməsi
- `POST /api/v1/admin/folders/trace` (multipart `file`), `POST /api/v1/admin/folders/trace-text` `{text}` → `TraceResultDto`

## Qurulum (bir dəfə)
1. Google Cloud (Google girişi üçün istifadə olunan layihə) → Drive API-ni aktiv et → Service account yarat →
   Keys → JSON açar endir.
2. Render env: `GoogleDrive__ServiceAccountJson` = JSON-un tam mətni (və ya onun base64 forması). İstəyə bağlı `GoogleDrive__TraceSecret`.
3. Drive-da hər qovluğu xidmət hesabının e-poçtu ilə «Baxan» kimi paylaş (admin panelində e-poçt görünür).
4. `/admin/qovluqlar` → «Drive bağlantısını yoxla»: Drive API söndürülübsə, açar səhvdirsə və ya qovluq
   paylaşılmayıbsa səbəb orada yazılır (24.12.2026).

**Vəziyyət (30.12.2026):** Drive bağlıdır (proqramçı açarı Render-ə yazıb). Sınaq qovluğu yeni xidmət hesabı ilə paylaşılıb,
əsas fənn qovluqları hələ paylaşılmayıb — istifadəçi sınağı yoxlayıb özü deyəndə paylaşılacaq, ondan əvvəl toxunmayın.
Müəllimə Drive linki və Gmail xanası göstərilmir (`FolderDto.DriveUrl` həmişə null): sənədlər yalnız saytdan, izlə endirilir.
`PUT /folders/{id}/drive-email` köhnə mobil versiyalar üçün qalıb.

Bağlantı yoxdursa bölmə müəllimlərə görünmür, yoxlama paneli işləyir.
