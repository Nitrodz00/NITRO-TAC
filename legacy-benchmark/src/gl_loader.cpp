// NITRO TAC 1.1.0
// gl_loader.cpp — WGL context creation (OpenGL 3.3 core profile preferred,
// legacy fallback). No external dependencies.
#include "gl_loader.h"

#include <cstdio>
#include <cstring>
#include <windows.h>

// Attribute IDs from WGL_ARB_create_context. wglext.h does not always get
// included, so define them with fallback values.
#ifndef WGL_CONTEXT_MAJOR_VERSION_ARB
#define WGL_CONTEXT_MAJOR_VERSION_ARB 0x2091
#endif
#ifndef WGL_CONTEXT_MINOR_VERSION_ARB
#define WGL_CONTEXT_MINOR_VERSION_ARB 0x2092
#endif
#ifndef WGL_CONTEXT_PROFILE_MASK_ARB
#define WGL_CONTEXT_PROFILE_MASK_ARB 0x9126
#endif
#ifndef WGL_CONTEXT_CORE_PROFILE_BIT_ARB
#define WGL_CONTEXT_CORE_PROFILE_BIT_ARB 0x00000001
#endif

namespace gl {

PIXELFORMATDESCRIPTOR MakePfd() {
  PIXELFORMATDESCRIPTOR pfd = {};
  pfd.nSize = sizeof(PIXELFORMATDESCRIPTOR);
  pfd.nVersion = 1;
  pfd.dwFlags = PFD_DRAW_TO_WINDOW | PFD_SUPPORT_OPENGL | PFD_DOUBLEBUFFER;
  pfd.iPixelType = PFD_TYPE_RGBA;
  pfd.cColorBits = 32;
  pfd.cRedBits = 8;
  pfd.cGreenBits = 8;
  pfd.cBlueBits = 8;
  pfd.cAlphaBits = 8;
  pfd.cDepthBits = 24;
  pfd.cStencilBits = 8;
  pfd.iLayerType = PFD_MAIN_PLANE;
  return pfd;
}

bool Context::attach(HDC hdc_) {
  error[0] = 0;
  hdc = hdc_;
  if (hdc == nullptr) {
    std::snprintf(error, sizeof(error), "Invalid device context");
    return false;
  }

  const PIXELFORMATDESCRIPTOR pfd = MakePfd();
  const int pf = ChoosePixelFormat(hdc, &pfd);
  if (pf == 0) {
    std::snprintf(error, sizeof(error),
                  "No suitable OpenGL pixel format (ChoosePixelFormat failed)");
    return false;
  }
  if (!SetPixelFormat(hdc, pf, &pfd)) {
    std::snprintf(error, sizeof(error), "SetPixelFormat failed");
    return false;
  }

  HGLRC h = wglCreateContext(hdc);
  if (h == nullptr) {
    std::snprintf(error, sizeof(error),
                  "wglCreateContext failed - no OpenGL driver");
    return false;
  }

  if (!wglMakeCurrent(hdc, h)) {
    wglDeleteContext(h);
    std::snprintf(error, sizeof(error), "wglMakeCurrent failed");
    return false;
  }
  hglrc = h;
  owned = true;

  // Attempt a 3.3 core context; keep the legacy context on failure.
  using PFNWGLCREATECONTEXTATTRIBSARBPROC =
      HGLRC (APIENTRY*)(HDC, HGLRC, const int*);
  auto createAttribs =
      reinterpret_cast<PFNWGLCREATECONTEXTATTRIBSARBPROC>(
          wglGetProcAddress("wglCreateContextAttribsARB"));

  if (createAttribs != nullptr) {
    const int attribs[] = {
        WGL_CONTEXT_MAJOR_VERSION_ARB, 3,
        WGL_CONTEXT_MINOR_VERSION_ARB, 3,
        WGL_CONTEXT_PROFILE_MASK_ARB,  WGL_CONTEXT_CORE_PROFILE_BIT_ARB,
        0, 0,
    };
    HGLRC h3 = createAttribs(hdc, nullptr, attribs);
    if (h3 != nullptr) {
      wglMakeCurrent(nullptr, nullptr);
      wglDeleteContext(h);
      h = h3;
      hglrc = h;
      if (!wglMakeCurrent(hdc, h)) {
        wglDeleteContext(h);
        hglrc = nullptr;
        owned = false;
        std::snprintf(error, sizeof(error),
                      "wglMakeCurrent failed for the 3.3 context");
        return false;
      }
    }
  }

  ok = true;
  return true;
}

void Context::detach() {
  if (hglrc != nullptr) {
    if (wglGetCurrentContext() == hglrc) wglMakeCurrent(nullptr, nullptr);
    if (owned) wglDeleteContext(hglrc);
  }
  hglrc = nullptr;
  owned = false;
  ok = false;
}

} // namespace gl
