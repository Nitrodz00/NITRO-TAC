// NITRO TAC 1.1.0
// history.cpp — JSON run-history persistence (hand-rolled, no external libs).
#include "history.h"

#include <windows.h>
#include <shlobj.h>

#include <cstdio>
#include <cstdlib>
#include <ctime>
#include <fstream>
#include <sstream>

#pragma comment(lib, "shell32.lib")

namespace tac {

std::string RunRecord::TimeString() const {
  time_t t = static_cast<time_t>(timestamp);
  char buf[32];
  struct tm tmv = {};
  localtime_s(&tmv, &t);
  strftime(buf, sizeof(buf), "%Y-%m-%d %H:%M:%S", &tmv);
  return buf;
}

std::string History::DefaultPath() {
  wchar_t appdata[MAX_PATH] = {};
  if (::SHGetFolderPathW(nullptr, CSIDL_APPDATA, nullptr, 0, appdata) != S_OK) {
    return "history.json";
  }
  // %APPDATA%/NITRO_TAC/history.json
  std::wstring p = appdata;
  p += L"\\NITRO_TAC";
  ::CreateDirectoryW(p.c_str(), nullptr);
  p += L"\\history.json";
  // Wide -> narrow UTF-8.
  int n = WideCharToMultiByte(CP_UTF8, 0, p.data(), -1, nullptr, 0,
                              nullptr, nullptr);
  std::string out(static_cast<size_t>(n > 0 ? n - 1 : 0), '\0');
  if (n > 1) {
    WideCharToMultiByte(CP_UTF8, 0, p.data(), -1, &out[0], n - 1,
                         nullptr, nullptr);
  }
  return out;
}

History History::Load(const std::string& pathOverride) {
  History h;
  h.path_ = pathOverride.empty() ? DefaultPath() : pathOverride;
  std::ifstream in(h.path_);
  if (in) {
    std::ostringstream all;
    all << in.rdbuf();
    h.FromJson(all.str());
  }
  return h;
}

bool History::Save() {
  std::ofstream out(path_);
  if (!out) {
    lastError_ = "Could not open " + path_ + " for writing";
    return false;
  }
  out << ToJson();
  out.flush();
  if (!out) {
    lastError_ = "Write failed for " + path_;
    return false;
  }
  return true;
}

bool History::AddAndSave(const RunRecord& rec) {
  runs_.push_back(rec);
  return Save();
}

bool History::RemoveAndSave(size_t index) {
  if (index >= runs_.size()) return false;
  runs_.erase(runs_.begin() + static_cast<long>(index));
  return Save();
}

// ---------------------------------------------------------------------------
// Minimal JSON helpers (enough for this fixed schema — no generic parser).
// ---------------------------------------------------------------------------

namespace {

std::string JsonEscape(const std::string& s) {
  std::string out;
  out.reserve(s.size() + 8);
  for (char c : s) {
    switch (c) {
      case '"': out += "\\\""; break;
      case '\\': out += "\\\\"; break;
      case '\n': out += "\\n"; break;
      case '\r': out += "\\r"; break;
      case '\t': out += "\\t"; break;
      default: out += c;
    }
  }
  return out;
}

// Extracts the value of a "key": "value" string field from a JSON object
// fragment. Returns false when absent.
bool JsonGetString(const std::string& obj, const std::string& key,
                   std::string* out) {
  const std::string needle = "\"" + key + "\":";
  size_t pos = obj.find(needle);
  if (pos == std::string::npos) return false;
  pos += needle.size();
  while (pos < obj.size() && obj[pos] != '"') ++pos;
  if (pos >= obj.size()) return false;
  ++pos;
  std::string v;
  while (pos < obj.size() && obj[pos] != '"') {
    if (obj[pos] == '\\' && pos + 1 < obj.size()) {
      ++pos;
      switch (obj[pos]) {
        case 'n': v += '\n'; break;
        case 't': v += '\t'; break;
        case 'r': v += '\r'; break;
        case '"': v += '"'; break;
        case '\\': v += '\\'; break;
        default: v += obj[pos];
      }
    } else {
      v += obj[pos];
    }
    ++pos;
  }
  if (out != nullptr) *out = v;
  return true;
}

// Extracts "key": number
bool JsonGetDouble(const std::string& obj, const std::string& key,
                   double* out) {
  const std::string needle = "\"" + key + "\":";
  size_t pos = obj.find(needle);
  if (pos == std::string::npos) return false;
  pos += needle.size();
  char* end = nullptr;
  double v = strtod(obj.c_str() + pos, &end);
  if (end == nullptr) return false;
  if (out != nullptr) *out = v;
  return true;
}

// Splits a top-level JSON array body into element strings.
std::vector<std::string> SplitArrayBody(const std::string& arr) {
  std::vector<std::string> items;
  size_t start = arr.find('[');
  if (start == std::string::npos) return items;
  start += 1;
  size_t end = arr.rfind(']');
  if (end == std::string::npos || end <= start) return items;
  std::string body = arr.substr(start, end - start);

  int depth = 0;
  bool inStr = false;
  size_t itemStart = 0;
  for (size_t i = 0; i < body.size(); ++i) {
    char c = body[i];
    if (inStr) {
      if (c == '\\') ++i;
      else if (c == '"') inStr = false;
    } else if (c == '"') {
      inStr = true;
    } else if (c == '{' || c == '[') {
      ++depth;
    } else if (c == '}' || c == ']') {
      --depth;
    } else if (c == ',' && depth == 0) {
      items.push_back(body.substr(itemStart, i - itemStart));
      itemStart = i + 1;
    }
  }
  if (itemStart < body.size()) items.push_back(body.substr(itemStart));
  // Trim spaces.
  for (auto& it : items) {
    size_t a = it.find_first_not_of(" \t\r\n");
    size_t b = it.find_last_not_of(" \t\r\n");
    if (a == std::string::npos) it.clear();
    else it = it.substr(a, b - a + 1);
  }
  return items;
}

} // anonymous namespace

// Extracts "key": integer (skipping spaces after the colon).
bool JsonGetLong(const std::string& obj, const std::string& key, long* out) {
  const std::string needle = "\"" + key + "\":";
  size_t pos = obj.find(needle);
  if (pos == std::string::npos) return false;
  pos += needle.size();
  while (pos < obj.size() && (obj[pos] == ' ' || obj[pos] == '\t')) ++pos;
  char* end = nullptr;
  long v = strtol(obj.c_str() + pos, &end, 10);
  if (end == nullptr) return false;
  if (out != nullptr) *out = v;
  return true;
}

std::string History::ToJson() const {
  std::ostringstream out;
  out << "{\"runs\":[";
  bool first = true;
  for (const auto& r : runs_) {
    if (!first) out << ",";
    first = false;
    out << "{";
    out << "\"timestamp\":" << r.timestamp << ",";
    out << "\"gpuVendor\":\"" << JsonEscape(r.gpuVendor) << "\",";
    out << "\"gpuModel\":\"" << JsonEscape(r.gpuModel) << "\",";
    out << "\"driver\":\"" << JsonEscape(r.driver) << "\",";
    out << "\"api\":\"" << JsonEscape(r.api) << "\",";
    out << "\"width\":" << r.width << ",\"height\":" << r.height << ",";
    out << "\"repeats\":" << r.repeats << ",";
    out << "\"composite\":" << r.composite << ",\"tests\":[";
    bool tf = true;
    for (const auto& t : r.tests) {
      if (!tf) out << ",";
      tf = false;
      out << "{";
      out << "\"label\":\"" << JsonEscape(t.label) << "\",";
      out << "\"mean\":" << t.meanThroughput << ",";
      out << "\"median\":" << t.medianThroughput << ",";
      out << "\"min\":" << t.minThroughput << ",";
      out << "\"max\":" << t.maxThroughput << ",";
      out << "\"fps\":" << t.fps << ",";
      out << "\"score\":" << t.score << ",";
      out << "\"repeats\":" << t.repeats;
      out << "}";
    }
    out << "]}";
  }
  out << "]}";
  return out.str();
}

bool History::FromJson(const std::string& json) {
  size_t runsPos = json.find("\"runs\":");
  if (runsPos == std::string::npos) {
    lastError_ = "Malformed history file (no \"runs\" array)";
    return false;
  }
  size_t arrStart = json.find('[', runsPos);
  if (arrStart == std::string::npos) {
    lastError_ = "Malformed history file (no array start)";
    return false;
  }
  std::vector<std::string> items =
      SplitArrayBody(json.substr(arrStart));
  runs_.clear();
  runs_.reserve(items.size());
  for (const auto& item : items) {
    if (item.empty() || item[0] != '{') continue;
    RunRecord r;
    long ts = 0;
    JsonGetLong(item, "timestamp", &ts);
    r.timestamp = ts;
    JsonGetString(item, "gpuVendor", &r.gpuVendor);
    JsonGetString(item, "gpuModel", &r.gpuModel);
    JsonGetString(item, "driver", &r.driver);
    JsonGetString(item, "api", &r.api);
    int w = 0, h = 0, rep = 0;
    long lw = 0, lh = 0, lrep = 0;
    JsonGetLong(item, "width", &lw);
    JsonGetLong(item, "height", &lh);
    JsonGetLong(item, "repeats", &lrep);
    w = static_cast<int>(lw);
    h = static_cast<int>(lh);
    rep = static_cast<int>(lrep);
    r.width = w;
    r.height = h;
    r.repeats = rep;
    JsonGetDouble(item, "composite", &r.composite);

    // Parse the nested tests array.
    size_t testsPos = item.find("\"tests\":");
    if (testsPos != std::string::npos) {
      size_t tArr = item.find('[', testsPos);
      if (tArr != std::string::npos) {
        auto testItems = SplitArrayBody(item.substr(tArr));
        for (const auto& ti : testItems) {
          if (ti.empty() || ti[0] != '{') continue;
          TestResult tr;
          JsonGetString(ti, "label", &tr.label);
          JsonGetDouble(ti, "mean", &tr.meanThroughput);
          JsonGetDouble(ti, "median", &tr.medianThroughput);
          JsonGetDouble(ti, "min", &tr.minThroughput);
          JsonGetDouble(ti, "max", &tr.maxThroughput);
          JsonGetDouble(ti, "fps", &tr.fps);
          JsonGetDouble(ti, "score", &tr.score);
          long trep = 0;
          JsonGetLong(ti, "repeats", &trep);
          tr.repeats = static_cast<int>(trep);
          r.tests.push_back(tr);
        }
      }
    }
    runs_.push_back(r);
  }
  return true;
}

} // namespace tac
