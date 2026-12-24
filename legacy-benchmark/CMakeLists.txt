# NITRO TAC 1.1.0 — GPU benchmark (Win32 + OpenGL 3.3 core, zero external
# dependencies). Built with MSVC + CMake. See build.bat for the one-shot
# build script.
cmake_minimum_required(VERSION 3.15)
project(NITRO_TAC CXX)

set(CMAKE_CXX_STANDARD 17)
set(CMAKE_CXX_STANDARD_REQUIRED ON)
set(CMAKE_CXX_EXTENSIONS OFF)

if(MSVC)
  add_compile_options(/W4 /utf-8 /EHsc /GR-)
  add_compile_definitions(NOMINMAX UNICODE _CRT_SECURE_NO_WARNINGS)
endif()

# --- The GUI application ----------------------------------------------------
add_executable(nitro_tac WIN32
  app.rc
  src/main.cpp
  src/ui.cpp
  src/tests.cpp
  src/gl_loader.cpp
  src/gl_funcs.cpp
  src/gpu_info.cpp
  src/history.cpp
  src/stat.cpp
)

target_include_directories(nitro_tac PRIVATE src)
target_link_libraries(nitro_tac PRIVATE
  opengl32   # WGL + the GL entry points resolved at runtime
  dxgi       # adapter/driver info
  shell32    # %APPDATA%
  comctl32   # common controls v6 (tabs, progress, list views)
  comdlg32   # GetSaveFileName
)
if(MSVC)
  # app.rc already embeds app.manifest as resource ID 1 (RT_MANIFEST).
  target_link_options(nitro_tac PRIVATE /MANIFEST:NO)
endif()

# --- Unit tests -------------------------------------------------------------
enable_testing()
add_executable(nitro_tac_tests
  tests/unit_test.cpp
  src/stat.cpp
  src/history.cpp
)
target_include_directories(nitro_tac_tests PRIVATE src)
target_link_libraries(nitro_tac_tests PRIVATE shell32)
add_test(NAME unit COMMAND nitro_tac_tests)
