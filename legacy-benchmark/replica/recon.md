# Recon map: NITRO TAC — أداة قياس أداء GPU

تاريخ التحليل: 2026-12-20

## النطاق (Scope)

- **النوع:** أداة سطر-أوامر/سطحية (benchmark CLI) لقياس أداء بطاقة الرسوميات (GPU) عبر OpenGL 3.3+.
- **المنصة:** Windows 10/11 (x64).
- **الشريحة:** نواة القياس (7 اختبارات + تقييم عام + إحصاءات + تاريخ) مع واجهة رسومية كاملة. بدون اشتراكات أو اتصالات — كل شيء محلي.
- **المستفيد:** المستخدم — أداة مجانية مفتوحة المصدر للاستخدام الشخصي.

## مصادر التحليل العامة

| المصدر | ما يوفره |
| --- | --- |
| موقع Unigine (أداة GL Performance Suite) | قائمة الاختبارات، الواجهة، طريقة التقييم بالنقاط |
| توثيق OpenGL (khronosgroup) | واجهات GL 3.3 core المستخدمة في الاختبارات |
| WGL/Win32 docs | إنشاء السياق، الاستعلام عن معلومات البطاقة |

## الشاشات (Screen inventory)

| ID | الشاشة | الوصول إليها | الغرض | المكونات الرئيسية | الحالات المرئية |
| --- | --- | --- | --- | --- | --- |
| S01 | الشاشة الرئيسية (MainWindow) | عند الإقلاع | اختيار الاختبارات وقاعدة البيانات | قائمة الاختبارات (7 بنود، قابلة للتحديد)، معلومات GPU، أزرار تشغيل/إيقاف، قائمة (Run/Settings/Reports/History/About) | فارغة (لا GPU)، محمّلة (تقرير جاهز)، خطأ (لا GL)، شريط تقدم |
| S02 | شريط الاختبارات | S01 → تبويب Tests | اختيار الاختبارات المطلوبة | Listeradio/checkbox لكل اختبار (2D Fill, 3D Vertex, 3D Fragment, 3D Texture, 3D Bandwidth, Tessellation, Composite) | الكل محدد، لا شيء محدد |
| S03 | عرض النتيجة | بعد اكتمال اختبار | عرض النتيجة بالـpoints + FPS + تفصيل | جدول (اختبار، points، FPS، دقة)، رسم بياني خطي للمقارنة | فارغ، أثناء التشغيل (تقدم) |
| S04 | سجل التاريخ | S01 → تبويب History | النتائج السابقة | جدول التاريخ (تاريخ، GPU، الاختبارات، النتيجة العامة، actions: delete) | فارغ، محشو، خطأ (قاعدة تالفة) |
| S05 | إعدادات | S01 → تبويب Settings | اختيار الدقة، API، repeat count | قائمة منسدلة (dpr 1080p/1440p/4K, api OpenGL 3.3/Vulkan stub, repeat 3/5) | قيم افتراضية، مخصص |
| S06 | About / GPU Info | S01 → تبويب Info | معلومات العتاد | نص: GPU vendor, model, driver, RAM, CPU, OS | محشو |

## تدفقات المستخدم (User flows)

```
F01 تشغيل اختبار مفرد
    S01 (اختيار اختبار واحد) -> S02 -> S03 (نتيجة points)
    edge: GPU غير مدعوم (لا GL context) -> خطأ واضح في S01، لا crash

F02 تشغيل جميع الاختبارات (Composite)
    S01 -> S02 -> S03 (تتوالى الاختبارات بشريط تقدم لكل واحد) -> S03 (نتيجة شاملة)
    edge: المستخدم يغلق النافذة أثناء التشغيل -> تأكيد "الإلغاء؟"، ثم إنهاء آمن
    edge: repeat count > 1 -> متوسط الإحصائي عبر التكرارات

F03 استعراض التاريخ
    S01 -> S04 -> (حذف سجل / تصدير) -> S04 محدث
    edge: لا سجلات -> "لا نتائج محفوظة بعد"
    edge: قاعدة تالفة -> رسالة خطأ + إعادة إنشاء قاعدة

F04 تغيير الإعدادات
    S01 -> S05 -> (اختيار دقة/API) -> S01 (مؤثر على المرة التالية)
    edge: دقة أكبر من ذاكرة العتاد -> تحذير + قبول (لأن العتاد يقرر)

F05 قراءة معلومات العتاد
    S01 -> S06 (عند الإقلاع، تلقائياً) -> S06
    edge: فشل استعلام driver -> "غير متوفر"
```

## المكونات (Components)

| المكون | variants | states | الشاشات |
| --- | --- | --- | --- |
| TestListRow | مختار، غير مختار | hover, checked | S02 |
| ResultTable | صف لكل اختبار + صف composite | محشو، فارغ، loading | S03, S04 |
| Progressbar | fill % | active, done | S01, S03 |
| SettingsDropdown | اختيار متعدد | focus, selected | S05 |
| GpuInfoCard | نص + أيقونة | محشو، "غير متوفر" | S06, S01 |
| ActionButton (Run/Cancel) | primary, danger | default, hover, disabled, loading | S01 |

## نموذج البيانات المستنتج (Inferred data model)

```
GpuInfo  vendor, renderer, driver_version, max_texture_size, gl_version
         evidence: WGL wglGetProcAddress + glGet + registry "HARDWARE INFORMATION"
         confidence: high
RunRecord  id, timestamp, gpu_vendor, gpu_renderer, driver, api, resolution,
           per_test (test_id, points, fps), composite_points
         evidence: جدول التاريخ، التقارير المحفوظة
         confidence: high
TestResult  test_id, points, fps, iterations, timestamp
         evidence: شريط النتائج S03
         confidence: high
Settings  resolution, api, repeat_count
         evidence: S05
         confidence: medium (القيم الافتراضية مقيدة بالنطاق)
```

## مصفوفة الميزات (features.csv)

أنشأتها في `replica/features.csv` — الأعمدة: feature, area, priority, original, clone, notes

## ما لا يمكن نسخه (Out of scope)

| البند | السبب |
| --- | --- |
| الاختبارات عبر Vulkan / DirectX | خارج النطاق؛ نكتفي بـ OpenGL 3.3 core كـ API الوحيد. (صفرية نقاط، skip) |
| تصدير تقارير PDF/HTML | خارج النطاق حالياً. skip — يمكن إضافته لاحقاً. |
| قاعدة بيانات مقارنة عتاد سحابية | خارج النطاق (مصدر خارجي + اشتراك محتمل). skip |
| اختبارات Tessellation (GL 4.0 فقط) | OpenGL 3.3 لا يدعم tessellation shaders. skip بديل: اختبار vertex heavy بدلاً منه. |
| العلامة التجارية "GL Performance Suite" | لا نستعمل اسمهم أو ألوانهم — اسم NITRO TAC هو هويتنا. |

## الحجم التقديري (Size it)

- **الشاشات:** 6, **التدفقات:** 5, **الكيانات:** 4
- **القطع الصعبة:** إنشاء GL context على Win32 بدون مكتبات (WGL + wglGetProcAddress)، اختبار bandwidth بمصفوفات كبيرة (ذاكرة GPU)، UI Win32 أصلي (رسومات GDI)
- **الحجم:** M — أسابيع قليلة. نبدأ بنواة القياس، ثم الواجهة، ثم التخزين.
