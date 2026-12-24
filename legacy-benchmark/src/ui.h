// NITRO TAC 1.1.0
// ui.h — Win32 GUI: tabbed main window, test list, progress, results table,
// line chart, history, settings, about.
#pragma once

#include <windows.h>

#include "history.h"
#include "tests.h"

namespace tac {

struct GpuInfo;

// Creates the main window and runs the message loop.
// Returns the process exit code (0 ok, 2 no GPU/GL).
int RunUi(HINSTANCE hInstance, const GpuInfo& gpuInfo);

// Settings persisted in memory; Settings tab edits these.
struct Settings {
  int width = 1920;
  int height = 1080;
  int repeats = 3;   // 1..5
};

} // namespace tac
