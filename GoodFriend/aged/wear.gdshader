shader_type canvas_item;
render_mode unshaded;

// 只在原印刷层上绘制纸张、墨迹和磨损。两张纹理共用整卡坐标，不按插画边界裁剪。
uniform sampler2D paper : filter_linear, repeat_disable;
uniform sampler2D marks : filter_linear, repeat_disable;
uniform int pattern;
uniform int defect;
uniform vec4 part_rect;
uniform vec4 uv_limits;
uniform float ink_step;
varying vec2 sheet;

const int DIAGONAL = 1;
const int VERTICAL = 2;
const int RUBBED = 3;
const int LOW_INK = 1;
const int MISPRINT = 2;
const int STRIPES = 3;

void vertex() {
	// 只用卡牌局部位置定位纸面。UV 只用于采样原图集，避免把内框当成第二个纸边。
	sheet = (part_rect.xy + VERTEX * part_rect.zw) / vec2(328.0, 448.0) + 0.5;
}

float ink(vec4 sample_color) {
	return (0.24 + dot(sample_color.rgb, vec3(0.22, 0.53, 0.25))) * sample_color.a;
}

float damage(vec3 mask) {
	if (pattern == DIAGONAL) return mask.r;
	if (pattern == VERTICAL) return mask.g;
	if (pattern == RUBBED) return mask.b;
	return 0.0;
}

// 用整卡纸纹的不同尺度模拟供墨不均。左侧有间断的纵向浅印，靠近底边时多一处斜向浅斑。
// 两处之间留出完整的深墨，避免给整张牌叠一层白雾。
float low_ink(vec2 p, float density, float grain) {
	float cluster = texture(paper, p * vec2(0.34, 0.24) + vec2(0.42, 0.37)).b - 0.5;
	float drag = texture(paper, p * vec2(0.86, 0.11) + vec2(0.05, 0.62)).b - 0.5;
	float x = p.x + cluster * 0.09 + density * 0.045;
	float y = p.y + density * 0.05 + grain * 0.025;
	float left = 1.0 - smoothstep(0.012, 0.115, abs(x - 0.255 + 0.03 * (y - 0.55)));
	float corner = length(vec2((x - 0.805) * 0.46, y - 0.835 + (x - 0.805) * 0.48));
	float sweep = 1.0 - smoothstep(0.008, 0.104, corner);
	float loss = 0.24 + 0.24 * left * smoothstep(0.12, 0.62, y) + 0.21 * sweep;
	loss += 0.49 * cluster + 0.20 * drag + 0.13 * density;
	// 浅印内部仍有吃墨的细纤维，保留碎边，避免大块光滑的灰斑。
	float fibers = 1.0 - smoothstep(0.0, 0.055, abs(density + 0.12 * grain));
	float tooth = clamp(0.144 + fibers * 0.148 + grain * 0.22 + density * 0.13, 0.0, 0.27);
	return smoothstep(0.04, 0.64, loss) * tooth;
}

void fragment() {
	vec3 stock = texture(paper, sheet).rgb;
	float grain = stock.g - 0.5;
	float density = stock.b - 0.5;
	float scar = damage(texture(marks, sheet).rgb);
	float surface = max(stock.r, scar);
	vec2 pixel = 1.0 / vec2(textureSize(marks, 0));
	// 磨破表层时留下极窄的暗边和纤维高光，强度随纸张粗糙程度变化。
	float shoulder = damage(texture(marks, sheet - vec2(1.65, 0.8) * pixel).rgb);
	float relief = max(0.0, shoulder - scar);
	vec3 paper_color = mix(vec3(0.67, 0.46, 0.30), vec3(1.0, 0.893, 0.70),
		clamp(0.48 + 0.53 * surface + grain + density * 0.3, 0.0, 1.0));
	float mottling = grain * 0.095 + density * 0.034;
	float alpha = abs(mottling) + 0.28 * relief;
	vec3 tint = mottling > 0.0 && relief < 0.04 ? vec3(0.90, 0.86, 0.77) : vec3(0.038, 0.024, 0.022);
	if (defect == LOW_INK) {
		float wash = low_ink(sheet, density, grain);
		tint = mix(tint, vec3(0.86, 0.88, 0.94), wash / max(0.001, wash + alpha));
		alpha += wash;
	} else if (defect == MISPRINT) {
		// 套印错位只在实际印刷轮廓处着色，采样限制在当前图集条目内。
		vec2 delta = vec2(ink_step * (1.0 + density * 0.24), 0.0);
		float left = ink(texture(TEXTURE, clamp(UV - delta, uv_limits.xy, uv_limits.zw)));
		float right = ink(texture(TEXTURE, clamp(UV + delta, uv_limits.xy, uv_limits.zw)));
		float fringe = smoothstep(0.04, 0.56, abs(left - right)) * 0.86;
		vec3 plate = left > right ? vec3(0.03, 0.91, 1.0) : vec3(1.0, 0.045, 0.22);
		tint = mix(tint, plate, fringe / max(0.001, fringe + alpha));
		alpha = max(alpha, fringe);
	} else if (defect == STRIPES) {
		// 喷头断线保持水平，以墨层密度控制局部断续。
		float row = sheet.y * 448.0;
		float d = min(min(abs(row - 44.0), abs(row - 184.0)), abs(row - 185.5));
		d = min(d, min(min(abs(row - 267.0), abs(row - 349.0)), abs(row - 399.0)));
		float track = 1.0 - smoothstep(0.05, max(0.48, fwidth(row) * 0.75), d);
		float line = track * clamp(0.16 + 0.35 * density + 0.42 * grain, 0.0, 0.30);
		tint = mix(tint, vec3(0.64, 0.80, 0.90), line / max(0.001, line + alpha));
		alpha = max(alpha, line);
	}
	// 擦破之后露出的纸芯不受套印重影影响。
	float bare = clamp(surface * (0.97 + grain * 0.33), 0.0, 0.99);
	tint = mix(tint, paper_color, bare / max(0.001, bare + alpha * (1.0 - bare)));
	COLOR = vec4(tint, COLOR.a * (bare + alpha * (1.0 - bare)));
}
