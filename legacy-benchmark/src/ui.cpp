// NITRO TAC 1.1.0
// ui.cpp — Win32 GUI: tabs, test list, progress, results table + line chart,
// history, settings, about. The benchmark runs on a worker thread; progress
// and results come back through posted messages.
#include "ui.h"

#include "gpu_info.h"

#include <algorithm>
#include <atomic>
#include <cmath>
#include <cstdio>
#include <ctime>
#include <cstring>
#include <string>
#include <vector>

#include <windows.h>
#include <commctrl.h>
#include <commdlg.h>
#include <shlobj.h>

#pragma comment(lib, "comctl32.lib")
#pragma comment(lib, "shell32.lib")

namespace tac {
namespace {

// ---- custom messages -----------------------------------------------------
constexpr int WM_APP_PROGRESS = WM_APP + 1;
constexpr int WM_APP_DONE     = WM_APP + 2;
constexpr int WM_APP_TESTNAME = WM_APP + 3;

// ---- control ids ---------------------------------------------------------
constexpr int kIdTab         = 100;
constexpr int kIdRunBtn      = 101;
constexpr int kIdCancelBtn   = 102;
constexpr int kIdProgress    = 103;
constexpr int kIdStatus      = 104;
constexpr int kIdSaveCsv     = 105;
constexpr int kIdChart       = 106;
constexpr int kIdHistoryList = 107;
constexpr int kIdHistoryDel  = 108;
constexpr int kIdHistorySave = 109;
constexpr int kIdResCombo    = 110;
constexpr int kIdRepCombo    = 111;
constexpr int kIdInfoText    = 112;
constexpr int kIdResultsList = 113;

// Menu ids.
constexpr int kMenuRun    = 2000;
constexpr int kMenuCsv    = 2001;
constexpr int kMenuExit   = 2002;
constexpr int kMenuAbout  = 2003;

std::atomic<bool> g_cancelRequested{false};

// Chart data (globals, single-owner: the main thread only).
std::vector<std::string> g_chartLabels;
std::vector<double> g_chartValues;
HWND g_chartHwnd = nullptr;

// ---- helpers -------------------------------------------------------------

// Checks a checkbox/button without the nonexistent IsWindowChecked().
bool IsChecked(HWND h) {
  return ::SendMessageW(h, BM_GETCHECK, 0, 0) == BST_CHECKED;
}

std::wstring Utf8ToWide(const char* s) {
  if (s == nullptr || *s == '\0') return std::wstring();
  int n = ::MultiByteToWideChar(CP_UTF8, 0, s, -1, nullptr, 0);
  if (n <= 1) return std::wstring();
  std::wstring out(static_cast<size_t>(n - 1), L'\0');
  ::MultiByteToWideChar(CP_UTF8, 0, s, -1, &out[0], n - 1);
  return out;
}

std::string NormalizeNewlines(const std::string& s) {
  std::string out;
  out.reserve(s.size() + 32);
  for (size_t i = 0; i < s.size(); ++i) {
    if (s[i] == '\n' && (i == 0 || s[i - 1] != '\r')) out += "\r\n";
    else out += s[i];
  }
  return out;
}

void InsertListColumn(HWND list, int col, const wchar_t* title, int width) {
  LVCOLUMNW lvc = {};
  lvc.mask = LVCF_TEXT | LVCF_WIDTH | LVCF_SUBITEM;
  lvc.cx = width;
  lvc.pszText = const_cast<LPWSTR>(title);
  lvc.iSubItem = col;
  ::SendMessageW(list, LVM_INSERTCOLUMNW, static_cast<WPARAM>(col),
                 reinterpret_cast<LPARAM>(&lvc));
}

int InsertListItem(HWND list, int row, const std::string& text) {
  std::wstring w = Utf8ToWide(text.c_str());
  LVITEMW lvi = {};
  lvi.mask = LVIF_TEXT;
  lvi.iItem = row;
  lvi.iSubItem = 0;
  lvi.pszText = const_cast<LPWSTR>(w.c_str());
  return static_cast<int>(::SendMessageW(list, LVM_INSERTITEMW, 0,
                                         reinterpret_cast<LPARAM>(&lvi)));
}

void SetListItemText(HWND list, int row, int col, const std::string& text) {
  std::wstring w = Utf8ToWide(text.c_str());
  LVITEMW lvi = {};
  lvi.mask = LVIF_TEXT;
  lvi.iItem = row;
  lvi.iSubItem = col;
  lvi.pszText = const_cast<LPWSTR>(w.c_str());
  ::SendMessageW(list, LVM_SETITEMTEXTW, static_cast<WPARAM>(row),
                 reinterpret_cast<LPARAM>(&lvi));
}

void InsertTabItem(HWND tab, int index, const wchar_t* text) {
  TCITEMW tci = {};
  tci.mask = TCIF_TEXT;
  tci.pszText = const_cast<LPWSTR>(text);
  ::SendMessageW(tab, TCM_INSERTITEMW, static_cast<WPARAM>(index),
                 reinterpret_cast<LPARAM>(&tci));
}

HMENU CtrlId(int id) {
  return reinterpret_cast<HMENU>(static_cast<INT_PTR>(id));
}

LRESULT CALLBACK PanelWndProc(HWND hwnd, UINT msg, WPARAM wp, LPARAM lp) {
  switch (msg) {
    case WM_COMMAND:
    case WM_NOTIFY:
      return ::SendMessageW(::GetParent(hwnd), msg, wp, lp);
    case WM_CTLCOLORSTATIC: {
      HDC dc = reinterpret_cast<HDC>(wp);
      ::SetBkColor(dc, ::GetSysColor(COLOR_WINDOW));
      return reinterpret_cast<LRESULT>(::GetSysColorBrush(COLOR_WINDOW));
    }
  }
  return ::DefWindowProcW(hwnd, msg, wp, lp);
}

std::string GpuLine(const GpuInfo& i) {
  char buf[256];
  snprintf(buf, sizeof(buf), "%s | driver %s | OpenGL %d.%d",
           i.vendor.c_str(), i.driverVersion.c_str(), i.glMajor, i.glMinor);
  return buf;
}

std::string SettingsPath() {
  wchar_t appdata[MAX_PATH] = {};
  if (::SHGetFolderPathW(nullptr, CSIDL_APPDATA, nullptr, 0, appdata) !=
      S_OK) {
    return "settings.ini";
  }
  std::wstring p = appdata;
  p += L"\\NITRO_TAC";
  ::CreateDirectoryW(p.c_str(), nullptr);
  p += L"\\settings.ini";
  int n = WideCharToMultiByte(CP_UTF8, 0, p.data(), -1, nullptr, 0,
                              nullptr, nullptr);
  std::string out(static_cast<size_t>(n > 0 ? n - 1 : 0), '\0');
  if (n > 1) {
    WideCharToMultiByte(CP_UTF8, 0, p.data(), -1, &out[0], n - 1, nullptr,
                        nullptr);
  }
  return out;
}

void LoadSettings(Settings* s) {
  FILE* f = std::fopen(SettingsPath().c_str(), "r");
  if (f == nullptr) return;
  char line[256];
  while (std::fgets(line, sizeof(line), f) != nullptr) {
    int w = 0, h = 0, r = 0;
    if (std::sscanf(line, "width=%d", &w) == 1) s->width = w;
    if (std::sscanf(line, "height=%d", &h) == 1) s->height = h;
    if (std::sscanf(line, "repeats=%d", &r) == 1) s->repeats = r;
  }
  std::fclose(f);
  if (s->repeats < 1) s->repeats = 1;
  if (s->repeats > 5) s->repeats = 5;
  if (s->width <= 0) {
    s->width = 1920;
    s->height = 1080;
  }
}

void SaveSettings(const Settings& s) {
  FILE* f = std::fopen(SettingsPath().c_str(), "w");
  if (f == nullptr) return;
  std::fprintf(f, "width=%d\nheight=%d\nrepeats=%d\n", s.width, s.height,
                s.repeats);
  std::fclose(f);
}

void WriteCsvFile(const char* path, const std::string& gpuLine,
                  const std::vector<TestResult>& results, double composite) {
  FILE* f = std::fopen(path, "w");
  if (f == nullptr) return;
  std::fprintf(f, "NITRO TAC benchmark results\n");
  std::fprintf(f, "gpu,%s\n", gpuLine.c_str());
  std::fprintf(f, "test,score,mean,median,min,max,fps,repeats\n");
  for (const auto& r : results) {
    if (r.testId == "composite") continue;
    std::fprintf(f, "%s,%.1f,%.2f,%.2f,%.2f,%.2f,%.1f,%d\n", r.label.c_str(),
                 r.score, r.meanThroughput, r.medianThroughput,
                 r.minThroughput, r.maxThroughput, r.fps, r.repeats);
  }
  std::fprintf(f, "Composite,%.1f\n", composite);
  std::fclose(f);
}

// ---- state ---------------------------------------------------------------
struct UiState {
  HWND hwnd = nullptr;
  HMENU menu = nullptr;
  HWND tab = nullptr, progress = nullptr, status = nullptr;
  HWND testsPanel = nullptr;
  HWND check[7] = {};
  HWND runBtn = nullptr, cancelBtn = nullptr;
  HWND resultsPanel = nullptr;
  HWND resultsList = nullptr;
  HWND saveCsvBtn = nullptr, chartBtn = nullptr;
  HWND historyPanel = nullptr;
  HWND historyList = nullptr, histDelBtn = nullptr, histSaveBtn = nullptr;
  HWND settingsPanel = nullptr;
  HWND resCombo = nullptr, repCombo = nullptr;
  HWND infoPanel = nullptr;
  HWND infoText = nullptr;

  std::vector<TestResult> lastResults;
  double lastComposite = 0.0;
  bool running = false;
  HANDLE workerThread = nullptr;
  HFONT uiFont = nullptr;
  GpuInfo gpuInfo;
  Settings settings;
};

UiState g;

// ---- chart ---------------------------------------------------------------
LRESULT ChartWndProc(HWND hwnd, UINT msg, WPARAM wp, LPARAM lp) {
  switch (msg) {
    case WM_CLOSE:
      ::DestroyWindow(hwnd);
      g_chartHwnd = nullptr;
      return 0;
    case WM_DESTROY:
      g_chartHwnd = nullptr;
      return 0;
    case WM_ERASEBKGND:
      return 1;
    case WM_PAINT: {
      PAINTSTRUCT ps;
      HDC dc = ::BeginPaint(hwnd, &ps);
      RECT rc;
      ::GetClientRect(hwnd, &rc);
      HBRUSH white = ::CreateSolidBrush(RGB(255, 255, 255));
      ::FillRect(dc, &rc, white);
      ::DeleteObject(white);

      if (!g_chartValues.empty()) {
        const int padL = 56, padR = 24, padT = 40, padB = 56;
        const int w = rc.right - rc.left;
        const int h = rc.bottom - rc.top;
        const int plotW = w - padL - padR;
        const int plotH = h - padT - padB;
        if (plotW > 10 && plotH > 10) {
          double vmax = 0.0;
          for (double v : g_chartValues) vmax = std::max(vmax, v);
          if (vmax <= 0.0) vmax = 1.0;

          HPEN axis = ::CreatePen(PS_SOLID, 1, RGB(60, 60, 60));
          HGDIOBJ oldPen = ::SelectObject(dc, axis);
          HGDIOBJ oldBr = ::SelectObject(dc, GetStockObject(NULL_BRUSH));
          ::MoveToEx(dc, padL, padT, nullptr);
          ::LineTo(dc, padL, padT + plotH);
          ::LineTo(dc, padL + plotW, padT + plotH);

          HFONT font = ::CreateFontW(-14, 0, 0, 0, FW_NORMAL, 0, 0, 0,
                                     DEFAULT_CHARSET, OUT_DEFAULT_PRECIS,
                                     CLIP_DEFAULT_PRECIS, DEFAULT_QUALITY,
                                     DEFAULT_PITCH, L"Segoe UI");
          HGDIOBJ oldFont = ::SelectObject(dc, font);
          SetBkMode(dc, TRANSPARENT);
          for (int gg = 0; gg <= 4; ++gg) {
            double frac = static_cast<double>(gg) / 4.0;
            int y = padT + plotH - static_cast<int>(frac * plotH + 0.5);
            char buf[32];
            std::snprintf(buf, sizeof(buf), "%.0f", vmax * frac);
            ::TextOutA(dc, padL - 46, y - 8, buf,
                       static_cast<int>(std::strlen(buf)));
            if (gg > 0) {
              ::MoveToEx(dc, padL, y, nullptr);
              ::LineTo(dc, padL + plotW, y);
            }
          }

          int n = static_cast<int>(g_chartValues.size());
          if (n > 32) n = 32;
          HPEN line = ::CreatePen(PS_SOLID, 2, RGB(0, 102, 204));
          ::SelectObject(dc, line);
          POINT pts[32] = {};
          for (int i = 0; i < n; ++i) {
            pts[i].x = padL + (n > 1
                                    ? static_cast<int>((static_cast<double>(i) /
                                                         (n - 1)) *
                                                        plotW +
                                                       0.5)
                                    : plotW / 2);
            pts[i].y = padT + plotH -
                       static_cast<int>((g_chartValues[i] / vmax) * plotH + 0.5);
          }
          ::Polyline(dc, pts, n);

          for (int i = 0; i < n; ++i) {
            const std::string& lbl = g_chartLabels[i];
            int cx = pts[i].x - static_cast<int>(lbl.size()) * 4;
            if (cx < padL) cx = padL;
            ::TextOutA(dc, cx, padT + plotH + 8, lbl.c_str(),
                       static_cast<int>(lbl.size()));
          }

          HFONT titleFont = ::CreateFontW(-18, 0, 0, 0, FW_BOLD, 0, 0, 0,
                                         DEFAULT_CHARSET, OUT_DEFAULT_PRECIS,
                                         CLIP_DEFAULT_PRECIS, DEFAULT_QUALITY,
                                         DEFAULT_PITCH, L"Segoe UI");
          ::SelectObject(dc, titleFont);
          const char* chartTitle = "Test scores (points)";
          ::TextOutA(dc, padL, 8, chartTitle,
                     static_cast<int>(std::strlen(chartTitle)));

          ::SelectObject(dc, oldFont);
          ::SelectObject(dc, oldPen);
          ::SelectObject(dc, oldBr);
          ::DeleteObject(axis);
          ::DeleteObject(line);
          ::DeleteObject(font);
          ::DeleteObject(titleFont);
        }
      }
      ::EndPaint(hwnd, &ps);
      return 0;
    }
  }
  return ::DefWindowProcW(hwnd, msg, wp, lp);
}

void ShowChart(const std::vector<TestResult>& results, double composite) {
  g_chartLabels.clear();
  g_chartValues.clear();
  for (const auto& r : results) {
    if (r.testId == "composite") continue;
    g_chartLabels.push_back(r.label);
    g_chartValues.push_back(r.score);
  }
  g_chartLabels.push_back("Composite");
  g_chartValues.push_back(composite);

  static bool chartClassRegistered = false;
  if (!chartClassRegistered) {
    WNDCLASSEXW wc = {};
    wc.cbSize = sizeof(wc);
    wc.lpfnWndProc = ChartWndProc;
    wc.hInstance = ::GetModuleHandleW(nullptr);
    wc.lpszClassName = L"NitroTacChart";
    wc.hIcon = ::LoadIconW(nullptr, IDI_APPLICATION);
    wc.hCursor = ::LoadCursorW(nullptr, IDC_ARROW);
    wc.hbrBackground = nullptr;
    if (::RegisterClassExW(&wc) != 0) chartClassRegistered = true;
  }
  if (g_chartHwnd != nullptr) ::DestroyWindow(g_chartHwnd);
  g_chartHwnd = nullptr;

  g_chartHwnd = ::CreateWindowExW(
      0, L"NitroTacChart", L"NITRO TAC - scores",
      WS_POPUP | WS_CAPTION | WS_SYSMENU | WS_BORDER,
      ::GetSystemMetrics(SM_CXSCREEN) / 2 - 320,
      ::GetSystemMetrics(SM_CYSCREEN) / 2 - 210, 640, 420, nullptr, nullptr,
      ::GetModuleHandleW(nullptr), nullptr);
  if (g_chartHwnd != nullptr) ::ShowWindow(g_chartHwnd, SW_SHOW);
}

// ---- results / history helpers -------------------------------------------
void RefreshResultsList(HWND list, const std::vector<TestResult>& results,
                       double composite) {
  ::SendMessageW(list, LVM_DELETEALLITEMS, 0, 0);
  for (const auto& r : results) {
    if (r.testId == "composite") continue;
    const int count = static_cast<int>(::SendMessageW(list, LVM_GETITEMCOUNT, 0, 0));
    const int idx = InsertListItem(list, count, r.label);
    char buf[64];
    std::snprintf(buf, sizeof(buf), "%.1f", r.score);
    SetListItemText(list, idx, 1, buf);
    std::snprintf(buf, sizeof(buf), "%.2f", r.meanThroughput);
    SetListItemText(list, idx, 2, buf);
    std::snprintf(buf, sizeof(buf), "%.1f", r.fps);
    SetListItemText(list, idx, 3, buf);
    std::snprintf(buf, sizeof(buf), "%d", r.repeats);
    SetListItemText(list, idx, 4, buf);
  }
  if (composite > 0.0) {
    const int count = static_cast<int>(::SendMessageW(list, LVM_GETITEMCOUNT, 0, 0));
    const int idx = InsertListItem(list, count, "COMPOSITE");
    char buf[64];
    std::snprintf(buf, sizeof(buf), "%.1f", composite);
    SetListItemText(list, idx, 1, buf);
  }
}

void RefreshHistoryList(HWND list) {
  ::SendMessageW(list, LVM_DELETEALLITEMS, 0, 0);
  History h = History::Load();
  for (const auto& r : h.Runs()) {
    const int count = static_cast<int>(::SendMessageW(list, LVM_GETITEMCOUNT, 0, 0));
    const int idx = InsertListItem(list, count, r.TimeString());
    char buf[256];
    std::snprintf(buf, sizeof(buf), "%s", r.gpuVendor.c_str());
    SetListItemText(list, idx, 1, buf);
    std::snprintf(buf, sizeof(buf), "%dx%d", r.width, r.height);
    SetListItemText(list, idx, 2, buf);
    std::snprintf(buf, sizeof(buf), "%.1f", r.composite);
    SetListItemText(list, idx, 3, buf);
  }
}

void ApplySettingsFromCombos() {
  int sel = static_cast<int>(::SendMessageA(g.resCombo, CB_GETCURSEL, 0, 0));
  if (sel == 1) {
    g.settings.width = 2560;
    g.settings.height = 1440;
  } else if (sel == 2) {
    g.settings.width = 3840;
    g.settings.height = 2160;
  } else {
    g.settings.width = 1920;
    g.settings.height = 1080;
  }
  g.settings.repeats =
      static_cast<int>(::SendMessageA(g.repCombo, CB_GETCURSEL, 0, 0)) + 1;
}

void SyncCombosToSettings() {
  int sel = 0;
  if (g.settings.width == 2560) sel = 1;
  if (g.settings.width == 3840) sel = 2;
  ::SendMessageA(g.resCombo, CB_SETCURSEL, sel, 0);
  ::SendMessageA(g.repCombo, CB_SETCURSEL,
                 std::min(std::max(g.settings.repeats, 1), 5) - 1, 0);
}

// ---- layout --------------------------------------------------------------
void LayoutPanels(HWND hwnd) {
  if (g.tab == nullptr) return;
  RECT rc;
  ::GetClientRect(hwnd, &rc);
  int contentX = 12, contentY = 44;
  int contentW = rc.right - rc.left - 24;
  int contentH = rc.bottom - rc.top - 56;

  HWND panels[5] = {g.testsPanel, g.resultsPanel, g.historyPanel,
                   g.settingsPanel, g.infoPanel};
  int cur = TabCtrl_GetCurSel(g.tab);
  if (cur < 0) cur = 0;
  for (int i = 0; i < 5; ++i) {
    if (panels[i] == nullptr) continue;
    ::MoveWindow(panels[i], contentX, contentY, contentW, contentH, FALSE);
    ::ShowWindow(panels[i], i == cur ? SW_SHOW : SW_HIDE);
  }

  int iw = contentW;
  int ih = contentH;
  if (cur == 0) {
    int x = 12, y = 10;
    for (int i = 0; i < 7; ++i) {
      ::MoveWindow(g.check[i], x, y, iw / 2 - 20, 22, TRUE);
      y += 26;
      if (i == 2) {
        x = iw / 2 + 8;
        y = 10;
      }
    }
    ::MoveWindow(g.runBtn, 12, y + 8, 160, 28, TRUE);
    ::MoveWindow(g.cancelBtn, 184, y + 8, 120, 28, TRUE);
    int py = y + 48;
    ::MoveWindow(g.progress, 12, py, iw - 24, 20, TRUE);
    ::MoveWindow(g.status, 12, py + 28, iw - 24, 40, TRUE);
  } else if (cur == 1) {
    ::MoveWindow(g.resultsList, 8, 8, iw - 16, ih - 52, TRUE);
    ::MoveWindow(g.saveCsvBtn, 8, ih - 36, 160, 28, TRUE);
    ::MoveWindow(g.chartBtn, 176, ih - 36, 140, 28, TRUE);
  } else if (cur == 2) {
    ::MoveWindow(g.historyList, 8, 8, iw - 16, ih - 52, TRUE);
    ::MoveWindow(g.histDelBtn, 8, ih - 36, 120, 28, TRUE);
    ::MoveWindow(g.histSaveBtn, 136, ih - 36, 160, 28, TRUE);
  } else if (cur == 3) {
    ::MoveWindow(g.resCombo, 240, 14, iw - 260, 24, TRUE);
    ::MoveWindow(g.repCombo, 240, 52, 120, 24, TRUE);
  } else {
    ::MoveWindow(g.infoText, 8, 8, iw - 16, ih - 16, TRUE);
  }
}

// ---- worker thread -------------------------------------------------------
struct WorkerArg {
  HINSTANCE instance;
  HWND mainHwnd;
  GpuInfo gpuInfo;
  Settings settings;
  std::vector<TestId> ids;
};

struct WorkerResult {
  std::vector<TestResult> results;
  double composite = 0.0;
};

DWORD WINAPI BenchThread(LPVOID ctx) {
  WorkerArg* arg = static_cast<WorkerArg*>(ctx);
  GpuInfo info = arg->gpuInfo;
  BenchmarkEngine engine(arg->instance);
  RunOptions opts;
  opts.width = arg->settings.width;
  opts.height = arg->settings.height;
  opts.repeats = arg->settings.repeats;

  auto out = new WorkerResult();
  if (engine.Start(opts, &info)) {
    // The progress callback also watches the global cancel flag, so the
    // "Cancel" button stops the run without touching the engine from the
    // UI thread.
    auto progress = [arg, &engine](int done, int total,
                                   const std::string& label) {
      if (g_cancelRequested.load()) engine.Cancel();
      int* p = new int[2];
      p[0] = done;
      p[1] = total;
      ::PostMessageA(arg->mainHwnd, WM_APP_PROGRESS,
                     reinterpret_cast<WPARAM>(p), 0);
      if (!label.empty()) {
        char* copy = new char[label.size() + 1];
        std::memcpy(copy, label.c_str(), label.size() + 1);
        ::PostMessageA(arg->mainHwnd, WM_APP_TESTNAME,
                       reinterpret_cast<WPARAM>(copy), 0);
      }
    };
    out->results = engine.RunAll(arg->ids, progress);
    for (const auto& r : out->results) {
      if (r.testId == "composite") out->composite = r.score;
    }
  }

  ::PostMessageA(arg->mainHwnd, WM_APP_DONE,
                 reinterpret_cast<WPARAM>(out), 0);
  delete arg;
  return 0;
}

// ---- main window ----------------------------------------------------------
LRESULT CALLBACK MainWndProc(HWND hwnd, UINT msg, WPARAM wp, LPARAM lp) {
  switch (msg) {
    case WM_CREATE: {
      g.hwnd = hwnd;

      g.uiFont = ::CreateFontW(-14, 0, 0, 0, FW_NORMAL, 0, 0, 0,
                               DEFAULT_CHARSET, OUT_DEFAULT_PRECIS,
                               CLIP_DEFAULT_PRECIS, CLEARTYPE_QUALITY,
                               DEFAULT_PITCH | FF_SWISS, L"Segoe UI");
      auto applyFont = [](HWND h) {
        if (h != nullptr && g.uiFont != nullptr) {
          ::SendMessageW(h, WM_SETFONT, reinterpret_cast<WPARAM>(g.uiFont), TRUE);
        }
      };

      g.menu = ::CreateMenu();
      HMENU mRun = ::CreateMenu();
      ::AppendMenuW(mRun, MF_STRING, kMenuRun, L"Run Benchmark");
      ::AppendMenuW(mRun, MF_STRING, kMenuCsv, L"Save CSV...");
      ::AppendMenuW(mRun, MF_SEPARATOR, 0, nullptr);
      ::AppendMenuW(mRun, MF_STRING, kMenuExit, L"Exit");
      ::AppendMenuW(g.menu, MF_POPUP,
                    reinterpret_cast<UINT_PTR>(mRun), L"Run");
      HMENU mHelp = ::CreateMenu();
      ::AppendMenuW(mHelp, MF_STRING, kMenuAbout, L"About NITRO TAC");
      ::AppendMenuW(g.menu, MF_POPUP,
                    reinterpret_cast<UINT_PTR>(mHelp), L"Help");
      ::SetMenu(hwnd, g.menu);

      HMODULE mod = ::GetModuleHandleW(nullptr);

      g.tab = ::CreateWindowExW(0, WC_TABCONTROLW, L"",
                                WS_CHILD | WS_VISIBLE | WS_CLIPSIBLINGS,
                                0, 0, 600, 500, hwnd, CtrlId(kIdTab), mod,
                                nullptr);
      applyFont(g.tab);
      InsertTabItem(g.tab, 0, L"Tests");
      InsertTabItem(g.tab, 1, L"Results");
      InsertTabItem(g.tab, 2, L"History");
      InsertTabItem(g.tab, 3, L"Settings");
      InsertTabItem(g.tab, 4, L"Info");

      // ---- Tests tab
      g.testsPanel = ::CreateWindowExW(WS_EX_CONTROLPARENT, L"NitroTacPanel", L"",
                                       WS_CHILD | WS_VISIBLE, 0, 0, 10, 10,
                                       hwnd, nullptr, mod, nullptr);
      const wchar_t* testNames[7] = {L"2D Fill Rate", L"3D Vertex", L"3D Fragment",
                                     L"3D Texture", L"3D Bandwidth", L"Heavy Vertex",
                                     L"All (Composite)"};
      for (int i = 0; i < 7; ++i) {
        g.check[i] = ::CreateWindowExW(
            0, L"BUTTON", testNames[i],
            BS_AUTOCHECKBOX | WS_CHILD | WS_VISIBLE | WS_TABSTOP,
            10, 10, 220, 22, g.testsPanel, CtrlId(300 + i), mod, nullptr);
        applyFont(g.check[i]);
        ::SendMessageW(g.check[i], BM_SETCHECK, BST_CHECKED, 0);
      }
      g.runBtn = ::CreateWindowExW(0, L"BUTTON", L"Run Benchmark",
                                   BS_PUSHBUTTON | WS_CHILD | WS_VISIBLE |
                                       WS_TABSTOP,
                                   10, 200, 160, 28, g.testsPanel,
                                   CtrlId(kIdRunBtn), mod, nullptr);
      applyFont(g.runBtn);
      g.cancelBtn = ::CreateWindowExW(0, L"BUTTON", L"Cancel",
                                      BS_PUSHBUTTON | WS_CHILD | WS_VISIBLE |
                                          WS_TABSTOP,
                                      182, 200, 120, 28, g.testsPanel,
                                      CtrlId(kIdCancelBtn), mod, nullptr);
      applyFont(g.cancelBtn);
      ::EnableWindow(g.cancelBtn, FALSE);
      g.progress = ::CreateWindowExW(0, PROGRESS_CLASSW, L"",
                                     WS_CHILD | WS_VISIBLE | PBS_SMOOTH,
                                     10, 238, 560, 20, g.testsPanel,
                                     CtrlId(kIdProgress), mod, nullptr);
      g.status = ::CreateWindowExW(0, L"STATIC", L"Ready.",
                                   WS_CHILD | WS_VISIBLE | SS_LEFT, 10, 262,
                                   560, 40, g.testsPanel, CtrlId(kIdStatus),
                                   mod, nullptr);
      applyFont(g.status);

      // ---- Results tab
      g.resultsPanel = ::CreateWindowExW(WS_EX_CONTROLPARENT, L"NitroTacPanel",
                                         L"", WS_CHILD, 0, 0, 10, 10, hwnd,
                                         nullptr, mod, nullptr);
      g.resultsList = ::CreateWindowExW(
          0, WC_LISTVIEWW, L"",
          LVS_REPORT | LVS_SINGLESEL | WS_CHILD | WS_VISIBLE | WS_BORDER,
          8, 8, 540, 300, g.resultsPanel, CtrlId(kIdResultsList), mod, nullptr);
      applyFont(g.resultsList);
      ::SendMessageW(g.resultsList, LVM_SETEXTENDEDLISTVIEWSTYLE, 0,
                     LVS_EX_FULLROWSELECT | LVS_EX_GRIDLINES);
      {
        const wchar_t* cols[5] = {L"Test", L"Score", L"Mean", L"FPS", L"Rep"};
        const int widths[5] = {160, 110, 120, 100, 70};
        for (int c = 0; c < 5; ++c) {
          InsertListColumn(g.resultsList, c, cols[c], widths[c]);
        }
      }
      g.saveCsvBtn = ::CreateWindowExW(0, L"BUTTON", L"Save CSV...",
                                       BS_PUSHBUTTON | WS_CHILD | WS_VISIBLE,
                                       8, 320, 160, 28, g.resultsPanel,
                                       CtrlId(kIdSaveCsv), mod, nullptr);
      applyFont(g.saveCsvBtn);
      g.chartBtn = ::CreateWindowExW(0, L"BUTTON", L"Plot Chart",
                                     BS_PUSHBUTTON | WS_CHILD | WS_VISIBLE,
                                     176, 320, 140, 28, g.resultsPanel,
                                     CtrlId(kIdChart), mod, nullptr);
      applyFont(g.chartBtn);

      // ---- History tab
      g.historyPanel = ::CreateWindowExW(WS_EX_CONTROLPARENT, L"NitroTacPanel",
                                         L"", WS_CHILD, 0, 0, 10, 10, hwnd,
                                         nullptr, mod, nullptr);
      g.historyList = ::CreateWindowExW(
          0, WC_LISTVIEWW, L"",
          LVS_REPORT | LVS_SINGLESEL | WS_CHILD | WS_VISIBLE | WS_BORDER,
          8, 8, 540, 300, g.historyPanel, CtrlId(kIdHistoryList), mod, nullptr);
      applyFont(g.historyList);
      ::SendMessageW(g.historyList, LVM_SETEXTENDEDLISTVIEWSTYLE, 0,
                     LVS_EX_FULLROWSELECT | LVS_EX_GRIDLINES);
      {
        const wchar_t* cols[4] = {L"Time", L"GPU", L"Resolution", L"Composite"};
        const int widths[4] = {150, 200, 110, 100};
        for (int c = 0; c < 4; ++c) {
          InsertListColumn(g.historyList, c, cols[c], widths[c]);
        }
      }
      g.histDelBtn = ::CreateWindowExW(0, L"BUTTON", L"Delete Selected",
                                       BS_PUSHBUTTON | WS_CHILD | WS_VISIBLE,
                                       8, 320, 120, 28, g.historyPanel,
                                       CtrlId(kIdHistoryDel), mod, nullptr);
      applyFont(g.histDelBtn);
      g.histSaveBtn = ::CreateWindowExW(0, L"BUTTON", L"Save CSV...",
                                        BS_PUSHBUTTON | WS_CHILD | WS_VISIBLE,
                                        136, 320, 160, 28, g.historyPanel,
                                        CtrlId(kIdHistorySave), mod, nullptr);
      applyFont(g.histSaveBtn);

      // ---- Settings tab
      g.settingsPanel = ::CreateWindowExW(WS_EX_CONTROLPARENT, L"NitroTacPanel",
                                          L"", WS_CHILD, 0, 0, 10, 10, hwnd,
                                          nullptr, mod, nullptr);
      HWND resLbl = ::CreateWindowExW(
          0, L"STATIC", L"Resolution:", WS_CHILD | WS_VISIBLE | SS_RIGHT,
          20, 16, 210, 22, g.settingsPanel, nullptr, mod, nullptr);
      applyFont(resLbl);
      g.resCombo = ::CreateWindowExW(
          0, L"COMBOBOX", L"",
          CBS_DROPDOWNLIST | WS_CHILD | WS_VISIBLE | WS_TABSTOP | WS_VSCROLL,
          240, 14, 200, 200, g.settingsPanel, CtrlId(kIdResCombo), mod, nullptr);
      applyFont(g.resCombo);
      ::SendMessageW(g.resCombo, CB_ADDSTRING, 0,
                     reinterpret_cast<LPARAM>(L"1920 x 1080"));
      ::SendMessageW(g.resCombo, CB_ADDSTRING, 0,
                     reinterpret_cast<LPARAM>(L"2560 x 1440"));
      ::SendMessageW(g.resCombo, CB_ADDSTRING, 0,
                     reinterpret_cast<LPARAM>(L"3840 x 2160"));

      HWND repLbl = ::CreateWindowExW(
          0, L"STATIC", L"Repeats:", WS_CHILD | WS_VISIBLE | SS_RIGHT,
          20, 54, 210, 22, g.settingsPanel, nullptr, mod, nullptr);
      applyFont(repLbl);
      g.repCombo = ::CreateWindowExW(
          0, L"COMBOBOX", L"",
          CBS_DROPDOWNLIST | WS_CHILD | WS_VISIBLE | WS_TABSTOP | WS_VSCROLL,
          240, 52, 120, 200, g.settingsPanel, CtrlId(kIdRepCombo), mod, nullptr);
      applyFont(g.repCombo);
      for (int i = 1; i <= 5; ++i) {
        wchar_t buf[8];
        swprintf(buf, 8, L"%d", i);
        ::SendMessageW(g.repCombo, CB_ADDSTRING, 0,
                       reinterpret_cast<LPARAM>(buf));
      }

      // ---- Info tab
      g.infoPanel = ::CreateWindowExW(WS_EX_CONTROLPARENT, L"NitroTacPanel",
                                      L"", WS_CHILD, 0, 0, 10, 10, hwnd,
                                      nullptr, mod, nullptr);
      g.infoText = ::CreateWindowExW(0, L"EDIT", L"",
                                     WS_CHILD | WS_VISIBLE | ES_READONLY |
                                         ES_MULTILINE | ES_AUTOVSCROLL |
                                         WS_VSCROLL,
                                     8, 8, 540, 400, g.infoPanel,
                                     CtrlId(kIdInfoText), mod, nullptr);
      applyFont(g.infoText);
      {
        std::string s = NormalizeNewlines(FormatGpuInfo(g.gpuInfo));
        std::wstring ws = Utf8ToWide(s.c_str());
        ::SendMessageW(g.infoText, WM_SETTEXT, 0,
                       reinterpret_cast<LPARAM>(ws.c_str()));
      }

      LoadSettings(&g.settings);
      SyncCombosToSettings();
      RefreshHistoryList(g.historyList);
      LayoutPanels(hwnd);
      return 0;
    }

    case WM_COMMAND: {
      int id = static_cast<int>(LOWORD(wp));
      int code = static_cast<int>(HIWORD(wp));
      if ((id == kIdResCombo || id == kIdRepCombo) && code == CBN_SELCHANGE) {
        ApplySettingsFromCombos();
        SaveSettings(g.settings);
        return 0;
      }
      switch (id) {
        case kIdRunBtn: {
          if (g.running) return 0;
          std::vector<TestId> ids;
          if (IsChecked(g.check[0])) ids.push_back(TestId::k2DFill);
          if (IsChecked(g.check[1])) ids.push_back(TestId::kVertex);
          if (IsChecked(g.check[2])) ids.push_back(TestId::kFragment);
          if (IsChecked(g.check[3])) ids.push_back(TestId::kTexture);
          if (IsChecked(g.check[4])) ids.push_back(TestId::kBandwidth);
          if (IsChecked(g.check[5])) ids.push_back(TestId::kVertexHeavy);
          if (IsChecked(g.check[6])) ids.push_back(TestId::kComposite);
          if (ids.empty()) {
            ::SetWindowTextW(g.status, L"Select at least one test.");
            return 0;
          }
          ApplySettingsFromCombos();
          SaveSettings(g.settings);

          g.running = true;
          g_cancelRequested = false;
          ::EnableWindow(g.runBtn, FALSE);
          ::EnableWindow(g.cancelBtn, TRUE);
          ::SetWindowTextW(g.status, L"Starting benchmark...");

          auto* arg = new WorkerArg{::GetModuleHandleW(nullptr), hwnd,
                                    g.gpuInfo, g.settings, ids};
          unsigned long tid = 0;
          HANDLE th = ::CreateThread(nullptr, 0, BenchThread, arg, 0, &tid);
          if (th == nullptr) {
            delete arg;
            g.running = false;
            ::EnableWindow(g.runBtn, TRUE);
            ::EnableWindow(g.cancelBtn, FALSE);
            ::SetWindowTextW(g.status, L"Could not start the worker thread.");
            return 0;
          }
          if (g.workerThread != nullptr) ::CloseHandle(g.workerThread);
          g.workerThread = th;
          return 0;
        }

        case kIdCancelBtn:
          g_cancelRequested = true;
          ::SetWindowTextW(g.status, L"Cancelling...");
          return 0;

        case kIdSaveCsv: {
          char file[MAX_PATH] = "benchmark.csv";
          OPENFILENAMEA ofn = {};
          ofn.lStructSize = sizeof(ofn);
          ofn.hwndOwner = hwnd;
          ofn.lpstrFilter = "CSV files\0*.csv\0All files\0*.*\0";
          ofn.lpstrFile = file;
          ofn.nMaxFile = sizeof(file);
          ofn.lpstrDefExt = "csv";
          ofn.Flags = OFN_HIDEREADONLY | OFN_OVERWRITEPROMPT;
          if (::GetSaveFileNameA(&ofn)) {
            WriteCsvFile(file, GpuLine(g.gpuInfo), g.lastResults,
                        g.lastComposite);
            ::SetWindowTextW(g.status, L"CSV saved.");
          }
          return 0;
        }

        case kIdChart:
          if (!g.lastResults.empty()) ShowChart(g.lastResults, g.lastComposite);
          return 0;

        case kIdHistoryDel: {
          LRESULT idx =
              ListView_GetNextItem(g.historyList, -1, LVNI_SELECTED);
          if (idx >= 0) {
            History h = History::Load();
            if (h.RemoveAndSave(static_cast<size_t>(idx))) {
              RefreshHistoryList(g.historyList);
            } else {
              std::wstring werr = Utf8ToWide(h.LastError().c_str());
              ::SetWindowTextW(g.status, werr.c_str());
            }
          }
          return 0;
        }

        case kIdHistorySave: {
          char file[MAX_PATH] = "history.csv";
          OPENFILENAMEA ofn = {};
          ofn.lStructSize = sizeof(ofn);
          ofn.hwndOwner = hwnd;
          ofn.lpstrFilter = "CSV files\0*.csv\0All files\0*.*\0";
          ofn.lpstrFile = file;
          ofn.nMaxFile = sizeof(file);
          ofn.lpstrDefExt = "csv";
          ofn.Flags = OFN_HIDEREADONLY | OFN_OVERWRITEPROMPT;
          if (::GetSaveFileNameA(&ofn)) {
            History h = History::Load();
            FILE* f = std::fopen(file, "w");
            if (f != nullptr) {
              std::fprintf(f, "timestamp,gpu,resolution,composite\n");
              for (const auto& r : h.Runs()) {
                std::fprintf(f, "%s,\"%s\",%dx%d,%.1f\n",
                             r.TimeString().c_str(), r.gpuVendor.c_str(),
                             r.width, r.height, r.composite);
              }
              std::fclose(f);
            }
          }
          return 0;
        }

        case kMenuRun:
          ::SendMessageW(hwnd, WM_COMMAND, MAKEWPARAM(kIdRunBtn, 0), 0);
          return 0;
        case kMenuCsv:
          ::SendMessageW(hwnd, WM_COMMAND, MAKEWPARAM(kIdSaveCsv, 0), 0);
          return 0;
        case kMenuExit:
          ::PostMessageW(hwnd, WM_CLOSE, 0, 0);
          return 0;
        case kMenuAbout:
          ::MessageBoxW(
              hwnd,
              L"NITRO TAC 1.1.0\n\n"
              L"A clean-room GPU benchmark for OpenGL 3.3 core.\n"
              L"Seven tests, local statistics, no accounts, no cloud.\n"
              L"Score scale: 1000 points = reference baseline "
              L"(mid-2017 mid-tier GPU class).",
              L"About NITRO TAC", MB_OK | MB_ICONINFORMATION);
          return 0;
      }
      return 0;
    }

    case WM_APP_PROGRESS: {
      int* p = reinterpret_cast<int*>(wp);
      if (p != nullptr) {
        int done = p[0], total = p[1];
        delete[] p;
        int pct = total > 0
                      ? static_cast<int>(100.0 * done / total)
                      : 0;
        ::SendMessageW(g.progress, PBM_SETRANGE, 0, MAKELONG(0, 100));
        ::SendMessageW(g.progress, PBM_SETPOS, pct, 0);
      }
      return 0;
    }

    case WM_APP_TESTNAME: {
      char* name = reinterpret_cast<char*>(wp);
      if (name != nullptr) {
        char buf[160];
        std::snprintf(buf, sizeof(buf), "Running: %s", name);
        std::wstring ws = Utf8ToWide(buf);
        ::SetWindowTextW(g.status, ws.c_str());
        delete[] name;
      }
      return 0;
    }

    case WM_APP_DONE: {
      auto* out = reinterpret_cast<WorkerResult*>(wp);
      if (g.workerThread != nullptr) {
        ::CloseHandle(g.workerThread);
        g.workerThread = nullptr;
      }
      std::vector<TestResult> freshResults;
      double composite = 0.0;
      if (out != nullptr) {
        freshResults = std::move(out->results);
        composite = out->composite;
        delete out;
      }
      g.lastResults = std::move(freshResults);
      g.lastComposite = composite;
      g.running = false;
      g_cancelRequested = false;
      ::EnableWindow(g.runBtn, TRUE);
      ::EnableWindow(g.cancelBtn, FALSE);
      if (composite > 0.0 || !g.lastResults.empty()) {
        char buf[160];
        std::snprintf(buf, sizeof(buf), "Done. Composite: %.1f points.",
                      composite);
        std::wstring ws = Utf8ToWide(buf);
        ::SetWindowTextW(g.status, ws.c_str());
        RunRecord rec;
        rec.timestamp = static_cast<long long>(std::time(nullptr));
        rec.gpuVendor = g.gpuInfo.vendor;
        rec.gpuModel = g.gpuInfo.renderer;
        rec.driver = g.gpuInfo.driverVersion;
        rec.api = "OpenGL " + std::to_string(g.gpuInfo.glMajor) + "." +
                  std::to_string(g.gpuInfo.glMinor);
        rec.width = g.settings.width;
        rec.height = g.settings.height;
        rec.repeats = g.settings.repeats;
        rec.composite = composite;
        for (const auto& r : g.lastResults) {
          if (r.testId != "composite") rec.tests.push_back(r);
        }
        History h = History::Load();
        h.AddAndSave(rec);
        RefreshHistoryList(g.historyList);
      } else {
        ::SetWindowTextW(g.status, L"Benchmark failed or was cancelled.");
      }
      RefreshResultsList(g.resultsList, g.lastResults, composite);
      TabCtrl_SetCurSel(g.tab, 1);
      LayoutPanels(hwnd);
      return 0;
    }

    case WM_NOTIFY: {
      auto* nm = reinterpret_cast<LPNMHDR>(lp);
      if (nm != nullptr && nm->idFrom == kIdTab && nm->code == TCN_SELCHANGE) {
        LayoutPanels(hwnd);
        return 0;
      }
      break;
    }

    case WM_CLOSE:
      if (g.workerThread != nullptr) {
        g_cancelRequested = true;
        ::WaitForSingleObject(g.workerThread, 5000);
        ::CloseHandle(g.workerThread);
        g.workerThread = nullptr;
      }
      ::DestroyWindow(hwnd);
      return 0;

    case WM_SIZE:
      ::MoveWindow(g.tab, 0, 0, LOWORD(lp), HIWORD(lp), TRUE);
      LayoutPanels(hwnd);
      return 0;

    case WM_DESTROY:
      if (g.uiFont != nullptr) {
        ::DeleteObject(g.uiFont);
        g.uiFont = nullptr;
      }
      ::PostQuitMessage(0);
      return 0;
  }
  return ::DefWindowProcW(hwnd, msg, wp, lp);
}

} // namespace

// ---- public entry point (namespace tac, not anonymous) ------------------
int RunUi(HINSTANCE hInstance, const GpuInfo& gpuInfo) {
  INITCOMMONCONTROLSEX icc = {};
  icc.dwSize = sizeof(icc);
  icc.dwICC = ICC_TAB_CLASSES | ICC_LISTVIEW_CLASSES | ICC_PROGRESS_CLASS |
              ICC_STANDARD_CLASSES;
  ::InitCommonControlsEx(&icc);

  g.gpuInfo = gpuInfo;
  LoadSettings(&g.settings);

  WNDCLASSEXW pwc = {};
  pwc.cbSize = sizeof(pwc);
  pwc.lpfnWndProc = PanelWndProc;
  pwc.hInstance = hInstance;
  pwc.lpszClassName = L"NitroTacPanel";
  pwc.hCursor = ::LoadCursorW(nullptr, IDC_ARROW);
  pwc.hbrBackground = reinterpret_cast<HBRUSH>(COLOR_WINDOW + 1);
  ::RegisterClassExW(&pwc);

  WNDCLASSEXW wc = {};
  wc.cbSize = sizeof(wc);
  wc.lpfnWndProc = MainWndProc;
  wc.hInstance = hInstance;
  wc.lpszClassName = L"NitroTacMain";
  wc.hIcon = ::LoadIconW(nullptr, IDI_APPLICATION);
  wc.hCursor = ::LoadCursorW(nullptr, IDC_ARROW);
  wc.hbrBackground = reinterpret_cast<HBRUSH>(COLOR_WINDOW + 1);
  wc.style = CS_HREDRAW | CS_VREDRAW;
  if (::RegisterClassExW(&wc) == 0) return 0;

  HWND hwnd = ::CreateWindowExW(0, L"NitroTacMain",
                                 L"NITRO TAC 1.1.0 - GPU Benchmark",
                                 WS_OVERLAPPEDWINDOW, CW_USEDEFAULT,
                                 CW_USEDEFAULT, 720, 560, nullptr, nullptr,
                                 hInstance, nullptr);
  if (hwnd == nullptr) return 1;
  ::ShowWindow(hwnd, SW_SHOW);
  ::UpdateWindow(hwnd);

  MSG m;
  while (::GetMessageW(&m, nullptr, 0, 0) > 0) {
    ::TranslateMessage(&m);
    ::DispatchMessageW(&m);
  }
  return 0;
}

} // namespace tac
