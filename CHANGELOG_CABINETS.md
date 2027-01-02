# Hazırlıq qruplarının kabineti (02.01.2027)

MİQ hazırlığı üçün: hər dərs bir bölmə, hər dərsdən əvvəl bölmə sınağı. Migration `Cabinets` (yalnız yeni
cədvəllər): `cabinet_groups`, `cabinet_lessons`, `cabinet_members`.

- `GET /api/v1/cabinets`, `GET /cabinets/{id}` — müəllim yalnız üzv olduğu **açıq** qrupu görür, admin hamısını.
- Admin: `POST /cabinets`, `PUT /cabinets/{id}`, `PUT /cabinets/{id}/lessons` (tam siyahı),
  `POST /cabinets/{id}/lessons/{lessonId}/exam` (`CreateExamRequest`), `GET|POST /cabinets/{id}/members`,
  `DELETE /cabinets/{id}/members/{memberId}`.
- `DELETE /cabinets/{id}/lessons/{lessonId}/exam` — sınağı çıxarır (iştirakçı yazıbsa 409).
- Sınaq dərsə 10 dəqiqə qalmış açılır (dərsin ilk 20 dəqiqəsində yazılır), sonra açıq qalır. Meet linki dərsə 1 saat qalmış görünür (`CabinetRules`).
- Kabinet sınağı adi `Exam`-dır (`IsPrivate`, moderasiyasız `Approved`), girişi `ExamService` dərsdən yoxlayır.
  Kataloqda yoxdur, **sertifikat vermir**. Admin onu istədiyi qədər təkrar yoxlaya bilər.
- Üzvlər hələ əl ilə, saytdakı e-poçtla əlavə olunur: ödəniş bank təsdiqindən sonra bağlanacaq.
- Sual faylları (JSON, cavablarla) repoya **qoyulmur** — repo publikdir.
- **Sınaqlar Drive-dan** (`CabinetExamImporter`, 15 dəqiqədən bir; `POST /cabinets/exams/import` dərhal): qovluq
  `GoogleDrive:CabinetExamFolderId`, faylın adı dərsin mövzusu ilə eynidir (`01. Kimyanın ilk anlayışları.json`).
  Şəkillər JSON-da `image` data URL kimidir. Sınağı olan dərsə toxunmur; əl ilə çıxarılan sınaq özü geri qayıtmır
  (`cabinet_lessons.ExamFileId`, migration `CabinetExamFile`). Qovluqda cavablar var: yalnız xidmət hesabı ilə paylaşılır.
