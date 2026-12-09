shader_type canvas_item;

uniform float intensity : hint_range(0.0, 1.0) = 0.42;
uniform float softness : hint_range(0.05, 1.0) = 0.48;
uniform vec4 vignette_color : source_color = vec4(0.01, 0.01, 0.025, 1.0);

void fragment() {
	vec2 centered = UV - vec2(0.5);
	float dist = length(centered) * 1.4142135;
	float vig = smoothstep(1.0 - softness, 1.05, dist);
	COLOR = vec4(vignette_color.rgb, vig * intensity * vignette_color.a);
}
