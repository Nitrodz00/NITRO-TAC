# تحليل الأدوات الخارجية: GL Performance Suite و TAC Panel Loop

**التاريخ:** 2026-12-23 · **الغرض:** استخلاص أفكار متوافقة فقط، دون نسخ أي كود أو مكتبات تنفيذية.

## 1. GL Performance Suite (`C:\Program Files\GL Performance Suite`)

- فُكّ تجميعها للدراسة فقط في `%TEMP%\gls` (C#/.NET، ملفات `.cs` واضحة).
- **أفكار قابلة للتطبيق (مُطبَّقة):** ملفات خرائط مفاتيح جاهزة لكل منظور لعب (TPS / FPS / ADS / المركبات) مع إمكانية التبديل السريع والتعديل والحفظ والاستعادة — نُفِّذت من الصفر في NITRO TAC:
  - `src/NitroTac.Core/Services/PerspectiveKeymapCatalog.cs` (4 منظورات: TPS 12 نقطة، FPS 19، ADS 17، Vehicle 11؛ `Create/Rescale/Parse`).
  - `src/NitroTac.Core/Services/MouseAndKeymapService.cs` (حفظ/استرجاع لكل منظور).
  - واجهة `Views/MouseKeysView.xaml(.cs)` مع أزرار التبديل السريع والترجمة عربية/إنجليزية.
- **لم يُنسخ:** أي كود، أي مكتبة، أي ملف تنفيذي — أُعيد تنفيذ الفكرة بأسلوب NITRO TAC (JSON محلي، ترميز XML متوافق مع GameLoop).

## 2. TAC Panel Loop (`C:\Program Files\TAC Panel Loop`)

- التطبيق **مُشوَّه/مُشفَّر** (أسماء وأجسام دوال غير قابلة للاستخراج: `Invalid MethodBodyBlock`). الاستخلاص من البيانات الوصفية فقط (`_tools/tacpanel/`):
  - `TacGraphicsChoice`: خصائص `BattleFps`, `LobbyFps`, `BattleQuality` — أي تعديل قيم الجودة/الإطارات في حفظ PUBG.
  - `TacGraphicsLevels` / `TacGraphicsValues`: خرائط قيم عددية ↔ تسميات.
  - `ProKeymapSettings` (`Enabled`, `FirstPerson`, `Layout`…) — إعدادات خرائط مفاتيح احترافية.
  - `TacCorePin`: تثبيت عمليات (Process Power Throttling عبر `SetProcessInformation` مع `ProcessPowerThrottling=4`) لمنع خفض الأولوية.
- **ما اعتُمد منه (مبدئياً فقط):** فكرة تثبيت أولوية/طاقة العمليات ضمن Boost Lab (الموجود أصلاً في NITRO TAC عبر أولوية العملية و CPU affinity و Session Guard) دون أي كود.
- **ما رُفض:** أي تعديلات غير موثقة أو غير قابلة للتراجع، وأي ادعاءات غير مثبتة؛ التطبيق مُشوَّه ولا يمكن التحقق من سلامته → غير مفضّل تشغيله.

## 3. خلاصة الامتثال

| المعيار | الحالة |
|---|---|
| فحص قبل الافتراض | تم (تفكيك/بيانات وصفية + سجلات تشغيل) |
| عدم نسخ executables/libraries | تم — لا شيء منسوخ |
| عدم الإضرار بالبنية القائمة | تم — إضافات داخل الخدمات/الواجهات الحالية |
| كل الميزات قابلة للتشغيل/الإيقاف | تم (المفاتيح/المنظورات/الإجراء التجريبي اختيارية) |
| عدم إظهار HDR/120 FPS كمدعومين آلياً | تم — الحالة تعتمد على الحفظ + واجهة اللعبة + السجل |
