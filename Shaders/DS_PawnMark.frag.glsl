#version 450

// Marks the pixels that show a pawn. The square lies just below the layers pawns are drawn in, so whatever hides it is
// a pawn, or something above one. The mark is a stencil bit set where the depth test fails. No color is drawn.

layout(location = 0) in vec2 vWorld;
layout(location = 0) out vec4 outColor;

void main() { outColor = vec4(0.0); }
