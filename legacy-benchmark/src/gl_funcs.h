// NITRO TAC 1.1.0
// gl_funcs.h — Typed entry points for the GL functions the benchmark uses.
// All are resolved in gl_funcs.cpp through wglGetProcAddress with a fallback
// to opengl32.dll — no GLAD/GLEW, no external dependencies.
#pragma once

#include "gl_loader.h"
#include <cstdint>

namespace glf {

typedef gl::GLuint    GLuint;
typedef gl::GLint     GLint;
typedef gl::GLenum    GLenum;
typedef gl::GLfloat   GLfloat;
typedef gl::GLubyte   GLubyte;
typedef gl::GLbitmask GLbitmask;
typedef std::int64_t  GLsize_t;

// ---- GL enums used by the benchmark -------------------------------------
enum : GLenum {
  kFloat = 0x1406,
  kRgba = 0x1908,
  kRgb = 0x1907,
  kRgba32f = 0x8814,
  kRgba8 = 0x8058,
  kRgb8 = 0x8051,
  kUnsignedByte = 0x1401,
  kDoubleType = 0x140A,
  kUnsignedInt = 0x1403,
  kFramebufferComplete = 0x8CD5,
  kDepthComponent = 0x1902,
  kDepthComponent24 = 0x81A6,
  kLinear = 0x2601,
  kClampToEdge = 0x812F,
  kTex2D = 0x0DE1,
  kArrayBuffer = 0x8892,
  kElementArrayBuffer = 0x8893,
  kVertexArrayObject = 0x8B91,
  kBlend = 0x0BE2,
  kSrcAlpha = 0x0302,
  kOneMinusSrcAlpha = 0x0305,
  kTriangles = 0x0004,
  kTriangleStrip = 0x0005,
  kPoints = 0x0000,
  kStaticDraw = 0x88E4,
  kStaticCopy = 0x88E6,
  kFramebuffer = 0x8D40,
  kColorAttachment0 = 0x8CE0,
  kTexture0 = 0x84C0,
  kTexture1 = 0x84C1,
  kTexture2 = 0x84C2,
  kTexture3 = 0x84C3,
  kFrontFace = 0x0B46,
  kCcw = 0x0901,
  kCw = 0x0900,
  kProgram = 0x81E0,
  kShader = 0x815E,
  kVertexShader = 0x8B31,
  kFragmentShader = 0x8B30,
  kCompileStatus = 0x8B81,
  kLinkStatus = 0x8B82,
  kAttribLocation = 0x8604,
  kCurrentProgram = 0x8B8D,
  kDepthTest = 0x0B71,
  kCullFace = 0x0B44,
  kBack = 0x0405,
  kFront = 0x0404,
  kFrontAndBack = 0x0408,
  kColorBufferBit = 0x4000,
  kDepthBufferBit = 0x0100,
  kAllBuffers = 0x4000,
  kViewport = 0x0BA2,
  kTextureMinFilter = 0x2801,
  kTextureMagFilter = 0x2800,
  kTextureWrapS = 0x2802,
  kTextureWrapT = 0x2803,
  kGlVersionString = 0x1F02,
  kGlRendererString = 0x1F01,
  kGlVendorString = 0x1F00,
  kMaxTextureSize = 0x0D33,
  kMaxRenderbufferSize = 0x84E8,
  kGlMajorVersion = 0x821B,
  kGlMinorVersion = 0x821C
};

// ---- Shader entry points ------------------------------------------------
using PFNGLCREATESHADERPROC = GLuint (APIENTRY*)(GLenum);
using PFNGLDELETEPROGRAMPROC = void (APIENTRY*)(GLuint);
using PFNGLDELETESHADERPROC = void (APIENTRY*)(GLuint);
using PFNGLSHADERSOURCEPROC = void (APIENTRY*)(GLuint, GLsizei, const char* const*, const GLint*);
using PFNGLCOMPILESHADERPROC = void (APIENTRY*)(GLuint);
using PFNGLGETSHADERIVPROC = void (APIENTRY*)(GLuint, GLenum, GLint*);
using PFNGLGETSHADERINFOLOGPROC = void (APIENTRY*)(GLuint, GLsizei, GLsizei*, char*);
using PFNGLCREATEPROGRAMPROC = GLuint (APIENTRY*)(void);
using PFNGLATTACHSHADERPROC = void (APIENTRY*)(GLuint, GLuint);
using PFNGLLINKPROGRAMPROC = void (APIENTRY*)(GLuint);
using PFNGLGETPROGRAMIVPROC = void (APIENTRY*)(GLuint, GLenum, GLint*);
using PFNGLGETPROGRAMINFOLOGPROC = void (APIENTRY*)(GLuint, GLsizei, GLsizei*, char*);
using PFNGLUSEPROGRAMPROC = void (APIENTRY*)(GLuint);
using PFNGLGETATTRIBLOCATIONPROC = GLint (APIENTRY*)(GLuint, const char*);
using PFNGLGETUNIFORMLOCATIONPROC = GLint (APIENTRY*)(GLuint, const char*);

// ---- Buffer / VAO -------------------------------------------------------
using PFNGLGENBUFFERSPROC = void (APIENTRY*)(GLsizei, GLuint*);
using PFNGLDELETEBUFFERSPROC = void (APIENTRY*)(GLsizei, const GLuint*);
using PFNGLBINDBUFFERPROC = void (APIENTRY*)(GLenum, GLuint);
using PFNGLBUFFERDATAPROC = void (APIENTRY*)(GLenum, GLsize_t, const void*, GLenum);
using PFNGLGENVERTEXARRAYSPROC = void (APIENTRY*)(GLsizei, GLuint*);
using PFNGLDELETEVERTEXARRAYSPROC = void (APIENTRY*)(GLsizei, const GLuint*);
using PFNGLBINDVERTEXARRAYPROC = void (APIENTRY*)(GLuint);
using PFNGLENABLEVERTEXATTRIBARRAYPROC = void (APIENTRY*)(GLuint);
using PFNGLDISABLEVERTEXATTRIBARRAYPROC = void (APIENTRY*)(GLuint);
using PFNGLVERTEXATTRIBPOINTERPROC = void (APIENTRY*)(GLuint, GLint, GLenum, GLboolean, GLsizei, const void*);
using PFNGLVERTEXATTRIBIPOINTERPROC = void (APIENTRY*)(GLuint, GLint, GLenum, GLsizei, const void*);
using PFNGLVERTEXATTRIBI4IPROC = void (APIENTRY*)(GLuint, GLint, GLint, GLint, GLint);
using PFNGLVERTEXATTRIBI4FPROC = void (APIENTRY*)(GLuint, GLint, GLfloat, GLfloat, GLfloat, GLfloat);
using PFNGLDRAWARRAYSPROC = void (APIENTRY*)(GLenum, GLint, GLsizei);
using PFNGLDRAWARRAYSINSTANCEDPROC = void (APIENTRY*)(GLenum, GLint, GLsizei, GLsizei);
using PFNGLVERTEXATTRIBDIVISORPROC = void (APIENTRY*)(GLuint, GLuint);
using PFNGLUNIFORM1IPROC = void (APIENTRY*)(GLint, GLint);
using PFNGLFRAMEBUFFERTEXTURE2DPROC = void (APIENTRY*)(GLenum, GLenum, GLenum, GLuint, GLint);

// ---- State / queries ----------------------------------------------------
using PFNGLGETINTEGERVPROC = void (APIENTRY*)(GLenum, GLint*);
using PFNGLGETSTRINGPROC = const GLubyte* (APIENTRY*)(GLenum);
using PFNGLGETUNIFORMIVPROC = void (APIENTRY*)(GLuint, GLint, GLint*);

// ---- FBO / texture ------------------------------------------------------
using PFNGLGENFRAMEBUFFERSPROC = void (APIENTRY*)(GLsizei, GLuint*);
using PFNGLDELETEFRAMEBUFFERSPROC = void (APIENTRY*)(GLsizei, const GLuint*);
using PFNGLBINDFRAMEBUFFERPROC = void (APIENTRY*)(GLenum, GLuint);
using PFNGLGENRENDERBUFFERSPROC = void (APIENTRY*)(GLsizei, GLuint*);
using PFNGLDELETERENDERBUFFERSPROC = void (APIENTRY*)(GLsizei, const GLuint*);
using PFNGLBINDRENDERBUFFERPROC = void (APIENTRY*)(GLenum, GLuint);
using PFNGLRENDERBUFFERSTORAGEPROC = void (APIENTRY*)(GLenum, GLenum, GLsizei, GLsizei);
using PFNGLFRAMEBUFFERRENDERBUFFERPROC = void (APIENTRY*)(GLenum, GLenum, GLenum, GLuint);
using PFNGLCHECKFRAMEBUFFERSTATUSPROC = GLenum (APIENTRY*)(GLenum);
using PFNGLGENTEX2DPROC = void (APIENTRY*)(GLsizei, GLuint*);
using PFNGLDELETETEXTURESPROC = void (APIENTRY*)(GLsizei, const GLuint*);
using PFNGLBINDTEXTUREPROC = void (APIENTRY*)(GLenum, GLuint);
using PFNGLTEXIMAGE2DPROC = void (APIENTRY*)(GLenum, GLint, GLint, GLsizei, GLsizei, GLint, GLenum, GLenum, const void*);
using PFNGLTEXPARAMETERIPROC = void (APIENTRY*)(GLenum, GLenum, GLint);
using PFNGLACTIVETEXTUREPROC = void (APIENTRY*)(GLenum);
using PFNGLREADPIXELSPROC = void (APIENTRY*)(GLint, GLint, GLsizei, GLsizei, GLenum, GLenum, void*);

// ---- Window / clear -----------------------------------------------------
using PFNGLCLEARPROC = void (APIENTRY*)(GLbitmask);
using PFNGLFINISHPROC = void (APIENTRY*)(void);
using PFNGLFLUSHPROC = void (APIENTRY*)(void);
using PFNGLVIEWPORTPROC = void (APIENTRY*)(GLint, GLint, GLsizei, GLsizei);
using PFNGLENABLEPROC = void (APIENTRY*)(GLenum);
using PFNGLDISABLEPROC = void (APIENTRY*)(GLenum);
using PFNGLCULLFACEPROC = void (APIENTRY*)(GLenum);
using PFNGLFRONTFACEPROC = void (APIENTRY*)(GLenum);
using PFNGLCOLORMASKPROC = void (APIENTRY*)(GLboolean, GLboolean, GLboolean, GLboolean);
using PFNGLBLENDEFUNCPROC = void (APIENTRY*)(GLenum, GLenum);

// ---- Resolved pointers (populated by InitFunctions, one-time) ----------
extern PFNGLCREATESHADERPROC glCreateShader;
extern PFNGLDELETEPROGRAMPROC glDeleteProgram;
extern PFNGLDELETESHADERPROC glDeleteShader;
extern PFNGLSHADERSOURCEPROC glShaderSource;
extern PFNGLCOMPILESHADERPROC glCompileShader;
extern PFNGLGETSHADERIVPROC glGetShaderiv;
extern PFNGLGETSHADERINFOLOGPROC glGetShaderInfoLog;
extern PFNGLCREATEPROGRAMPROC glCreateProgram;
extern PFNGLATTACHSHADERPROC glAttachShader;
extern PFNGLLINKPROGRAMPROC glLinkProgram;
extern PFNGLGETPROGRAMIVPROC glGetProgramiv;
extern PFNGLGETPROGRAMINFOLOGPROC glGetProgramInfoLog;
extern PFNGLUSEPROGRAMPROC glUseProgram;
extern PFNGLGETATTRIBLOCATIONPROC glGetAttribLocation;
extern PFNGLGETUNIFORMLOCATIONPROC glGetUniformLocation;
extern PFNGLGETUNIFORMIVPROC glGetUniformiv;

extern PFNGLGENBUFFERSPROC glGenBuffers;
extern PFNGLDELETEBUFFERSPROC glDeleteBuffers;
extern PFNGLBINDBUFFERPROC glBindBuffer;
extern PFNGLBUFFERDATAPROC glBufferData;
extern PFNGLGENVERTEXARRAYSPROC glGenVertexArrays;
extern PFNGLDELETEVERTEXARRAYSPROC glDeleteVertexArrays;
extern PFNGLBINDVERTEXARRAYPROC glBindVertexArray;
extern PFNGLENABLEVERTEXATTRIBARRAYPROC glEnableVertexAttribArray;
extern PFNGLDISABLEVERTEXATTRIBARRAYPROC glDisableVertexAttribArray;
extern PFNGLVERTEXATTRIBPOINTERPROC glVertexAttribPointer;
extern PFNGLVERTEXATTRIBIPOINTERPROC glVertexAttribIPointer;
extern PFNGLVERTEXATTRIBI4IPROC glVertexAttribI4i;
extern PFNGLVERTEXATTRIBI4FPROC glVertexAttribI4f;
extern PFNGLDRAWARRAYSPROC glDrawArrays;
extern PFNGLDRAWARRAYSINSTANCEDPROC glDrawArraysInstanced;
extern PFNGLVERTEXATTRIBDIVISORPROC glVertexAttribDivisor;
extern PFNGLUNIFORM1IPROC glUniform1i;
extern PFNGLFRAMEBUFFERTEXTURE2DPROC glFramebufferTexture2D;

extern PFNGLGETINTEGERVPROC glGetIntegerv;
extern PFNGLGETSTRINGPROC glGetString;

extern PFNGLGENFRAMEBUFFERSPROC glGenFramebuffers;
extern PFNGLDELETEFRAMEBUFFERSPROC glDeleteFramebuffers;
extern PFNGLBINDFRAMEBUFFERPROC glBindFramebuffer;
extern PFNGLGENRENDERBUFFERSPROC glGenRenderbuffers;
extern PFNGLDELETERENDERBUFFERSPROC glDeleteRenderbuffers;
extern PFNGLBINDRENDERBUFFERPROC glBindRenderbuffer;
extern PFNGLRENDERBUFFERSTORAGEPROC glRenderbufferStorage;
extern PFNGLFRAMEBUFFERRENDERBUFFERPROC glFramebufferRenderbuffer;
extern PFNGLCHECKFRAMEBUFFERSTATUSPROC glCheckFramebufferStatus;
extern PFNGLGENTEX2DPROC glGenTextures;
extern PFNGLDELETETEXTURESPROC glDeleteTextures;
extern PFNGLBINDTEXTUREPROC glBindTexture;
extern PFNGLTEXIMAGE2DPROC glTexImage2D;
extern PFNGLTEXPARAMETERIPROC glTexParameteri;
extern PFNGLACTIVETEXTUREPROC glActiveTexture;
extern PFNGLREADPIXELSPROC glReadPixels;

extern PFNGLCLEARPROC glClear;
extern PFNGLFINISHPROC glFinish;
extern PFNGLFLUSHPROC glFlush;
extern PFNGLVIEWPORTPROC glViewport;
extern PFNGLENABLEPROC glEnable;
extern PFNGLDISABLEPROC glDisable;
extern PFNGLCULLFACEPROC glCullFace;
extern PFNGLFRONTFACEPROC glFrontFace;
extern PFNGLCOLORMASKPROC glColorMask;
extern PFNGLBLENDEFUNCPROC glBlendFunc;

// Must be called once after the GL context is current and valid.
void InitFunctions();
bool FunctionsReady();

} // namespace glf
