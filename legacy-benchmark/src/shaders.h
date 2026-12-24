// NITRO TAC 1.1.0
// shaders.h — GLSL ES 330 core sources used by the GPU tests.
// All are written from scratch for NITRO TAC.
#pragma once

namespace sh {

// Generic vertex shader: passes through position and computes a varying.
const char* VertexPassthrough() {
  return R"GLSL(
#version 330 core
layout(location=0) in vec4 a_pos;
out vec2 v_uv;
void main() {
  gl_Position = a_pos;
  v_uv = a_pos.xy * 0.5 + 0.5;
}
)GLSL";
}

// Fragment shader: pure pixel throughput — no texture, many FMA.
const char* FragmentFill() {
  return R"GLSL(
#version 330 core
in vec2 v_uv;
out vec4 out_color;
void main() {
  vec3 c = vec3(v_uv.x, v_uv.y, 0.5);
  for (int i = 0; i < 64; ++i) {
    c = c * 0.5 + 0.5;
  }
  out_color = vec4(c, 1.0);
}
)GLSL";
}

// Texture-heavy fragment shader: samples 4 texture units, used for
// texture throughput tests.
const char* FragmentTexture() {
  return R"GLSL(
#version 330 core
in vec2 v_uv;
out vec4 out_color;
uniform sampler2D u_tex0;
uniform sampler2D u_tex1;
uniform sampler2D u_tex2;
uniform sampler2D u_tex3;
void main() {
  vec4 c = texture(u_tex0, v_uv);
  c += texture(u_tex1, v_uv * 0.5);
  c += texture(u_tex2, v_uv * 0.25);
  c += texture(u_tex3, v_uv * 0.125);
  out_color = c * 0.25;
}
)GLSL";
}

// Heavy vertex shader: many trig operations per vertex, used to push the
// vertex pipeline harder.
const char* VertexHeavy() {
  return R"GLSL(
#version 330 core
layout(location=0) in vec4 a_pos;
out vec2 v_uv;
void main() {
  vec3 p = vec3(a_pos.xyz);
  for (int i = 0; i < 32; ++i) {
    p = p * 0.999 + 0.001;
  }
  gl_Position = vec4(p, 1.0);
  v_uv = p.xy;
}
)GLSL";
}

} // namespace sh
