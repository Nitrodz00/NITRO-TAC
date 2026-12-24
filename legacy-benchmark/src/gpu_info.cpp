// NITRO TAC 1.1.0
// gpu_info.cpp — Gathers adapter/driver/CPU/OS/RAM info.
// Uses only standard Windows APIs: EnumDisplayDevices + DXGI + registry.
#include "gpu_info.h"

#include <windows.h>
#include <dxgi.h>
#include <cstdio>
#include <string>

#pragma comment(lib, "dxgi.lib")

namespace tac {
namespace {

// Wide string -> UTF-8 narrow (best effort).
std::string WToA(const wchar_t* w) {
  if (w == nullptr || *w == L'\0') return std::string();
  int n = WideCharToMultiByte(CP_UTF8, 0, w, -1, nullptr, 0, nullptr, nullptr);
  if (n <= 0) return std::string();
  std::string s(static_cast<size_t>(n - 1), '\0');
  WideCharToMultiByte(CP_UTF8, 0, w, -1, &s[0], n - 1, nullptr, nullptr);
  return s;
}

// Reads a REG_SZ value; returns "" when missing.
std::string ReadRegString(HKEY root, const wchar_t* subkey,
                          const wchar_t* value) {
  HKEY h = nullptr;
  if (RegOpenKeyExW(root, subkey, 0, KEY_READ | KEY_WOW64_64KEY,
                    &h) != ERROR_SUCCESS) {
    return std::string();
  }
  std::string out;
  wchar_t buf[1024];
  DWORD size = sizeof(buf);
  if (RegQueryValueExW(h, value, nullptr, nullptr,
                       reinterpret_cast<LPBYTE>(buf), &size) ==
      ERROR_SUCCESS) {
    out = WToA(buf);
  }
  RegCloseKey(h);
  return out;
}

// The primary display adapter's description string (e.g. "NVIDIA GeForce
// RTX 3060"). Falls back to the first adapter.
std::string GetPrimaryAdapter() {
  for (DWORD i = 0; ; ++i) {
    DISPLAY_DEVICEW d = {0};
    d.cb = sizeof(d);
    if (!EnumDisplayDevicesW(nullptr, i, &d, 0)) {
      return std::string();
    }
    if (i == 0 || (d.StateFlags & DISPLAY_DEVICE_PRIMARY_DEVICE)) {
      return WToA(d.DeviceString);
    }
  }
}

std::string GetPrimaryAdapterDriverVersion() {
  for (DWORD i = 0; ; ++i) {
    DISPLAY_DEVICEW d = {0};
    d.cb = sizeof(d);
    if (!EnumDisplayDevicesW(nullptr, i, &d, 0)) {
      return std::string();
    }
    if (i == 0 || (d.StateFlags & DISPLAY_DEVICE_PRIMARY_DEVICE)) {
      std::wstring key = d.DeviceKey;
      const std::wstring prefix = L"\\Registry\\Machine\\";
      if (key.size() > prefix.size() &&
          _wcsnicmp(key.c_str(), prefix.c_str(), prefix.size()) == 0) {
        key = key.substr(prefix.size());
        std::string v = ReadRegString(HKEY_LOCAL_MACHINE, key.c_str(),
                                      L"DriverVersion");
        if (!v.empty()) return v;
      }
      if (d.StateFlags & DISPLAY_DEVICE_PRIMARY_DEVICE) break;
    }
  }
  return ReadRegString(HKEY_LOCAL_MACHINE,
                       L"SYSTEM\\CurrentControlSet\\Control\\Video\\Card0\\0000",
                       L"DriverVersion");
}

// GPU memory (dedicated + shared) in MB via the DXGI adapter descriptor.
long long GetGpuRamMb() {
  IDXGIFactory* factory = nullptr;
  HRESULT hr =
      CreateDXGIFactory(__uuidof(IDXGIFactory),
                        reinterpret_cast<void**>(&factory));
  if (FAILED(hr) || factory == nullptr) return 0;
  long long total = 0;
  IDXGIAdapter* adapter = nullptr;
  hr = factory->EnumAdapters(0, &adapter);
  if (SUCCEEDED(hr) && adapter != nullptr) {
    DXGI_ADAPTER_DESC d = {};
    if (SUCCEEDED(adapter->GetDesc(&d))) {
      total = static_cast<long long>(d.DedicatedVideoMemory) /
                  (1024 * 1024) +
              static_cast<long long>(d.SharedSystemMemory) / (1024 * 1024);
    }
    adapter->Release();
  }
  factory->Release();
  return total;
}

} // namespace

GpuInfo GatherGpuInfo() {
  GpuInfo info;

  info.vendor = GetPrimaryAdapter();
  info.renderer = info.vendor;
  info.gpuRamMb = GetGpuRamMb();

  info.driverVersion = GetPrimaryAdapterDriverVersion();
  if (info.driverVersion.empty()) info.driverVersion = "n/a";

  ULONGLONG kb = 0;
  if (GetPhysicallyInstalledSystemMemory(&kb)) {
    info.totalRamGb = static_cast<int64_t>(kb / (1024 * 1024));
  }

  info.cpu = ReadRegString(
      HKEY_LOCAL_MACHINE,
      L"HARDWARE\\DESCRIPTION\\System\\CentralProcessor\\0",
      L"ProcessorNameString");
  if (info.cpu.empty()) info.cpu = "unknown";

  std::string os = ReadRegString(HKEY_LOCAL_MACHINE,
                                 L"SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion",
                                 L"ProductName");
  std::string build = ReadRegString(HKEY_LOCAL_MACHINE,
                                    L"SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion",
                                    L"CurrentBuildNumber");
  if (os.empty()) os = "Windows";
  if (!build.empty()) os += " (build " + build + ")";
  info.os = os;

  info.ok = !info.vendor.empty();
  if (!info.ok) info.error = "No display adapter detected";
  return info;
}

std::string FormatGpuInfo(const GpuInfo& i) {
  char buf[768];
  std::snprintf(buf, sizeof(buf),
                "GPU:             %s\n"
                "GPU memory:      %lld MB\n"
                "Driver:          %s\n"
                "OpenGL version:  %s (%d.%d)\n"
                "Max texture:     %d px\n"
                "Max renderbuf:   %d px\n"
                "CPU:             %s\n"
                "System RAM:      %lld GB\n"
                "OS:              %s\n",
                i.vendor.c_str(), i.gpuRamMb, i.driverVersion.c_str(),
                i.glVersion.c_str(), i.glMajor, i.glMinor,
                i.maxTextureSize, i.maxRenderbufferSize, i.cpu.c_str(),
                i.totalRamGb, i.os.c_str());
  return buf;
}

} // namespace tac
