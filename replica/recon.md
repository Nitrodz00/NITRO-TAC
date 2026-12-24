# Recon Map: NITRO TAC (GL Performance Suite Clone)

تاريخ التحليل: 2026-12-20
الهدف: إعادة بناء أداة "GL Performance Suite" (محسن GameLoop) بتصميم Cyberpunk متفوق، كود نظيف، وكل ميزات الـ Pro مفتوحة مجاناً.

## النطاق (Scope)
- **المنصة:** Windows 10/11 (x64).
- **اللغة:** C++ مع واجهة ImGui (DirectX 11) لتحقيق أداء عالي وتصميم Stunning.
- **الميزات:** 9 تبويبات وظيفية للتحكم الكامل في محاكي GameLoop و PUBG Mobile.
- **التحسينات:** نظام ألوان Neon Emerald، مؤشر فأرة مخصص، تفعيل ميزات الـ Pro (iPad View, 4K, WASD Speed, OBS Mode).

## الشاشات (Screen Inventory)
| ID | الشاشة | الوظيفة الأساسية | ميزات الـ Pro (ستكون مجانية) |
| --- | --- | --- | --- |
| S01 | Home | حالة المحاكي، زر التحليل، التنشيط، وتشغيل اللعبة | تحليل النظام الشامل |
| S02 | Display & Graphic | التحكم في الدقة (Resolution)، الـ FPS، والـ DPI | دقة 4K، و iPad View |
| S03 | Device | تغيير موديل الجهاز (مثل REDMAGIC 9 Pro) | محاكاة أجهزة متقدمة |
| S04 | Mouse & Keys | تعيين الأزرار وسرعة الحركة | WASD movement speed |
| S05 | Boost Lab | تقليل تأخير الإدخال (Input Delay) وربط المعالجات | تحسين جلسة ويندوز |
| S06 | Network | تحسين البينج واستقرار الشبكة | جميع ميزات تحسين الشبكة |
| S07 | Storage | تنظيف مخلفات المحاكي وتحسين القرص | التنظيف العميق |
| S08 | PC Check | فحص الـ Virtualization والـ Hyper-V والـ Firewall | تعطيل Hyper-V التلقائي |
| S09 | Health & Setup | اختصارات سطح المكتب، OBS/Discord/Chrome modes | OBS/Discord Spare CPU Mode |

## المكونات (UI Components)
- **Sidebar:** تنقل عمودي مع أيقونات Neon.
- **Cards:** حاويات بحدود متوهجة (Glowing borders) وزوايا دائرية.
- **Toggles:** مفاتيح تبديل أنيقة بنمط Cyberpunk.
- **Sliders:** أشرطة سحب لقياس السرعة والـ DPI.
- **Comboboxes:** قوائم اختيار الأجهزة والموديلات.
- **Custom Cursor:** مؤشر فأرة مخصص يتحرك داخل حدود النافذة.

## التدفقات (User Flows)
1. **F01 تحسين اللعبة:** المستخدم يفتح التطبيق -> Home -> Analyze -> Apply Optimization -> Launch.
2. **F02 تغيير العتاد الوهمي:** Device -> اختيار الماركة -> اختيار الموديل -> Apply.
3. **F03 وضع الصناع (OBS Mode):** Health & Setup -> تفعيل OBS Mode -> النظام يخصص موارد CPU أكثر للعبة وأقل للبرامج الجانبية.

## نموذج البيانات (Data Model)
- **GameLoopConfig:** ملفات الـ Registry و الـ XML الخاصة بالمحاكي في `AppData\Roaming\GameLoop`.
- **SystemInfo:** استعلامات WMI و DXGI لجلب معلومات العتاد والـ Virtualization.
- **OptimizationPresets:** قيم الـ Registry لتحسين الأداء وتعديل أولوية العمليات (Process Priority).

## ما لا يمكن نسخه (Out of scope)
- خوادم التحديثات الخارجية (الأداة ستكون Offline بالكامل لضمان الخصوصية).

## الحجم (Size)
- **الحجم:** L (مشروع ضخم يتطلب تداخل عميق مع نظام ويندوز وإعدادات المحاكي).
- **المدة التقديرية:** أسبوع من العمل المكثف.
