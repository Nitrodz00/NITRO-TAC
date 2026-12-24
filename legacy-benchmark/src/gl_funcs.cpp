// NITRO TAC 1.1.0
// gl_funcs.cpp — Resolves every GL entry point used by the benchmark.
// Resolution order: wglGetProcAddress (modern driver), then opengl32.dll.
#include "gl_funcs.h"

#include <windows.h>

namespace glf {

namespace {

// Loads one entry point, with the opengl32 fallback.
template <typename T>
T Load(const char* name) {
  PROC raw = wglGetProcAddress(name);
  if (raw == nullptr || raw == reinterpret_cast<PROC>(1) ||
      raw == reinterpret_cast<PROC>(2) || raw == reinterpret_cast<PROC>(3) ||
      raw == reinterpret_cast<PROC>(-1)) {
    HMODULE opengl32 = ::GetModuleHandleA("opengl32.dll");
    if (opengl32 != nullptr) {
      raw = ::GetProcAddress(opengl32, name);
    } else {
      raw = nullptr;
    }
  }
  return reinterpret_cast<T>(raw);
}

// Entry points required by the GL 3.3 core spec that we actually call.
struct EntryPoint {
  const char* name;
  void* ptr;
};

const char* kAllNames[] = {
    "glCreateShader",          "glDeleteProgram",         "glDeleteShader",
    "glShaderSource",          "glCompileShader",         "glGetShaderiv",
    "glGetShaderInfoLog",      "glCreateProgram",         "glAttachShader",
    "glLinkProgram",           "glGetProgramiv",          "glGetProgramInfoLog",
    "glUseProgram",            "glGetAttribLocation",     "glGetUniformLocation",
    "glGenBuffers",            "glDeleteBuffers",         "glBindBuffer",
    "glBufferData",            "glGenVertexArrays",       "glDeleteVertexArrays",
    "glBindVertexArray",       "glEnableVertexAttribArray",
    "glDisableVertexAttribArray",
    "glVertexAttribPointer",   "glVertexAttribIPointer",  "glVertexAttribI4i",
    "glVertexAttribI4f",       "glDrawArrays",            "glDrawArraysInstanced",
    "glVertexAttribDivisor",   "glUniform1i",             "glFramebufferTexture2D",
    "glGetIntegerv",           "glGetString",
    "glGenFramebuffers",       "glDeleteFramebuffers",    "glBindFramebuffer",
    "glGenRenderbuffers",      "glDeleteRenderbuffers",   "glBindRenderbuffer",
    "glRenderbufferStorage",   "glFramebufferRenderbuffer",
    "glCheckFramebufferStatus",
    "glGenTextures",           "glDeleteTextures",        "glBindTexture",
    "glTexImage2D",            "glTexParameteri",         "glActiveTexture",
    "glReadPixels",            "glClear",                 "glFinish",
    "glFlush",                 "glViewport",
    "glEnable",                "glDisable",               "glCullFace",
    "glFrontFace",             "glColorMask",             "glBlendFunc",
    nullptr
};

} // namespace

PFNGLCREATESHADERPROC glCreateShader;
PFNGLDELETEPROGRAMPROC glDeleteProgram;
PFNGLDELETESHADERPROC glDeleteShader;
PFNGLSHADERSOURCEPROC glShaderSource;
PFNGLCOMPILESHADERPROC glCompileShader;
PFNGLGETSHADERIVPROC glGetShaderiv;
PFNGLGETSHADERINFOLOGPROC glGetShaderInfoLog;
PFNGLCREATEPROGRAMPROC glCreateProgram;
PFNGLATTACHSHADERPROC glAttachShader;
PFNGLLINKPROGRAMPROC glLinkProgram;
PFNGLGETPROGRAMIVPROC glGetProgramiv;
PFNGLGETPROGRAMINFOLOGPROC glGetProgramInfoLog;
PFNGLUSEPROGRAMPROC glUseProgram;
PFNGLGETATTRIBLOCATIONPROC glGetAttribLocation;
PFNGLGETUNIFORMLOCATIONPROC glGetUniformLocation;
PFNGLGETUNIFORMIVPROC glGetUniformiv;

PFNGLGENBUFFERSPROC glGenBuffers;
PFNGLDELETEBUFFERSPROC glDeleteBuffers;
PFNGLBINDBUFFERPROC glBindBuffer;
PFNGLBUFFERDATAPROC glBufferData;
PFNGLGENVERTEXARRAYSPROC glGenVertexArrays;
PFNGLDELETEVERTEXARRAYSPROC glDeleteVertexArrays;
PFNGLBINDVERTEXARRAYPROC glBindVertexArray;
PFNGLENABLEVERTEXATTRIBARRAYPROC glEnableVertexAttribArray;
PFNGLDISABLEVERTEXATTRIBARRAYPROC glDisableVertexAttribArray;
PFNGLVERTEXATTRIBPOINTERPROC glVertexAttribPointer;
PFNGLVERTEXATTRIBIPOINTERPROC glVertexAttribIPointer;
PFNGLVERTEXATTRIBI4IPROC glVertexAttribI4i;
PFNGLVERTEXATTRIBI4FPROC glVertexAttribI4f;
PFNGLDRAWARRAYSPROC glDrawArrays;
PFNGLDRAWARRAYSINSTANCEDPROC glDrawArraysInstanced;
PFNGLVERTEXATTRIBDIVISORPROC glVertexAttribDivisor;
PFNGLUNIFORM1IPROC glUniform1i;
PFNGLFRAMEBUFFERTEXTURE2DPROC glFramebufferTexture2D;

PFNGLGETINTEGERVPROC glGetIntegerv;
PFNGLGETSTRINGPROC glGetString;

PFNGLGENFRAMEBUFFERSPROC glGenFramebuffers;
PFNGLDELETEFRAMEBUFFERSPROC glDeleteFramebuffers;
PFNGLBINDFRAMEBUFFERPROC glBindFramebuffer;
PFNGLGENRENDERBUFFERSPROC glGenRenderbuffers;
PFNGLDELETERENDERBUFFERSPROC glDeleteRenderbuffers;
PFNGLBINDRENDERBUFFERPROC glBindRenderbuffer;
PFNGLRENDERBUFFERSTORAGEPROC glRenderbufferStorage;
PFNGLFRAMEBUFFERRENDERBUFFERPROC glFramebufferRenderbuffer;
PFNGLCHECKFRAMEBUFFERSTATUSPROC glCheckFramebufferStatus;
PFNGLGENTEX2DPROC glGenTextures;
PFNGLDELETETEXTURESPROC glDeleteTextures;
PFNGLBINDTEXTUREPROC glBindTexture;
PFNGLTEXIMAGE2DPROC glTexImage2D;
PFNGLTEXPARAMETERIPROC glTexParameteri;
PFNGLACTIVETEXTUREPROC glActiveTexture;
PFNGLREADPIXELSPROC glReadPixels;

PFNGLCLEARPROC glClear;
PFNGLFINISHPROC glFinish;
PFNGLFLUSHPROC glFlush;
PFNGLVIEWPORTPROC glViewport;
PFNGLENABLEPROC glEnable;
PFNGLDISABLEPROC glDisable;
PFNGLCULLFACEPROC glCullFace;
PFNGLFRONTFACEPROC glFrontFace;
PFNGLCOLORMASKPROC glColorMask;
PFNGLBLENDEFUNCPROC glBlendFunc;

void InitFunctions() {
  glCreateShader = Load<PFNGLCREATESHADERPROC>("glCreateShader");
  glDeleteProgram = Load<PFNGLDELETEPROGRAMPROC>("glDeleteProgram");
  glDeleteShader = Load<PFNGLDELETESHADERPROC>("glDeleteShader");
  glShaderSource = Load<PFNGLSHADERSOURCEPROC>("glShaderSource");
  glCompileShader = Load<PFNGLCOMPILESHADERPROC>("glCompileShader");
  glGetShaderiv = Load<PFNGLGETSHADERIVPROC>("glGetShaderiv");
  glGetShaderInfoLog = Load<PFNGLGETSHADERINFOLOGPROC>("glGetShaderInfoLog");
  glCreateProgram = Load<PFNGLCREATEPROGRAMPROC>("glCreateProgram");
  glAttachShader = Load<PFNGLATTACHSHADERPROC>("glAttachShader");
  glLinkProgram = Load<PFNGLLINKPROGRAMPROC>("glLinkProgram");
  glGetProgramiv = Load<PFNGLGETPROGRAMIVPROC>("glGetProgramiv");
  glGetProgramInfoLog = Load<PFNGLGETPROGRAMINFOLOGPROC>("glGetProgramInfoLog");
  glUseProgram = Load<PFNGLUSEPROGRAMPROC>("glUseProgram");
  glGetAttribLocation = Load<PFNGLGETATTRIBLOCATIONPROC>("glGetAttribLocation");
  glGetUniformLocation = Load<PFNGLGETUNIFORMLOCATIONPROC>("glGetUniformLocation");
  glGetUniformiv = Load<PFNGLGETUNIFORMIVPROC>("glGetUniformiv");

  glGenBuffers = Load<PFNGLGENBUFFERSPROC>("glGenBuffers");
  glDeleteBuffers = Load<PFNGLDELETEBUFFERSPROC>("glDeleteBuffers");
  glBindBuffer = Load<PFNGLBINDBUFFERPROC>("glBindBuffer");
  glBufferData = Load<PFNGLBUFFERDATAPROC>("glBufferData");
  glGenVertexArrays = Load<PFNGLGENVERTEXARRAYSPROC>("glGenVertexArrays");
  glDeleteVertexArrays = Load<PFNGLDELETEVERTEXARRAYSPROC>("glDeleteVertexArrays");
  glBindVertexArray = Load<PFNGLBINDVERTEXARRAYPROC>("glBindVertexArray");
  glEnableVertexAttribArray = Load<PFNGLENABLEVERTEXATTRIBARRAYPROC>("glEnableVertexAttribArray");
  glDisableVertexAttribArray = Load<PFNGLDISABLEVERTEXATTRIBARRAYPROC>("glDisableVertexAttribArray");
  glVertexAttribPointer = Load<PFNGLVERTEXATTRIBPOINTERPROC>("glVertexAttribPointer");
  glVertexAttribIPointer = Load<PFNGLVERTEXATTRIBIPOINTERPROC>("glVertexAttribIPointer");
  glVertexAttribI4i = Load<PFNGLVERTEXATTRIBI4IPROC>("glVertexAttribI4i");
  glVertexAttribI4f = Load<PFNGLVERTEXATTRIBI4FPROC>("glVertexAttribI4f");
  glDrawArrays = Load<PFNGLDRAWARRAYSPROC>("glDrawArrays");
  glDrawArraysInstanced = Load<PFNGLDRAWARRAYSINSTANCEDPROC>("glDrawArraysInstanced");
  glVertexAttribDivisor = Load<PFNGLVERTEXATTRIBDIVISORPROC>("glVertexAttribDivisor");
  glUniform1i = Load<PFNGLUNIFORM1IPROC>("glUniform1i");
  glFramebufferTexture2D = Load<PFNGLFRAMEBUFFERTEXTURE2DPROC>("glFramebufferTexture2D");

  glGetIntegerv = Load<PFNGLGETINTEGERVPROC>("glGetIntegerv");
  glGetString = Load<PFNGLGETSTRINGPROC>("glGetString");

  glGenFramebuffers = Load<PFNGLGENFRAMEBUFFERSPROC>("glGenFramebuffers");
  glDeleteFramebuffers = Load<PFNGLDELETEFRAMEBUFFERSPROC>("glDeleteFramebuffers");
  glBindFramebuffer = Load<PFNGLBINDFRAMEBUFFERPROC>("glBindFramebuffer");
  glGenRenderbuffers = Load<PFNGLGENRENDERBUFFERSPROC>("glGenRenderbuffers");
  glDeleteRenderbuffers = Load<PFNGLDELETERENDERBUFFERSPROC>("glDeleteRenderbuffers");
  glBindRenderbuffer = Load<PFNGLBINDRENDERBUFFERPROC>("glBindRenderbuffer");
  glRenderbufferStorage = Load<PFNGLRENDERBUFFERSTORAGEPROC>("glRenderbufferStorage");
  glFramebufferRenderbuffer = Load<PFNGLFRAMEBUFFERRENDERBUFFERPROC>("glFramebufferRenderbuffer");
  glCheckFramebufferStatus = Load<PFNGLCHECKFRAMEBUFFERSTATUSPROC>("glCheckFramebufferStatus");
  glGenTextures = Load<PFNGLGENTEX2DPROC>("glGenTextures");
  glDeleteTextures = Load<PFNGLDELETETEXTURESPROC>("glDeleteTextures");
  glBindTexture = Load<PFNGLBINDTEXTUREPROC>("glBindTexture");
  glTexImage2D = Load<PFNGLTEXIMAGE2DPROC>("glTexImage2D");
  glTexParameteri = Load<PFNGLTEXPARAMETERIPROC>("glTexParameteri");
  glActiveTexture = Load<PFNGLACTIVETEXTUREPROC>("glActiveTexture");
  glReadPixels = Load<PFNGLREADPIXELSPROC>("glReadPixels");

  glClear = Load<PFNGLCLEARPROC>("glClear");
  glFinish = Load<PFNGLFINISHPROC>("glFinish");
  glFlush = Load<PFNGLFLUSHPROC>("glFlush");
  glViewport = Load<PFNGLVIEWPORTPROC>("glViewport");
  glEnable = Load<PFNGLENABLEPROC>("glEnable");
  glDisable = Load<PFNGLDISABLEPROC>("glDisable");
  glCullFace = Load<PFNGLCULLFACEPROC>("glCullFace");
  glFrontFace = Load<PFNGLFRONTFACEPROC>("glFrontFace");
  glColorMask = Load<PFNGLCOLORMASKPROC>("glColorMask");
  glBlendFunc = Load<PFNGLBLENDEFUNCPROC>("glBlendFunc");
}

bool FunctionsReady() {
  // Every entry point the benchmark touches must be resolved.
  return glCreateShader != nullptr && glDeleteShader != nullptr &&
         glShaderSource != nullptr && glCompileShader != nullptr &&
         glGetShaderiv != nullptr && glGetShaderInfoLog != nullptr &&
         glCreateProgram != nullptr && glAttachShader != nullptr &&
         glLinkProgram != nullptr && glGetProgramiv != nullptr &&
         glGetProgramInfoLog != nullptr && glUseProgram != nullptr &&
         glDeleteProgram != nullptr && glGetUniformLocation != nullptr &&
         glUniform1i != nullptr && glGenBuffers != nullptr &&
         glDeleteBuffers != nullptr && glBindBuffer != nullptr &&
         glBufferData != nullptr && glGenVertexArrays != nullptr &&
         glDeleteVertexArrays != nullptr && glBindVertexArray != nullptr &&
         glEnableVertexAttribArray != nullptr &&
         glVertexAttribPointer != nullptr && glDrawArrays != nullptr &&
         glDrawArraysInstanced != nullptr && glGenFramebuffers != nullptr &&
         glDeleteFramebuffers != nullptr && glBindFramebuffer != nullptr &&
         glFramebufferTexture2D != nullptr &&
         glCheckFramebufferStatus != nullptr && glGenTextures != nullptr &&
         glDeleteTextures != nullptr && glBindTexture != nullptr &&
         glTexImage2D != nullptr && glTexParameteri != nullptr &&
         glActiveTexture != nullptr && glGetIntegerv != nullptr &&
         glGetString != nullptr && glClear != nullptr &&
         glFinish != nullptr && glViewport != nullptr;
}

} // namespace glf
