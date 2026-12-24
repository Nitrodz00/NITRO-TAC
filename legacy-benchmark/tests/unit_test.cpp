// NITRO TAC 1.1.0
// unit_test.cpp — Unit tests for the platform-independent parts:
//   - statistics (stat.cpp)
//   - the history JSON round-trip (history.cpp)
// No OpenGL, no window, no network. Exits 0 on success, 1 on failure.
#include <cstdio>
#include <cstdlib>
#include <cstring>
#include <string>
#include <vector>

#include "../src/history.h"
#include "../src/stat.h"

namespace {

int g_failures = 0;

void Check(bool ok, const char* what) {
  if (ok) {
    std::printf("  ok   %s\n", what);
  } else {
    std::printf("  FAIL %s\n", what);
    ++g_failures;
  }
}

double Near(double a, double b, double eps = 1e-9) {
  return std::fabs(a - b) <= eps;
}

void TestStats() {
  std::printf("stats:\n");
  const std::vector<double> v = {3, 1, 2};
  Check(Near(tac::stat::Mean(v), 2.0), "mean of {3,1,2} == 2");
  Check(Near(tac::stat::Median(v), 2.0), "median of {3,1,2} == 2");
  Check(Near(tac::stat::Min(v), 1.0), "min of {3,1,2} == 1");
  Check(Near(tac::stat::Max(v), 3.0), "max of {3,1,2} == 3");

  const std::vector<double> even = {4, 1, 3, 2};
  Check(Near(tac::stat::Median(even), 2.5), "median of even set == 2.5");
  Check(Near(tac::stat::Mean(even), 2.5), "mean of even set == 2.5");

  const std::vector<double> empty;
  Check(Near(tac::stat::Mean(empty), 0.0), "mean of empty == 0");
  Check(Near(tac::stat::Median(empty), 0.0), "median of empty == 0");
}

void TestHistory() {
  std::printf("history json round-trip:\n");
  const std::string tmp = "nitro_tac_test_history.json";
  std::remove(tmp.c_str());

  {
    tac::History h = tac::History::Load(tmp);
    tac::RunRecord r;
    r.timestamp = 1700000000;
    r.gpuVendor = "NVIDIA";
    r.gpuModel = "RTX 3060";
    r.driver = "31.01";
    r.api = "OpenGL 3.3";
    r.width = 1920;
    r.height = 1080;
    r.repeats = 3;
    r.composite = 1234.5;
    tac::TestResult t;
    t.label = "2D Fill Rate";
    t.meanThroughput = 80.0;
    t.medianThroughput = 81.0;
    t.minThroughput = 79.0;
    t.maxThroughput = 82.0;
    t.fps = 60.0;
    t.score = 1000.0;
    t.repeats = 3;
    r.tests.push_back(t);
    Check(h.AddAndSave(r), "AddAndSave returns true");
  }

  // Second process view: reload and verify the fields.
  {
    tac::History h = tac::History::Load(tmp);
    Check(h.Runs().size() == 1, "one run after reload");
    if (h.Runs().size() == 1) {
      const auto& r = h.Runs()[0];
      Check(r.gpuVendor == "NVIDIA", "vendor survives round trip");
      Check(r.gpuModel == "RTX 3060", "model survives round trip");
      Check(r.width == 1920, "width survives round trip");
      Check(r.height == 1080, "height survives round trip");
      Check(r.repeats == 3, "repeats survives round trip");
      Check(Near(r.composite, 1234.5), "composite survives round trip");
      Check(r.tests.size() == 1, "one test survives round trip");
      if (!r.tests.empty()) {
        Check(r.tests[0].label == "2D Fill Rate", "test label round trip");
        Check(Near(r.tests[0].score, 1000.0), "test score round trip");
        Check(Near(r.tests[0].medianThroughput, 81.0),
              "test median round trip");
      }
    }
    // Delete it.
    Check(h.RemoveAndSave(0), "RemoveAndSave returns true");
  }
  {
    tac::History h = tac::History::Load(tmp);
    Check(h.Runs().empty(), "zero runs after delete");
  }
  std::remove(tmp.c_str());

  // Corrupt file is not an error: Load must yield an empty history.
  {
    std::FILE* f = std::fopen(tmp.c_str(), "w");
    if (f != nullptr) {
      std::fputs("this is not json at all", f);
      std::fclose(f);
    }
    tac::History h = tac::History::Load(tmp);
    Check(h.Runs().empty(), "corrupt file yields empty history");
    std::remove(tmp.c_str());
  }
}

} // namespace

int main() {
  std::printf("NITRO TAC unit tests\n");
  TestStats();
  TestHistory();
  if (g_failures == 0) {
    std::printf("\nAll tests passed.\n");
    return 0;
  }
  std::printf("\n%d test(s) FAILED.\n", g_failures);
  return 1;
}
