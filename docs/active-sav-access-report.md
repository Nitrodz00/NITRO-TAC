# تقرير الوصول إلى Active.sav — NITRO TAC

**التاريخ:** 2026-12-23 · **الجهاز:** Windows 10 x64 (RTX 2060 SUPER، غير مسؤول Admin)
**الدليل الخام:** `C:\Users\NITRO\Documents\Qoder\2026-12-23\fbcc53a4\_live\investigation\raw_access_matrix.txt`
**نسخ الملف الاحتياطية أثناء الاختبارات:** `...\_live\*.sav` و `...\_live\now-saves\`

---

## 1. كشف الإصدارات والمسارات

| العنصر | القيمة (مُتحقق منها) |
|---|---|
| GameLoop | 7.0.209.0 — `C:\Program Files\GameLoop\Application\7.0.209.0\` |
| adb | `C:\Program Files\GameLoop\Application\7.0.209.0\adb.exe` |
| جسر ADB | `127.0.0.1:5555` (GLABoxHeadless) — الجهاز: `model:ONE_GameLoop product:caas_gameloop` |
| نظام الضيف | Android 13 (SDK 33، `ro.debuggable=0`، `ro.build.version.release=13`) |
| حساب الشل | `uid=2000(shell)` مجموعات منها `1078(ext_data_rw)` |
| PUBG | `com.tencent.ig` versionName **4.7.0** (versionCode 21718، arm64-v8a، `flags=[HAS_CODE ALLOW_CLEAR_USER_DATA ALLOW_BACKUP]`) |
| مسار الحفظ | `/sdcard/Android/data/com.tencent.ig/files/UE4Game/ShadowTrackerExtra/ShadowTrackerExtra/Saved/SaveGames/` |
| Active.sav | 18,523 بايت — مملوك `u0_a75:ext_data_rw`، صلاحيات `-rw-r--r--` (بعد تعديل الشل صار المالك `shell`) |
| ملفات مجاورة | `SettingConfig_Slot.sav` (18,523 بايت)، `iTOPPrefs.sav` (1018)، `loginInfoFile.json` |

## 2. مصفوفة مستويات الوصول (اختبار مستقل لكل مسار)

| المستوى | الأمر / الاختبار | النتيجة | التصنيف |
|---|---|---|---|
| اتصال ADB | `adb devices` + `adb connect 127.0.0.1:5555` | `127.0.0.1:5555 device` | **READ/WRITE ACCESS (قناة)** |
| ADB Shell | `adb shell id`, `ls -la .../SaveGames/` | `uid=2000(shell)` يقرأ المجلد والملف | **READ ACCESS** ✓ |
| Root | `adb root` → `restarting adbd as root` ثم الجهاز خرج `offline`؛ لا `su` في `/system/xbin` أو `/system/bin` أو `/sbin` | لا root متاح، ولا توجد حاجة إليه | **PERMISSION DENIED / غير مدعوم** |
| run-as | `adb shell run-as com.tencent.ig ls /data/data/com.tencent.ig` | `run-as: package not debuggable: com.tencent.ig` | **PERMISSION DENIED** |
| التخزين المشترك (Shell) | كتابة/استبدال Active.sav عبر جسر ADB (نسخة + `sha256`) | نجحت الكتابة والقراءة المطابقة بالبايت | **READ + WRITE ACCESS** ✓ |
| `/data/data/com.tencent.ig` | `ls -la /data/data/com.tencent.ig` | `Permission denied` | **PERMISSION DENIED** |
| `/data/media/0/...` | `ls ... /data/media/0/Android/data/.../SaveGames/` | `Permission denied` | **PERMISSION DENIED** |
| `/media/0/...` | `ls /media/0/...` | `No such file or directory` | **FILE NOT FOUND** |
| نظام ملفات Windows (VHD) | `C:\Program Files\GameLoop\Image\data.vhd` (27.4 GB، VHD `conectix`) | يُفتح للقراءة الخام فقط؛ التركيب يتطلب Admin + نظام ext4 + إغلاق المحاكي؛ لا وصول لمستوى الملفات | **READ ONLY (خام) / غير عملي** |
| ADB Backup | `adb backup -noapk com.tencent.ig` | `WARNING: adb backup is deprecated...` ثم ينتظر تأكيداً يدوياً على شاشة الجهاز | **يتطلب تأكيداً يدوياً — غير قابل للأتمتة** |
| Backup/Export بديل | نسخ `Active.sav` عبر `adb exec-out cat` (أو `pull`) | نجح (18,523 بايت متطابقة) | **READ ACCESS** ✓ |

> **الخلاصة:** Active.sav **قابل للوصول قراءةً وكتابةً** عبر جسر ADB غير المروّت (المجلد ضمن مجموعة `ext_data_rw`)، **وليس** عبر `/data/data` أو root أو run-as. لم يُستخدم أي كسر حماية أو root غير مدعوم.

## 3. تحليل الصيغة والحقول

الصيغة: **UE4 GVAS** — الرأس `GVAS` + إصدار + خصائص مُرمَّزة (length-prefixed). خصائص `IntProperty`: `len+name+\0 + int32(12)+"IntProperty\0" + int32(4) + 5 أصفار + int32(value)`. `BoolProperty`: 8 أصفار + بايت.

الحقول المُعرَّفة والمتحقَّق منها (119 خاصية Int إجمالاً، أبرزها):

| الحقل | النوع | القيمة الحالية | الدلالة |
|---|---|---|---|
| `BattleFPS` | Int | 8 | معدل إطارات Combat (8 = Ultra Extreme / 120 FPS) |
| `LobbyFPS` | Int | 8 | معدل إطارات اللوبي |
| `BattleRenderQuality` | Int | 6 | جودة Combat (6 = Ultra HD / Ultra HDR) |
| `LobbyRenderQuality` | Int | 6 | جودة اللوبي |
| `HasGraphicsSeparateConfig` | Bool | 1 | إعدادات لوبي/معركة منفصلة |
| `BattleRenderStyle` / `LobbyRenderStyle` | Int | 2 | نمط العرض |
| `GraphicFavor`, `GFBestQLobby`, `GFBestQBattle` | Int | 4, 5, 4 | قيم "I Adjustment" (لا تتغير بالبصمة) |
| `bEnergySaveManuelChangeFlag2` | Bool | 1 | علم التغيير اليدوي |
| `FPSLevel` | Int | 4 (في Active) / 3 (في SettingConfig_Slot) | مستوى FPS |
| `DeviceAutoAdaptEX` (اختياري) | Bool | غير موجود حالياً | تكيّف الجهاز |

فهرس المستويات (كما في سجل التطبيق):
- الجودة: 1 Super Smooth، 2 Smooth، 3 Balanced، 4 HD، 5 HDR، **6 Ultra HD (Ultra HDR)**، 7 Extreme HDR.
- الإطارات: 2 Power Saving، 3 Medium، 4 High (60)، 5 Ultra، 6 Extreme (90)، 7 Extreme+، **8 Ultra Extreme (120)**.

`Active.sav` و`SettingConfig_Slot.sav` متطابقان بالحجم (18,523) ويختلفان في بايتين فقط: `FPSLevel` (4 مقابل 3) وبايت خريطة `setting_ver_info`.

## 4. النسخ الاحتياطي والتعديل على نسخة ثم التحقق

1. **نسخ احتياطية:** `%APPDATA%\NITRO_TAC\backups\pubg-ingame\Active-20261223-134139-...sav` + نسخ `_live\*.sav`.
2. **اختبار على نسخة فقط:** بُني الترميز في `NitroTac.Core/Services/PubgGraphicsSave.cs` واختُبر على ملفات GVAS اصطناعية (47/47 اختبارات ناجحة) بما فيها رفض الملفات المقطوعة/الغامضة والقيم خارج المدى.
3. **التحقق من السلامة:** بعد التصحيح تُقرأ الحقول مرة أخرى وتُقارن القيم والبايتات؛ التغيير اقتصر على وحدات التعداد المطلوبة (5 بايتات في الاختبار الاصطناعي).
4. **التطبيق الحي (اختباري، اختياري):**
   - القراءة: `LobbyFPS=8, BattleFPS=8, LobbyRenderQuality=6, BattleRenderQuality=6, HasGraphicsSeparateConfig=1`.
   - التطبيق: إيقاف PUBG، نسخة احتياطية، تعديل `Battle/LobbyRenderQuality` إلى 6 و`FPS` إلى 8، قراءة مطابقة بالبايت، إعادة تشغيل PUBG، قراءة لاحقة: **6/6/8/8 ثبتت** (اللعبة لم تُلغِ القيم؛ غيّرت حقولاً أخرى مثل إضافة `FPSLevel` وإزالة `DeviceAutoAdaptEX`).
   - التراجع (Undo): مدعوم عبر `PubgInGameGraphicsService.UndoLast()`.

## 5. الدليل الحي على الاعتماد داخل اللعبة (وهنا حدّ التحقق)

- **اللوبي (التقاط 16:37):** الشريط السفلي يعرض `Europe | Ultra HD | 4.7.0.21829` — أي أن اللعبة نفسها تعرض **Ultra HD** فعلياً (`_live\now_window.png`).
- **أثناء اللعب (التقاط بعد التطبيق 6/8):** العلامة السفلية تعرض `Ultra HD` مع `29ms` (`_live\live_window_after_apply_6_8.png`).
- **الإطارات:** اللقطات التي أرسلها المستخدم أظهرت **112 FPS** داخل اللعبة مع اختيار `Ultra Extreme` في قائمة Frame Rate.
- **عدم التطابق في القائمة:** شاشة `Settings → Graphics` أظهرت `Smooth` محدَّداً مع `I Adjustment = Smart Adjust`. القيم في الحفظ تبقى 6/6/8/8، واللعبة تعرض Ultra HD في اللوبي واللعب. التفسير الأرجح: وضع **Smart Adjust** يتحكم بعرض خيار Graphics في القائمة بينما يُطبَّق الفعلي من قيم الحفظ/الأجهزة. **لجعل القائمة تعرض Ultra HD يلزم اختيار `Manual Adjust` داخل اللعبة ثم اختيار Ultra HD و Apply من داخل اللعبة.**
- **حدود مثبتة:** لا يُعتبر `renderqualitylevel`/`contentscale` (الحقن من المحاكي) دليلاً على HDR/FPS — وقد لوحظ حقن `{"contentscale":"1.55","renderqualitylevel":"1"}` مع بقاء الحفظ 6/6/8/8. الدليل المستخدم هو: قيم الحفظ بعد التطبيق + واجهة اللعبة (شعار Ultra HD) + معدل الإطارات المُقاس.

## 6. الحدود المؤكدة

- لا root، لا run-as، لا وصول لـ `/data/data` أو `/data/media/0` بدون كسر حماية (مرفوض).
- `adb backup` يتطلب تأكيداً يدوياً على الشاشة وغير قابل للأتمتة.
- VHD (`data.vhd`) قابل للقراءة الخام من Windows فقط، وغير قابل للاستكشاف بدون Admin + ext4.
- تعديل ملف الحفظ **تجريبي، اختياري، غير مضمون ضد التحديثات أو الحظر**؛ اللعبة قد تُعيد كتابة بعض الحقول.

## 7. البدائل

1. تعديل القيم من داخل اللعبة يدوياً (`Manual Adjust` → Ultra HD → Apply) دون أي تعديل ملفات — الأسلم.
2. الإجراء الاختباري في NITRO TAC: `Display → Apply in-game (ADB)` مع Backup/Read/Undo.
3. ضبط طبقة المحاكي (الدقة، clarity، aspect، FPS cap، GPU preference، ملف الجهاز) وقراءة سجل GameLoop للتحقق.
