// Stylised-realistic ocean. Wave maths must stay identical to
// OceanSurface.Displacement() in C#, apart from the distance fade below
// (which only flattens far-away water nobody can float on and see up close).
shader_type spatial;
render_mode cull_back, diffuse_burley, specular_schlick_ggx;

const int MAX_WAVES = 8;
const float GRAVITY = 9.81;

// Per wave: x, y = travel direction, z = steepness, w = wavenumber k. Set from C#.
uniform vec4 waves[MAX_WAVES];
uniform int wave_count = 0;
uniform float ocean_time = 0.0;

group_uniforms distance;
// Each wave flattens out between these many wavelengths from the mesh centre, where
// the stretched grid becomes too coarse to draw it without shimmering.
uniform float wave_fade_start = 10.0;
uniform float wave_fade_end = 22.0;
uniform float detail_fade_distance = 900.0;
group_uniforms;

group_uniforms colour;
uniform vec3 deep_color : source_color = vec3(0.01, 0.09, 0.15);
uniform vec3 shallow_color : source_color = vec3(0.03, 0.27, 0.33);
uniform vec3 scatter_color : source_color = vec3(0.1, 0.62, 0.56);
uniform float scatter_strength : hint_range(0.0, 2.0) = 0.55;
uniform float crest_tint_height = 2.5;
uniform float roughness_value : hint_range(0.0, 1.0) = 0.04;
group_uniforms;

group_uniforms detail;
uniform sampler2D detail_normal_a : hint_normal, filter_linear_mipmap, repeat_enable;
uniform sampler2D detail_normal_b : hint_normal, filter_linear_mipmap, repeat_enable;
uniform float detail_scale_a = 38.0;
uniform float detail_scale_b = 13.0;
uniform vec2 detail_drift_a = vec2(0.9, 0.4);
uniform vec2 detail_drift_b = vec2(-0.5, 0.7);
uniform float detail_strength : hint_range(0.0, 2.0) = 0.45;
group_uniforms;

group_uniforms foam;
uniform vec3 foam_color : source_color = vec3(0.9, 0.94, 0.94);
uniform sampler2D foam_noise : filter_linear_mipmap, repeat_enable;
uniform float foam_noise_scale = 22.0;
uniform float foam_start = 0.42;
uniform float foam_sharpness = 5.0;
group_uniforms;

varying vec3 v_world;
varying vec3 v_world_normal;
varying float v_height;
varying float v_crest;
varying float v_centre_dist;

void vertex() {
	vec2 centre = MODEL_MATRIX[3].xz;
	vec2 p = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xz;
	float dist = length(p - centre);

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
		float k = w.w;
		float wavelength = TAU / k;
		float fade = 1.0 - smoothstep(wavelength * wave_fade_start, wavelength * wave_fade_end, dist);
		float steep = w.z * fade;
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
	v_world_normal = normalize(cross(binormal, tangent));
	NORMAL = v_world_normal;
	v_world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	v_height = offset.y;
	v_crest = crest;
	v_centre_dist = dist;
}

vec2 detail_slope(sampler2D tex, vec2 uv) {
	return texture(tex, uv).rg * 2.0 - 1.0;
}

void fragment() {
	// Small ripples: two scrolling normal maps, faded out with distance to avoid shimmer.
	float detail_fade = 1.0 - smoothstep(detail_fade_distance * 0.3, detail_fade_distance, v_centre_dist);
	vec2 slope = detail_slope(detail_normal_a, v_world.xz / detail_scale_a + detail_drift_a * ocean_time / detail_scale_a)
		+ detail_slope(detail_normal_b, v_world.xz / detail_scale_b + detail_drift_b * ocean_time / detail_scale_b);
	vec3 n = normalize(v_world_normal + vec3(slope.x, 0.0, slope.y) * detail_strength * detail_fade);
	NORMAL = normalize((VIEW_MATRIX * vec4(n, 0.0)).xyz);

	// Body colour: darker in troughs, lighter toward crests.
	float h = clamp(v_height / crest_tint_height * 0.5 + 0.5, 0.0, 1.0);
	vec3 water = mix(deep_color, shallow_color, h * h);

	// Fake light scattering through thin wave tops, strongest seen at a glancing angle.
	float glancing = 1.0 - clamp(dot(NORMAL, VIEW), 0.0, 1.0);
	float scatter = clamp(v_height / crest_tint_height, 0.0, 1.0) * (0.35 + 0.65 * glancing);

	// Broken-up foam on the steepest crests.
	float foam_mask = clamp((v_crest - foam_start) * foam_sharpness, 0.0, 1.0);
	float breakup = texture(foam_noise, v_world.xz / foam_noise_scale + vec2(0.03, 0.02) * ocean_time).r;
	float foam = clamp(foam_mask * 1.6 - (1.0 - breakup), 0.0, 1.0);

	ALBEDO = mix(water, foam_color, foam);
	EMISSION = scatter_color * scatter * scatter_strength * (1.0 - foam) * 0.25;
	ROUGHNESS = mix(roughness_value, 0.85, foam);
	METALLIC = 0.0;
	SPECULAR = 0.35;
}
