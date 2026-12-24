// NITRO TAC 1.1.0
// main.cpp — Entry point. Gathers GPU info, probes OpenGL, then launches the
// GUI. Exit codes: 0 = ok, 2 = no usable GPU / OpenGL context.
#include <windows.h>

#include "gpu_info.h"
#include "ui.h"

#include <cstdio>
#include <string>
#include <vector>

int WINAPI wWinMain(HINSTANCE hInstance, HINSTANCE, LPWSTR, int) {
  using namespace tac;

  GpuInfo info = GatherGpuInfo();
  if (info.driverVersion.empty()) info.driverVersion = "n/a";

  // Probe the engine once: a hard failure means no usable GPU / OpenGL.
  BenchmarkEngine engine(hInstance);
  RunOptions probe;
  probe.width = 1280;
  probe.height = 720;
  probe.repeats = 1;
  const bool engineOk = engine.Start(probe, &info);
  if (!engineOk) {
    const std::string reason =
        "NITRO TAC requires an OpenGL 3.3 core context.\n\n"
        "This machine could not provide one:\n"
        "    " +
        engine.Error() + "\n\n"
        "Update the GPU driver, or run on a system with a recent "
        "dedicated or integrated GPU.";
    int n = static_cast<int>(reason.size()) + 1;
    std::vector<wchar_t> w(n * 2);
    MultiByteToWideChar(CP_UTF8, 0, reason.c_str(), -1, w.data(), n * 2);
    ::MessageBoxW(nullptr, w.data(), L"NITRO TAC — no usable GPU",
                  MB_OK | MB_ICONERROR);
    engine.Stop();
    return 2;
  }

  engine.Stop();
  return RunUi(hInstance, info);
}
