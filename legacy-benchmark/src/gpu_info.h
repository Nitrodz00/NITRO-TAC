// NITRO TAC 1.1.0
// gpu_info.h — GPU/driver information gathering (WGL + Windows registry).
#pragma once
#include <cstdint>
#include <string>

namespace tac {

struct GpuInfo {
  std::string vendor;
  std::string renderer;
  std::string driverVersion;   // from WGL "GL_VERSION" or registry
  std::string glVersion;       // glGet GL_VERSION
  int glMajor = 0;
  int glMinor = 0;
  int maxTextureSize = 0;
  int maxRenderbufferSize = 0;
  // CPU / OS context lines (best effort)
  std::string cpu;
  std::string os;
  int64_t totalRamGb = 0;
  int64_t gpuRamMb = 0;

  bool ok = false;             // filled successfully
  std::string error;          // reason when ok == false
};

// Queries the Windows registry + GL for adapter/driver info.
// Never throws. Fills .error on failure.
GpuInfo GatherGpuInfo();

// Formats the info as a multi-line human-readable string.
std::string FormatGpuInfo(const GpuInfo&);

} // namespace tac
