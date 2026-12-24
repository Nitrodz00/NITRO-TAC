// NITRO TAC 1.1.0
// stat.h — Small pure statistics helpers (mean/median/min/max).
// Deliberately dependency-free so the unit tests can link against this
// without touching any Windows or OpenGL code.
#pragma once

#include <vector>

namespace tac {
namespace stat {

double Mean(const std::vector<double>& v);
double Median(const std::vector<double>& v);
double Min(const std::vector<double>& v);
double Max(const std::vector<double>& v);

} // namespace stat
} // namespace tac
