// NITRO TAC 1.1.0
// history.h — Local run history, persisted as a single JSON file.
// Zero external dependencies: hand-written (de)serialisation.
#pragma once

#include <string>
#include <vector>

#include "tests.h"

namespace tac {

struct RunRecord {
  long long timestamp = 0;   // seconds since epoch
  std::string gpuVendor;
  std::string gpuModel;
  std::string driver;
  std::string api;           // "OpenGL 3.3"
  int width = 0, height = 0;
  int repeats = 0;
  double composite = 0.0;
  std::vector<TestResult> tests;

  // Human-readable "YYYY-MM-DD HH:MM:SS" local time.
  std::string TimeString() const;
};

class History {
 public:
  // Loads from %APPDATA%/NITRO_TAC/history.json (or the given path).
  // A missing or corrupt file is not an error: it yields an empty history.
  static History Load(const std::string& pathOverride = "");

  // Default path: %APPDATA%/NITRO_TAC/history.json
  static std::string DefaultPath();

  const std::vector<RunRecord>& Runs() const { return runs_; }

  // Appends a run to memory and to disk. Returns false on write failure.
  bool AddAndSave(const RunRecord& rec);

  // Deletes the run with the given index and saves. Returns false on
  // failure or out-of-range index.
  bool RemoveAndSave(size_t index);

  bool Save();

  const std::string& LastError() const { return lastError_; }

 private:
  std::vector<RunRecord> runs_;
  std::string path_;
  mutable std::string lastError_;

  std::string ToJson() const;
  bool FromJson(const std::string& json);
};

} // namespace tac
