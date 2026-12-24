// NITRO TAC 1.1.0
// tests.cpp — The GPU benchmark engine.
//
// Hidden top-level window + OpenGL 3.3 core context. Runs:
//   2D Fill Rate, 3D Vertex, 3D Fragment, 3D Texture, 3D Bandwidth,
//   Heavy Vertex, and a weighted Composite aggregate.
//
// All shaders and buffers are generated in-code; no external assets,
// no network.
#include "tests.h"

#include "gl_funcs.h"
#include "gl_loader.h"
#include "gpu_info.h"

#include <algorithm>
#include <atomic>
#include <cmath>
#include <numeric>
#include <string>
#include <vector>

#include <windows.h>

namespace tac {

// GL type aliases (from the loader), so test code can write GLuint etc.
using glf::GLenum;
using glf::GLfloat;
using glf::GLint;
using glf::GLuint;
using glf::GLubyte;

const char* TestName(TestId id) {
  switch (id) {
    case TestId::k2DFill:      return "2D Fill Rate";
    case TestId::kVertex:      return "3D Vertex";
    case TestId::kFragment:    return "3D Fragment";
    case TestId::kTexture:     return "3D Texture";
    case TestId::kBandwidth:   return "3D Bandwidth";
    case TestId::kVertexHeavy: return "Heavy Vertex";
    case TestId::kComposite:   return "Composite";
  }
  return "Unknown";
}

double ScoreOf(const TestResult& r) { return r.score; }

// Reference baselines (mid-tier 2017 GPU class at 1080p). Score scale is
// kept stable across runs: points = 1000 * clamp(throughput / ref, 0, 3).
namespace ref {

double For(TestId id, int width, int height) {
  const double scale = (width > 0 && height > 0)
      ? (static_cast<double>(width) * height) / (1920.0 * 1080.0)
      : 1.0;
  switch (id) {
    case TestId::k2DFill:       return 80.0 * scale;        // Mpx/s
    case TestId::kVertex:       return 200000.0;            // verts/s
    case TestId::kFragment:     return 20000.0 * scale;     // Mpx/s
    case TestId::kTexture:      return 25000.0 * scale;      // Mtex/s
    case TestId::kBandwidth:    return 80.0;                 // GB/s
    case TestId::kVertexHeavy:  return 100000.0;             // verts/s
    case TestId::kComposite:    return 1.0;
  }
  return 1.0;
}

} // namespace ref

namespace {

double NowSeconds() {
  LARGE_INTEGER f, t;
  QueryPerformanceFrequency(&f);
  QueryPerformanceCounter(&t);
  return static_cast<double>(t.QuadPart) / static_cast<double>(f.QuadPart);
}

double MedianOf(std::vector<double> v) {
  if (v.empty()) return 0.0;
  std::sort(v.begin(), v.end());
  const size_t n = v.size();
  if (n % 2 == 1) return v[n / 2];
  return (v[n / 2 - 1] + v[n / 2]) * 0.5;
}

// GLSL used only for the bandwidth copy test.
const char* BwVertex() {
  return "#version 330 core\n"
         "layout(location=0) in vec4 a_pos;\n"
         "out vec2 v_uv;\n"
         "void main() {\n"
         "  gl_Position = a_pos;\n"
         "  v_uv = a_pos.xy * 0.5 + 0.5;\n"
         "}\n";
}
const char* BwFragment() {
  return "#version 330 core\n"
         "in vec2 v_uv;\n"
         "out vec4 out_color;\n"
         "uniform sampler2D u_src;\n"
         "void main() { out_color = texture(u_src, v_uv); }\n";
}
const char* FragHeavy() {
  return "#version 330 core\n"
         "in vec2 v_uv;\n"
         "out vec4 out_color;\n"
         "void main() {\n"
         "  vec3 c = vec3(v_uv, 0.5);\n"
         "  for (int i = 0; i < 96; ++i) c = c * 0.998 + vec3(0.004);\n"
         "  out_color = vec4(c, 1.0);\n"
         "}\n";
}
const char* VertHeavy() {
  return "#version 330 core\n"
         "layout(location=0) in vec4 a_pos;\n"
         "out vec2 v_uv;\n"
         "void main() {\n"
         "  vec3 p = vec3(a_pos.xyz);\n"
         "  for (int i = 0; i < 24; ++i) p = p * 0.9995 + vec3(0.0003);\n"
         "  gl_Position = vec4(p, 1.0);\n"
         "  v_uv = p.xy;\n"
         "}\n";
}
const char* VertSimple() {
  return "#version 330 core\n"
         "layout(location=0) in vec4 a_pos;\n"
         "out vec2 v_uv;\n"
         "void main() { gl_Position = a_pos; v_uv = a_pos.xy; }\n";
}
const char* FragTex() {
  return "#version 330 core\n"
         "in vec2 v_uv;\n"
         "out vec4 out_color;\n"
         "uniform sampler2D u_tex0;\n"
         "uniform sampler2D u_tex1;\n"
         "uniform sampler2D u_tex2;\n"
         "uniform sampler2D u_tex3;\n"
         "void main() {\n"
         "  vec4 c = texture(u_tex0, v_uv);\n"
         "  c += texture(u_tex1, v_uv * 0.5);\n"
         "  c += texture(u_tex2, v_uv * 0.25);\n"
         "  c += texture(u_tex3, v_uv * 0.125);\n"
         "  out_color = c * 0.25;\n"
         "}\n";
}

} // namespace

// =========================================================================
// Impl
// =========================================================================

struct BenchmarkEngine::Impl {
  HINSTANCE instance = nullptr;
  HWND hwnd = nullptr;
  gl::Context ctx;
  RunOptions opts;
  std::atomic<bool> cancel{false};
  bool started = false;
  std::string resourceError;

  GLuint progSimple = 0, progFragmentHeavy = 0, progTex = 0,
       progVertHeavy = 0, progBw = 0;
  GLuint quadVao = 0, quadVbo = 0;
  GLuint noiseTex[4] = {0, 0, 0, 0};
  GLuint bwFbo[2] = {0, 0}, bwTex[2] = {0, 0};
  int bwSize = 0;

  bool BuildPrograms();
  bool BuildQuad();
  bool BuildNoiseTextures();
  bool BuildBandwidthFbos();
  void ReleaseAll();

  // Run a program-compiled helper.
  GLuint Compile(const char* vs, const char* fs, std::string* err);
};

BenchmarkEngine::BenchmarkEngine(HINSTANCE h) {
  p_ = new Impl();
  p_->instance = h;
}

BenchmarkEngine::~BenchmarkEngine() {
  if (p_ != nullptr) {
    p_->cancel = true;
    if (p_->started) {
      p_->ReleaseAll();
      p_->ctx.detach();
      if (p_->hwnd != nullptr) ::DestroyWindow(p_->hwnd);
    }
    delete p_;
    p_ = nullptr;
  }
}

bool BenchmarkEngine::Start(const RunOptions& opts, GpuInfo* gpuInfo) {
  p_->opts = opts;
  p_->cancel = false;

  WNDCLASSEXW wc = {};
  wc.cbSize = sizeof(wc);
  wc.style = CS_OWNDC;
  wc.lpfnWndProc = ::DefWindowProcW;
  wc.hInstance = p_->instance;
  wc.lpszClassName = L"NitroTacBench";
  wc.hCursor = ::LoadCursorW(nullptr, IDC_ARROW);
  ::RegisterClassExW(&wc);

  p_->hwnd = ::CreateWindowExW(
      0, L"NitroTacBench", L"NITRO TAC Bench",
      WS_POPUP, 0, 0, opts.width, opts.height,
      nullptr, nullptr, p_->instance, nullptr);
  if (p_->hwnd == nullptr) {
    error_ = "Could not create the benchmark window (error " +
             std::to_string(::GetLastError()) + ")";
    return false;
  }

  if (!p_->ctx.attach(::GetDC(p_->hwnd))) {
    error_ = p_->ctx.error[0] ? p_->ctx.error : "OpenGL context creation failed";
    ::DestroyWindow(p_->hwnd);
    p_->hwnd = nullptr;
    return false;
  }

  glf::InitFunctions();
  if (!glf::FunctionsReady()) {
    error_ = "Could not load OpenGL 3.3 entry points (no modern driver)";
    p_->ctx.detach();
    ::DestroyWindow(p_->hwnd);
    p_->hwnd = nullptr;
    return false;
  }

  if (gpuInfo != nullptr) {
    GLint major = 0, minor = 0;
    glf::glGetIntegerv(glf::kGlMajorVersion, &major);
    glf::glGetIntegerv(glf::kGlMinorVersion, &minor);
    gpuInfo->glMajor = major;
    gpuInfo->glMinor = minor;
    const GLubyte* vs = glf::glGetString(glf::kGlVersionString);
    if (vs) gpuInfo->glVersion = reinterpret_cast<const char*>(vs);
    const GLubyte* ren = glf::glGetString(glf::kGlRendererString);
    if (ren && gpuInfo->renderer.empty())
      gpuInfo->renderer = reinterpret_cast<const char*>(ren);
    const GLubyte* ven = glf::glGetString(glf::kGlVendorString);
    if (ven && gpuInfo->vendor.empty())
      gpuInfo->vendor = reinterpret_cast<const char*>(ven);
    glf::glGetIntegerv(glf::kMaxTextureSize,
                       reinterpret_cast<GLint*>(&gpuInfo->maxTextureSize));
    glf::glGetIntegerv(glf::kMaxRenderbufferSize,
                       reinterpret_cast<GLint*>(&gpuInfo->maxRenderbufferSize));
    gpuInfo->ok = true;
  }

  std::string err;
  auto failStart = [&](const std::string& msg) {
    p_->resourceError = msg;
    error_ = msg;
    p_->ReleaseAll();
    p_->ctx.detach();
    ::DestroyWindow(p_->hwnd);
    p_->hwnd = nullptr;
    return false;
  };
  p_->progSimple = p_->Compile(VertSimple(), "#version 330 core\n"
      "in vec2 v_uv;\nout vec4 c;\nvoid main(){c=vec4(v_uv,0.5,1.0);}\n", &err);
  if (!p_->progSimple) return failStart("Simple program: " + err);
  p_->progFragmentHeavy = p_->Compile(VertSimple(), FragHeavy(), &err);
  if (!p_->progFragmentHeavy) return failStart("FragHeavy: " + err);
  p_->progTex = p_->Compile(VertSimple(), FragTex(), &err);
  if (!p_->progTex) return failStart("Tex: " + err);
  p_->progVertHeavy = p_->Compile(VertHeavy(), "#version 330 core\n"
      "in vec2 v_uv;\nout vec4 c;\nvoid main(){c=vec4(v_uv,0.5,1.0);}\n", &err);
  if (!p_->progVertHeavy) return failStart("VertHeavy: " + err);
  p_->progBw = p_->Compile(BwVertex(), BwFragment(), &err);
  if (!p_->progBw) return failStart("Bw: " + err);

  if (!p_->BuildQuad()) return failStart("Quad geometry failed");
  if (!p_->BuildNoiseTextures()) return failStart("Noise textures failed");
  if (!p_->BuildBandwidthFbos()) {
    return failStart("Bandwidth FBO failed: " + p_->resourceError);
  }

  glf::glViewport(0, 0, opts.width, opts.height);
  p_->started = true;
  return true;
}

void BenchmarkEngine::Stop() {
  if (!p_->started) return;
  p_->ReleaseAll();
  p_->ctx.detach();
  if (p_->hwnd != nullptr) {
    ::DestroyWindow(p_->hwnd);
    p_->hwnd = nullptr;
    p_->started = false;
  }
}

void BenchmarkEngine::Cancel() { p_->cancel = true; }
bool BenchmarkEngine::Cancelled() const { return p_->cancel; }

// =========================================================================
// Impl methods
// =========================================================================

GLuint BenchmarkEngine::Impl::Compile(const char* vs, const char* fs, std::string* err) {
  auto compileOne = [err](GLenum type, const char* src) -> GLuint {
    GLuint id = glf::glCreateShader(type);
    glf::glShaderSource(id, 1, &src, nullptr);
    glf::glCompileShader(id);
    GLint ok = 0;
    glf::glGetShaderiv(id, glf::kCompileStatus, &ok);
    if (ok == 0) {
      char log[1024] = {};
      glf::glGetShaderInfoLog(id, sizeof(log), nullptr, log);
      glf::glDeleteShader(id);
      if (err != nullptr) *err = std::string(log);
      return 0;
    }
    return id;
  };

  GLuint vsId = compileOne(glf::kVertexShader, vs);
  if (vsId == 0) return 0;
  GLuint fsId = compileOne(glf::kFragmentShader, fs);
  if (fsId == 0) { glf::glDeleteShader(vsId); return 0; }

  GLuint prog = glf::glCreateProgram();
  glf::glAttachShader(prog, vsId);
  glf::glAttachShader(prog, fsId);
  glf::glLinkProgram(prog);
  GLint ok = 0;
  glf::glGetProgramiv(prog, glf::kLinkStatus, &ok);
  if (ok == 0) {
    char log[1024] = {};
    glf::glGetProgramInfoLog(prog, sizeof(log), nullptr, log);
    if (err != nullptr) *err = std::string(log);
    glf::glDeleteProgram(prog);
    glf::glDeleteShader(vsId);
    glf::glDeleteShader(fsId);
    return 0;
  }
  glf::glDeleteShader(vsId);
  glf::glDeleteShader(fsId);
  return prog;
}

bool BenchmarkEngine::Impl::BuildPrograms() {
  // No longer used; programs are compiled inline in Start().
  return true;
}

bool BenchmarkEngine::Impl::BuildQuad() {
  // Triangle-strip order covering the full NDC viewport [-1, 1]^2.
  const float verts[8] = {
      -1.0f, -1.0f, 1.0f, -1.0f, -1.0f, 1.0f, 1.0f, 1.0f,
  };
  glf::glGenVertexArrays(1, &quadVao);
  glf::glBindVertexArray(quadVao);
  glf::glGenBuffers(1, &quadVbo);
  glf::glBindBuffer(glf::kArrayBuffer, quadVbo);
  glf::glBufferData(glf::kArrayBuffer, sizeof(verts), verts, glf::kStaticDraw);
  // 2 floats per vertex -> stride 8 bytes.
  glf::glVertexAttribPointer(0, 2, glf::kFloat, false,
                             2 * sizeof(float),
                             reinterpret_cast<const void*>(0));
  glf::glEnableVertexAttribArray(0);
  glf::glBindVertexArray(0);
  glf::glBindBuffer(glf::kArrayBuffer, 0);
  return true;
}

bool BenchmarkEngine::Impl::BuildNoiseTextures() {
  const int size = 1024;
  const size_t n = static_cast<size_t>(size) * size * 4;
  std::vector<GLubyte> data(n, 0);
  unsigned seed = 0x1234567u;
  for (size_t i = 0; i < n; ++i) {
    seed = seed * 1664525u + 1013904223u;
    data[i] = static_cast<GLubyte>(seed & 0xFF);
  }
  for (int i = 0; i < 4; ++i) {
    glf::glGenTextures(1, &noiseTex[i]);
    glf::glBindTexture(glf::kTex2D, noiseTex[i]);
    glf::glTexImage2D(glf::kTex2D, 0, static_cast<GLint>(glf::kRgba8),
                      size, size, 0, glf::kRgba, glf::kUnsignedByte,
                      data.data());
    glf::glTexParameteri(glf::kTex2D, glf::kTextureMinFilter,
                         static_cast<GLint>(glf::kLinear));
    glf::glTexParameteri(glf::kTex2D, glf::kTextureMagFilter,
                         static_cast<GLint>(glf::kLinear));
    glf::glTexParameteri(glf::kTex2D, glf::kTextureWrapS,
                         static_cast<GLint>(glf::kClampToEdge));
    glf::glTexParameteri(glf::kTex2D, glf::kTextureWrapT,
                         static_cast<GLint>(glf::kClampToEdge));
  }
  glf::glBindTexture(glf::kTex2D, 0);
  return true;
}

bool BenchmarkEngine::Impl::BuildBandwidthFbos() {
  const int candidates[3] = {2048, 1024, 512};
  for (int size : candidates) {
    bwSize = size;
    const size_t bytes = static_cast<size_t>(bwSize) * bwSize * 4 * 4; // RGBA32F
    std::vector<GLubyte> black(bytes, 0);
    bool allOk = true;

    for (int i = 0; i < 2; ++i) {
      glf::glGenTextures(1, &bwTex[i]);
      glf::glBindTexture(glf::kTex2D, bwTex[i]);
      glf::glTexImage2D(glf::kTex2D, 0, static_cast<GLint>(glf::kRgba32f),
                        bwSize, bwSize, 0, glf::kRgba, glf::kFloat,
                        black.data());
      glf::glTexParameteri(glf::kTex2D, glf::kTextureMinFilter,
                           static_cast<GLint>(glf::kLinear));
      glf::glTexParameteri(glf::kTex2D, glf::kTextureMagFilter,
                           static_cast<GLint>(glf::kLinear));
      glf::glTexParameteri(glf::kTex2D, glf::kTextureWrapS,
                           static_cast<GLint>(glf::kClampToEdge));
      glf::glTexParameteri(glf::kTex2D, glf::kTextureWrapT,
                           static_cast<GLint>(glf::kClampToEdge));
      glf::glGenFramebuffers(1, &bwFbo[i]);
      glf::glBindFramebuffer(glf::kFramebuffer, bwFbo[i]);
      glf::glFramebufferTexture2D(glf::kFramebuffer, glf::kColorAttachment0,
                                  glf::kTex2D, bwTex[i], 0);
      const GLenum st = glf::glCheckFramebufferStatus(glf::kFramebuffer);
      glf::glBindFramebuffer(glf::kFramebuffer, 0);
      if (st != glf::kFramebufferComplete) {
        glf::glDeleteFramebuffers(2, bwFbo);
        glf::glDeleteTextures(2, bwTex);
        bwFbo[0] = bwFbo[1] = 0;
        bwTex[0] = bwTex[1] = 0;
        resourceError = "incomplete FBO (" +
                        std::to_string(static_cast<int>(st)) + ")";
        allOk = false;
        break;
      }
    }
    if (allOk) {
      glf::glBindTexture(glf::kTex2D, 0);
      glf::glBindFramebuffer(glf::kFramebuffer, 0);
      return true;
    }
  }
  glf::glBindTexture(glf::kTex2D, 0);
  glf::glBindFramebuffer(glf::kFramebuffer, 0);
  return false;
}

void BenchmarkEngine::Impl::ReleaseAll() {
  if (glf::glUseProgram == nullptr) return;
  glf::glUseProgram(0);
  glf::glBindVertexArray(0);

  auto delBuf = [](GLuint id) { if (id) glf::glDeleteBuffers(1, &id); };
  auto delTex = [](GLuint id) { if (id) glf::glDeleteTextures(1, &id); };
  auto delVao = [](GLuint id) { if (id) glf::glDeleteVertexArrays(1, &id); };
  auto delProg = [](GLuint id) { if (id) glf::glDeleteProgram(id); };

  delBuf(quadVbo);
  delVao(quadVao);
  for (auto& t : noiseTex) delTex(t);
  for (auto& t : bwTex) delTex(t);
  for (int i = 0; i < 2; ++i) {
    if (bwFbo[i]) glf::glDeleteFramebuffers(1, &bwFbo[i]);
  }
  delProg(progSimple);
  delProg(progFragmentHeavy);
  delProg(progTex);
  delProg(progVertHeavy);
  delProg(progBw);
  quadVbo = 0; quadVao = 0;
  for (auto& t : noiseTex) t = 0;
  for (auto& t : bwTex) t = 0;
  for (int i = 0; i < 2; ++i) { bwFbo[i] = 0; }
  progSimple = 0; progFragmentHeavy = 0; progTex = 0;
  progVertHeavy = 0; progBw = 0;
}

// =========================================================================
// RunAll / RunOne
// =========================================================================

namespace {

// Runs `frames` draws of a single fullscreen pass, returns total seconds.
struct Measured {
  double seconds = 0.0;
  int frames = 0;
};

// Weights for the composite score (must sum to 1.0).
const double kCompositeWeights[6] = {
    0.10,  // 2D Fill
    0.20,  // Vertex
    0.25,  // Fragment
    0.15,  // Texture
    0.15,  // Bandwidth
    0.15,  // Vertex Heavy
};

} // namespace

std::vector<TestResult> BenchmarkEngine::RunAll(std::vector<TestId> ids,
                                                const ProgressFn& progress) {
  p_->cancel = false;

  std::vector<TestId> ordered;
  const TestId allOrder[6] = {
      TestId::k2DFill, TestId::kVertex, TestId::kFragment,
      TestId::kTexture, TestId::kBandwidth, TestId::kVertexHeavy,
  };
  const bool compositeWanted =
      std::find(ids.begin(), ids.end(), TestId::kComposite) != ids.end();
  if (compositeWanted) {
    // Run all non-composite tests.
    for (TestId t : allOrder) ordered.push_back(t);
  } else {
    // Run the requested tests in the fixed engine order.
    for (TestId t : allOrder) {
      if (std::find(ids.begin(), ids.end(), t) != ids.end()) ordered.push_back(t);
    }
  }
  if (ordered.empty()) return {};

  std::vector<TestResult> results;
  results.reserve(ordered.size() + (compositeWanted ? 1 : 0));

  const int total = static_cast<int>(ordered.size());
  for (int i = 0; i < total; ++i) {
    if (progress) progress(i, total, TestName(ordered[i]));
    if (p_->cancel) break;
    TestResult r = RunOne(ordered[i]);
    r.score = 1000.0 * std::clamp(
        r.medianThroughput / ref::For(ordered[i], p_->opts.width, p_->opts.height),
        0.0, 3.0);
    results.push_back(r);
  }

  if (compositeWanted) {
    // Weighted aggregate across the tests that actually ran.
    TestResult comp;
    comp.label = TestName(TestId::kComposite);
    comp.testId = "composite";
    double weighted = 0.0;
    int idx = 0;
    for (const TestResult& r : results) {
      if (idx >= 6) break;
      weighted += kCompositeWeights[idx] * (r.score / 1000.0);
      ++idx;
    }
    comp.score = 1000.0 * weighted;
    comp.repeats = p_->opts.repeats;
    comp.fps = results.empty() ? 0.0 : results.back().fps;
    results.push_back(comp);
  }

  if (progress) progress(total, total, "");
  return results;
}

TestResult BenchmarkEngine::RunOne(TestId id) {
  auto& p = *p_;
  TestResult r;
  r.testId = "t" + std::to_string(static_cast<int>(id));
  r.label = TestName(id);
  r.repeats = p.opts.repeats;

  if (!p.started) return r;

  const int W = p.opts.width, H = p.opts.height;
  const double pixelCount = static_cast<double>(W) * H;

  // Warm up: short burst before every measurement.
  glf::glClear(glf::kColorBufferBit);

  switch (id) {
    case TestId::k2DFill: {
      glf::glUseProgram(p.progSimple);
      glf::glBindVertexArray(p.quadVao);
      const int frames = 300;
      std::vector<double> samples;
      for (int rep = 0; rep < p.opts.repeats && !p.cancel; ++rep) {
        const double t0 = NowSeconds();
        for (int f = 0; f < frames; ++f) {
          glf::glDrawArrays(glf::kTriangleStrip, 0, 4);
        }
        glf::glFinish();
        const double t1 = NowSeconds();
        const double sec = t1 - t0;
        samples.push_back(sec > 0.0 ? (pixelCount / 1e6) * frames / sec : 0.0);
        if (rep == p.opts.repeats - 1 || p.cancel)
          r.fps = frames / std::max(sec, 1e-9);
      }
      r.meanThroughput = std::accumulate(samples.begin(), samples.end(), 0.0) /
                          std::max<size_t>(samples.size(), 1);
      r.medianThroughput = MedianOf(samples);
      if (!samples.empty()) {
        r.minThroughput = *std::min_element(samples.begin(), samples.end());
        r.maxThroughput = *std::max_element(samples.begin(), samples.end());
      }
      glf::glBindVertexArray(0);
      break;
    }

    case TestId::kVertex: {
      glf::glUseProgram(p.progSimple);
      glf::glBindVertexArray(p.quadVao);
      const int instances = 200000;
      const int vertsPerInstance = 3;
      std::vector<double> samples;
      for (int rep = 0; rep < p.opts.repeats && !p.cancel; ++rep) {
        const double t0 = NowSeconds();
        glf::glDrawArraysInstanced(glf::kTriangles, 0, 3, instances);
        glf::glFinish();
        const double t1 = NowSeconds();
        const double sec = t1 - t0;
        samples.push_back(sec > 0.0
                              ? static_cast<double>(instances) * vertsPerInstance / sec
                              : 0.0);
        if (rep == p.opts.repeats - 1 || p.cancel)
          r.fps = 1.0 / std::max(sec, 1e-9);
      }
      r.meanThroughput = std::accumulate(samples.begin(), samples.end(), 0.0) /
                          std::max<size_t>(samples.size(), 1);
      r.medianThroughput = MedianOf(samples);
      if (!samples.empty()) {
        r.minThroughput = *std::min_element(samples.begin(), samples.end());
        r.maxThroughput = *std::max_element(samples.begin(), samples.end());
      }
      glf::glBindVertexArray(0);
      break;
    }

    case TestId::kFragment: {
      glf::glUseProgram(p.progFragmentHeavy);
      glf::glBindVertexArray(p.quadVao);
      const int frames = 120;
      std::vector<double> samples;
      for (int rep = 0; rep < p.opts.repeats && !p.cancel; ++rep) {
        const double t0 = NowSeconds();
        for (int f = 0; f < frames; ++f) {
          glf::glDrawArrays(glf::kTriangleStrip, 0, 4);
        }
        glf::glFinish();
        const double t1 = NowSeconds();
        const double sec = t1 - t0;
        samples.push_back(sec > 0.0 ? (pixelCount / 1e6) * frames / sec : 0.0);
        if (rep == p.opts.repeats - 1 || p.cancel)
          r.fps = frames / std::max(sec, 1e-9);
      }
      r.meanThroughput = std::accumulate(samples.begin(), samples.end(), 0.0) /
                          std::max<size_t>(samples.size(), 1);
      r.medianThroughput = MedianOf(samples);
      if (!samples.empty()) {
        r.minThroughput = *std::min_element(samples.begin(), samples.end());
        r.maxThroughput = *std::max_element(samples.begin(), samples.end());
      }
      glf::glBindVertexArray(0);
      break;
    }

    case TestId::kTexture: {
      glf::glUseProgram(p.progTex);
      glf::glActiveTexture(glf::kTexture0);
      glf::glBindTexture(glf::kTex2D, p.noiseTex[0]);
      glf::glActiveTexture(glf::kTexture1);
      glf::glBindTexture(glf::kTex2D, p.noiseTex[1]);
      glf::glActiveTexture(glf::kTexture2);
      glf::glBindTexture(glf::kTex2D, p.noiseTex[2]);
      glf::glActiveTexture(glf::kTexture3);
      glf::glBindTexture(glf::kTex2D, p.noiseTex[3]);
      // Bind uniform sampler locations (0..3) — they match by name.
      glf::glUniform1i(glf::glGetUniformLocation(p.progTex, "u_tex0"), 0);
      glf::glUniform1i(glf::glGetUniformLocation(p.progTex, "u_tex1"), 1);
      glf::glUniform1i(glf::glGetUniformLocation(p.progTex, "u_tex2"), 2);
      glf::glUniform1i(glf::glGetUniformLocation(p.progTex, "u_tex3"), 3);

      glf::glBindVertexArray(p.quadVao);
      const int frames = 120;
      std::vector<double> samples;
      for (int rep = 0; rep < p.opts.repeats && !p.cancel; ++rep) {
        const double t0 = NowSeconds();
        for (int f = 0; f < frames; ++f) {
          glf::glDrawArrays(glf::kTriangleStrip, 0, 4);
        }
        glf::glFinish();
        const double t1 = NowSeconds();
        const double sec = t1 - t0;
        // "Mtex/s": pixel count * 4 texture samples per pixel, per second
        samples.push_back(
            sec > 0.0 ? (pixelCount / 1e6) * 4.0 * frames / sec : 0.0);
        if (rep == p.opts.repeats - 1 || p.cancel)
          r.fps = frames / std::max(sec, 1e-9);
      }
      r.meanThroughput = std::accumulate(samples.begin(), samples.end(), 0.0) /
                          std::max<size_t>(samples.size(), 1);
      r.medianThroughput = MedianOf(samples);
      if (!samples.empty()) {
        r.minThroughput = *std::min_element(samples.begin(), samples.end());
        r.maxThroughput = *std::max_element(samples.begin(), samples.end());
      }
      glf::glBindVertexArray(0);
      glf::glBindTexture(glf::kTex2D, 0);
      break;
    }

    case TestId::kBandwidth: {
      glf::glUseProgram(p.progBw);
      glf::glActiveTexture(glf::kTexture0);
      glf::glBindTexture(glf::kTex2D, p.bwTex[0]);
      glf::glUniform1i(glf::glGetUniformLocation(p.progBw, "u_src"), 0);
      glf::glBindVertexArray(p.quadVao);

      const int passes = 60;
      const double bytesPerPass =
          static_cast<double>(p.bwSize * p.bwSize) * 16.0 * 2.0; // R + W
      std::vector<double> samples;
      for (int rep = 0; rep < p.opts.repeats && !p.cancel; ++rep) {
        int src = 0, dst = 1;
        const double t0 = NowSeconds();
        for (int f = 0; f < passes; ++f) {
          glf::glBindFramebuffer(glf::kFramebuffer, p.bwFbo[dst]);
          glf::glViewport(0, 0, p.bwSize, p.bwSize);
          glf::glActiveTexture(glf::kTexture0);
          glf::glBindTexture(glf::kTex2D, p.bwTex[src]);
          glf::glDrawArrays(glf::kTriangleStrip, 0, 4);
          std::swap(src, dst);
        }
        glf::glFinish();
        const double t1 = NowSeconds();
        const double sec = t1 - t0;
        samples.push_back(sec > 0.0 ? (bytesPerPass * passes) / (1e9 * sec) : 0.0);
        if (rep == p.opts.repeats - 1 || p.cancel) r.fps = 1.0 / std::max(sec, 1e-9);
      }
      glf::glBindFramebuffer(glf::kFramebuffer, 0);
      glf::glViewport(0, 0, W, H);
      r.meanThroughput = std::accumulate(samples.begin(), samples.end(), 0.0) /
                          std::max<size_t>(samples.size(), 1);
      r.medianThroughput = MedianOf(samples);
      if (!samples.empty()) {
        r.minThroughput = *std::min_element(samples.begin(), samples.end());
        r.maxThroughput = *std::max_element(samples.begin(), samples.end());
      }
      glf::glBindVertexArray(0);
      glf::glBindTexture(glf::kTex2D, 0);
      break;
    }

    case TestId::kVertexHeavy: {
      glf::glUseProgram(p.progVertHeavy);
      glf::glBindVertexArray(p.quadVao);
      const int instances = 200000;
      const int vertsPerInstance = 3;
      std::vector<double> samples;
      for (int rep = 0; rep < p.opts.repeats && !p.cancel; ++rep) {
        const double t0 = NowSeconds();
        glf::glDrawArraysInstanced(glf::kTriangles, 0, 3, instances);
        glf::glFinish();
        const double t1 = NowSeconds();
        const double sec = t1 - t0;
        samples.push_back(sec > 0.0
                              ? static_cast<double>(instances) * vertsPerInstance / sec
                              : 0.0);
        if (rep == p.opts.repeats - 1 || p.cancel)
          r.fps = 1.0 / std::max(sec, 1e-9);
      }
      r.meanThroughput = std::accumulate(samples.begin(), samples.end(), 0.0) /
                          std::max<size_t>(samples.size(), 1);
      r.medianThroughput = MedianOf(samples);
      if (!samples.empty()) {
        r.minThroughput = *std::min_element(samples.begin(), samples.end());
        r.maxThroughput = *std::max_element(samples.begin(), samples.end());
      }
      glf::glBindVertexArray(0);
      break;
    }

    case TestId::kComposite:
      // Composite is computed in RunAll, not RunOne.
      break;
  }

  return r;
}

} // namespace tac
