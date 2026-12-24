// NITRO TAC 1.1.0
// gl_loader.h — Minimal, dependency-free OpenGL 3.3 core loader (WGL, Win32).
// Loads all GL entry points through wglGetProcAddress at context-creation time.
// Written from scratch for the NITRO TAC benchmark. No GLAD, no GLEW.
#pragma once

#include <windows.h>
#include <GL/gl.h>  // wglCreateContext, wglGetProcAddress, HGLRC (system header)

namespace gl {

// Opaque handle types expected by the entry points below.
typedef unsigned int    GLuint;
typedef int              GLint;
typedef unsigned int     GLenum;
typedef float            GLfloat;
typedef double           GLdouble;
typedef unsigned char    GLubyte;
typedef void             GLvoid;
typedef signed char      GLbyte;
typedef short            GLshort;
typedef int              GLsizei;
typedef unsigned char    GLboolean;
typedef unsigned int     GLbitmask;

typedef struct {
  unsigned char r, g, b, a;
} GLcolor;

// ---- Context & loading --------------------------------------------------
struct Context {
  HDC  hdc     = nullptr;
  HGLRC hglrc  = nullptr;
  bool owned   = false;   // created and owns this context
  bool ok      = false;   // usable context
  char error[256] = {0};  // human-readable reason on failure

  // Creates a 3.3+ core profile context on `hdc` (a child HWND's HDC).
  // On success sets ok=true. On failure fills error[] and returns false.
  bool attach(HDC hdc);

  // Destroys the context if this struct owns it.
  void detach();

  // Loads one entry point by name; returns a function pointer (or null).
  // Must be called with the context current.
  template <typename T>
  T proc(const char* name) {
    return reinterpret_cast<T>(wglGetProcAddress(name));
  }

  // Convenience: returns true if `name` resolved to a non-NULL function.
  bool has(const char* name) { return proc<void(*)()>(name) != nullptr; }
};

} // namespace gl
