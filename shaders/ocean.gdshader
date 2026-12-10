// Stylised-realistic ocean. Grey-box quality for now; the look gets art-directed later.
// Wave maths must stay identical to OceanSurface.Displacement() in C#.
shader_type spatial;
render_mode cull_back, diffuse_burley, specular_schlick_ggx;

const int MAX_WAVES = 8;
const float GRAVITY = 9.81;

// Per wave: x, y = travel direction, z = steepness, w = wavenumber k. Set from C#.
uniform vec4 waves[MAX_WAVES];
uniform int wave_count = 0;
uniform float ocean_time = 0.0;

group_uniforms look;
uniform vec3 deep_color : source_color = vec3(0.02, 0.16, 0.24);
uniform vec3 shallow_color : source_color = vec3(0.05, 0.42, 0.48);
uniform vec3 foam_color : source_color = vec3(0.92, 0.95, 0.95);
uniform float crest_tint_height = 2.5;
uniform float foam_start = 0.55;
uniform float foam_sharpness = 6.0;
uniform float roughness_value : hint_range(0.0, 1.0) = 0.06;
group_uniforms;

varying float v_height;
varying float v_crest;

void vertex() {
	vec2 p = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xz;
	vec3 offset = vec3(0.0);
	vec3 tangent = vec3(1.0, 0.0, 0.0);
	vec3 binormal = vec3(0.0, 0.0, 1.0);
	float crest = 0.0;

	for (int i = 0; i < MAX_WAVES; i++) {
		if (i >= wave_count) {
			break;
		}
		vec4 w = waves[i];
		vec2 d = w.xy;
		float steep = w.z;
		float k = w.w;
		float a = steep / k;
		float c = sqrt(GRAVITY / k);
		float f = k * dot(d, p) - k * c * ocean_time;
		float s = sin(f);
		float co = cos(f);

		offset += vec3(d.x * a * co, a * s, d.y * a * co);
		tangent += vec3(-d.x * d.x * steep * s, d.x * steep * co, -d.x * d.y * steep * s);
		binormal += vec3(-d.x * d.y * steep * s, d.y * steep * co, -d.y * d.y * steep * s);
		crest += steep * s;
	}

	// The ocean node only ever translates, so a world offset is also a local offset.
	VERTEX += offset;
	NORMAL = normalize(cross(binormal, tangent));
	v_height = offset.y;
	v_crest = crest;
}

void fragment() {
	float h = clamp(v_height / crest_tint_height * 0.5 + 0.5, 0.0, 1.0);
	vec3 water = mix(deep_color, shallow_color, h * h);

	float fresnel = pow(1.0 - clamp(dot(NORMAL, VIEW), 0.0, 1.0), 5.0);
	water = mix(water, water * 0.6 + vec3(0.05, 0.08, 0.1), fresnel * 0.5);

	float foam = clamp((v_crest - foam_start) * foam_sharpness, 0.0, 1.0);
	ALBEDO = mix(water, foam_color, foam);
	ROUGHNESS = mix(roughness_value, 0.8, foam);
	METALLIC = 0.0;
	SPECULAR = 0.5;
}
