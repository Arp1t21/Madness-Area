shader_type canvas_item;

uniform vec4 flash_color : source_color = vec4(1.0, 0.96, 0.92, 1.0);
uniform float flash_amount : hint_range(0.0, 1.0) = 0.0;
uniform float brightness : hint_range(0.5, 2.0) = 1.0;
uniform float shadow_lift : hint_range(0.0, 0.25) = 0.0;

void fragment() {
	vec4 tex = texture(TEXTURE, UV) * COLOR;
	float lum = dot(clamp(tex.rgb, vec3(0.0), vec3(1.0)), vec3(0.299, 0.587, 0.114));
	float mask = smoothstep(0.04, 0.22, lum);
	vec3 lit = max(tex.rgb * brightness, vec3(0.0));
	vec3 clamped_lit = clamp(lit, vec3(0.0), vec3(1.0));
	lit += (vec3(1.0) - clamped_lit) * (shadow_lift * mask);
	vec3 col = mix(lit, flash_color.rgb, clamp(flash_amount, 0.0, 1.0));
	COLOR = vec4(col, tex.a);
}
