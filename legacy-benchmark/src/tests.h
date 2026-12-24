// NITRO TAC 1.1.0
// tests.h — The GPU benchmark suite: 7 tests, statistics and scoring.
#pragma once

#include <windows.h>

#include <functional>
#include <string>
#include <vector>

namespace tac {

struct GpuInfo;  // from gpu_info.h

// One measured sample (a single run of a test).
struct Sample {
  double seconds = 0.0;   // duration of the measured phase
  double units = 0.0;    // work done in the measured phase (pixels, verts, GB)
  double throughput = 0.0; // units / second
};

// Result of one test after all repeats.
struct TestResult {
  std::string testId;
  std::string label;
  double meanThroughput = 0.0;
  double medianThroughput = 0.0;
  double minThroughput = 0.0;
  double maxThroughput = 0.0;
  double fps = 0.0;
  double score = 0.0;      // relative points
  int repeats = 0;
};

enum class TestId {
  k2DFill,
  kVertex,
  kFragment,
  kTexture,
  kBandwidth,
  kVertexHeavy,
  kComposite,
};

const char* TestName(TestId id);        // "2D Fill Rate", ...
double ScoreOf(const TestResult& r);     // points, 0..10000-ish

// ---- The engine -----------------------------------------------------------
// A TestSession owns one OpenGL context (its own HWND child or the window's
// HDC) and runs tests on it.
struct RunOptions {
  int width = 1920;
  int height = 1080;
  int repeats = 3;      // 1..5
  bool visible = true;  // render to a visible child window vs. offscreen
};

class BenchmarkEngine {
 public:
  // progress: (completedTests, totalTests, currentTestLabel)
  using ProgressFn = std::function<void(int, int, const std::string&)>;

  explicit BenchmarkEngine(HINSTANCE hinstance);
  ~BenchmarkEngine();

  // Creates the hidden child window + GL context + loads all functions.
  // Fills gpuInfo_ (GL-derived fields). On failure returns false and
  // .error holds a user-readable reason.
  bool Start(const RunOptions& opts, GpuInfo* gpuInfo);

  // Runs the selected tests (in the fixed NITRO TAC order). If kComposite
  // is selected, all non-composite tests run and one aggregate is added.
  // Safe to call from any thread; blocks until done. Cancel() stops it.
  std::vector<TestResult> RunAll(std::vector<TestId> ids, const ProgressFn& progress);

  void Cancel();
  bool Cancelled() const;

  // A single test (for "run one" flows).
  TestResult RunOne(TestId id);

  // Stops the engine and releases the GL context.
  void Stop();

  const std::string& Error() const { return error_; }

 private:
  struct Impl;
  Impl* p_;
  std::string error_;
};

} // namespace tac
