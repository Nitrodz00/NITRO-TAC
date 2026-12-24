# Architecture — NITRO TAC 1.1.0

تاريخ: 2026-12-20. يُكتب هذا بعد recon ويحدّد التقنيات والحدود.

## القرار التقني

| طبقة | الاختيار | السبب |
| --- | --- | --- |
| اللغة | C++17 | التحكم الكامل في OpenGL + أداء أعلى. متوفر في كل إصدارات Visual Studio الحديثة. |
| نافذة | Win32 API أصلي + comctl32 v6 | بدون أي إطار عمل. 6 اختبارات، 5 تبويبات، شريط تقدم، جداول ListView. |
| الرسوميات | OpenGL 3.3 core profile | هو الـ API المطلوب في النطاق. سياق خفي (مستطيل غير مرئي) + GL 3.3. |
| تحميل GL | WGL + wglGetProcAddress | بدون GLAD/GLEW. كل الدوال تُحمَّل عند إنشاء السياق. |
| معلومات العتاد | DXGI + سجل النظام | GPU model/driver/RAM بدون أي مكتبة خارجية. |
| التخزين | JSON يدوي + .ini للإعدادات | صفر تبعيات. ملف واحد في %APPDATA%\NITRO_TAC\. |
| الرسم البياني | GDI (خطي) | بدون مكتبات رسم. نافذة منفصلة. |
| البناء | CMake + build.bat (MSVC x64) | ملفان فقط. لا حاجة لتعديلات. |

## حدود المشروع (Module layout)

```
src/
  main.cpp        نقطة الدخول. يفحص GPU ثم يشغّل الواجهة.
  gpu_info.{h,cpp}  جمع معلومات العتاد (DXGI + سجل النظام).
  gl_loader.{h,cpp}  سياق OpenGL 3.3 عبر WGL (نافذة خفية).
  gl_funcs.{h,cpp}   محمّل الدوال: كل دوال GL المطلوبة بلا أي مكتبة.
  tests.{h,cpp}     7 اختبارات + الإحصاءات + درجة composite.
  history.{h,cpp}   السجل المحلي JSON + الحذف/الحفظ.
  stat.{h,cpp}      إحصاءات نقية (متوسط/وسيط/أدنى/أعلى) قابلة للاختبار.
  ui.{h,cpp}        الواجهة الرسومية الكاملة: 5 تبويبات + رسم بياني.
app.manifest        common controls v6 + long paths.
app.rc              غرس المانيفست.
build.bat           بناء بنقرة واحدة (CMake + MSVC).
tests/unit_test.cpp اختبارات الوحدة (إحصاءات + سجل).
```

## تدفق البيانات

```
main → GatherGpuInfo → RunUi
        │
        ├── Tests tab → Run Benchmark
        │     └── worker thread: BenchmarkEngine.Start
        │           │                (hidden window + GL 3.3 context)
        │           └── RunAll: 7 tests × N repeats
        │                 └── progress callback → PostMessage → progress bar
        │                 └── done → PostMessage → results table + history
        │
        ├── Results tab → CSV export + line chart (GDI window)
        ├── History tab → JSON load/delete/save → %APPDATA%\NITRO_TAC\history.json
        ├── Settings tab → .ini persist → %APPDATA%\NITRO_TAC\settings.ini
        └── Info tab → FormatGpuInfo → multi-line read-only text
```

## قاعدة البيانات

لا توجد قاعدة بيانات. السجل ملف JSON واحد:
- المسار: `%APPDATA%\NITRO_TAC\history.json`
- المخطط: `{"runs": [{timestamp, gpuVendor, gpuModel, driver, api, width, height, repeats, composite, tests: [...]}]}`
- كل test: `{label, mean, median, min, max, fps, score, repeats}`

القرار: JSON بدل SQLite. السبب صفر تبعيات، ملف واحد، وسهولة قراءة يدوية.

## الاختبارات السبعة

| الاختبار | ماذا يقيس | المنهج |
| --- | --- | --- |
| 2D Fill | Mpix/s | رسم fullscreen quad × 300 إطار (triangle strip) |
| 3D Vertex | Mverts/s | Instanced draws: 200k × 3 vertices |
| 3D Fragment | Mpix/s | shader ثقيّل بالحسابات (96 FMA) × 120 إطار |
| 3D Texture | Mtex/s | 4 نصوش 1024² × 4 samples × 120 إطار |
| 3D Bandwidth | GB/s | ping-pong RGBA32F بين FBO × 2048² × 60 مرور |
| Heavy Vertex | Mverts/s | vertex shader ثقيّل (24 تكرار) × 200k instances |
| Composite | نقاط مجمعة | متوسط مرجّح: 10/20/25/15/15/15 |

## قواعد درجة النقاط

`score = 1000 * clamp(throughput / reference, 0, 3)`

المراجع (نطاق GPU متوسط 2017 عند 1080p):
- 2D Fill: 80 Mpix/s
- Vertex: 200M verts/s
- Fragment: 20 Mpix/s
- Texture: 25 Mtex/s
- Bandwidth: 80 GB/s
- Heavy Vertex: 100M verts/s

الدرجة القصوى لأي اختبار 3000 (3x المراجع). Composite على المقياس نفسه.

## نقاط الصعوبة (القطع التي قد تُبطئ البناء)

1. **نافذة XUI خفية مع WGL** — لا يوجد GLFW. حلّ: CreateWindowExW مع WS_POPUP (لا ShowWindow).
2. **تحميل GL بدون مكتبات** — كل الدوال عبر wglGetProcAddress. حلّ: قائمة ثابتة في gl_funcs.cpp + fallback على opengl32.dll.
3. **ذاكرة GPU لاختبار bandwidth** — FBO 2048² RGBA32F = 32MB. قد يفشل على بعض الأنظمة القديمة. حلّ: fallback تلقائي إلى 1024².
4. **الرسائل عبر الخيط** — benchmark في thread، الواجهة في main. حلّ: PostMessageA مع malloc/new للمؤشرات (لا تمرير قيمة عبر WPARAM/LPARAM).

## أمر البناء

```
cd C:\Users\NITRO\Desktop\NITRO\ TAC\ 1.1.0
build.bat
```

المتطلبات: Visual Studio 2019/2022 (الخيار C++ Build Tools) + CMake ≥ 3.15 على PATH. لا شيء آخر.
