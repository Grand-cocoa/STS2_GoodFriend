extends SceneTree
## 在根目录运行 godot --headless --script tools/generate_wear.gd。
## 把手感不同的擦痕、折线和纸边烘焙到整卡坐标，牌面排版与原画均不进入纹理。
## 运行时只需要 paper.png（磨损、纸纹、墨层密度）与 marks.png（斜折、竖折、擦痕）。

const SOURCE := "res://tools/aged_sources/"
const OUTPUT := "res://GoodFriend/aged/"
const SIZE := Vector2i(984, 1344) # 在 300 × 422 的框外留出横幅和远古牌的余量
const SCALE := 3.0
const SEED := 916642
const TILE := Vector2i(543, 724)
# 两张对照定稿制作的蒙版共用一个裁切窗口。包含横幅和外沿留白，不能对各部件分别缩放。
const PRINT_AREA := Rect2i(12, 24, 1020, 1440)
var noise := FastNoiseLite.new()

func _init() -> void:
	var fibers := Image.load_from_file(SOURCE + "fibers.png")
	var rim := Image.load_from_file(SOURCE + "rim.png")
	var scuff := Image.load_from_file(SOURCE + "scuff.png")
	if fibers == null or fibers.get_size() != TILE * 2 or rim == null or scuff == null \
			or rim.get_size() != Vector2i(1044, 1506) or scuff.get_size() != rim.get_size():
		push_error("纸面纹理源图缺失或尺寸不匹配。")
		quit(1)
		return
	noise.seed = SEED
	noise.frequency = 1.0
	noise.fractal_octaves = 4
	var paper := Image.create(SIZE.x, SIZE.y, false, Image.FORMAT_RGB8)
	var marks := Image.create(SIZE.x, SIZE.y, false, Image.FORMAT_RGB8)
	var specks := _tile(fibers, Vector2i(0, 0))
	var diagonal := _tile(fibers, Vector2i(1, 0))
	var vertical := _tile(fibers, Vector2i(0, 1))
	rim = rim.get_region(PRINT_AREA)
	scuff = scuff.get_region(PRINT_AREA)
	for sheet in [rim, scuff]:
		sheet.resize(SIZE.x, SIZE.y, Image.INTERPOLATE_LANCZOS)
	for y in SIZE.y:
		for x in SIZE.x:
			var p := (Vector2(x, y) + Vector2(0.5, 0.5) - Vector2(SIZE) * 0.5) / SCALE
			var mottling := noise.get_noise_2d(p.x * 0.042, p.y * 0.042)
			var chips := noise.get_noise_2d(p.x * 0.49, p.y * 0.49)
			var tooth := noise.get_noise_2d(p.x * 1.77, p.y * 2.4)
			# 仅把外沿破口放进通用纸面，向内延伸的干擦痕由油墨磨损款独立控制。
			var inset := minf(149.0 - absf(p.x), 210.0 - absf(p.y))
			var edge := rim.get_pixel(x, y).r * (1.0 - smoothstep(9.0, 24.0, inset))
			var wear := maxf(edge, _edge(p, mottling, chips, tooth))
			wear = maxf(wear, specks.get_pixel(x, y).r * 0.93)
			wear = maxf(wear, smoothstep(0.67, 0.98, chips + tooth * 0.4 + mottling * 0.37) * 0.39)
			var grain := clampf(0.5 + tooth * 0.26 + chips * 0.30, 0.0, 1.0)
			paper.set_pixel(x, y, Color(wear, grain, clampf(mottling * 0.75 + 0.5, 0.0, 1.0)))
			# 整张纸的擦痕一次采样，露纸的细丝穿过横幅、内框、插画和下半部底色。
			var ink := maxf(scuff.get_pixel(x, y).r, rim.get_pixel(x, y).r)
			var fold_a := _crease(diagonal, x, y, 1)
			var fold_b := _crease(vertical, x, y, 0)
			marks.set_pixel(x, y, Color(fold_a, fold_b, ink))
	# 基本老旧也有磨痕。长划痕起于边缘，越过框线后逐渐变细，不等同于贯穿整张牌的折痕。
	_scratch(paper, Vector2(-149, -90), Vector2(-77, -134), 0.82)
	_scratch(paper, Vector2(151, -44), Vector2(58, 21), 0.78)
	_scratch(paper, Vector2(146, 126), Vector2(103, 166), 0.61)
	_scratch(paper, Vector2(133, -205), Vector2(113, -164), 0.83)
	_scratch(paper, Vector2(-147, 193), Vector2(-121, 170), 0.86)
	DirAccess.make_dir_recursive_absolute(ProjectSettings.globalize_path(OUTPUT))
	if paper.save_png(OUTPUT + "paper.png") != OK or marks.save_png(OUTPUT + "marks.png") != OK:
		push_error("无法保存老旧纹理。")
		quit(1)
		return
	quit()

func _tile(atlas: Image, index: Vector2i) -> Image:
	var tile := atlas.get_region(Rect2i(TILE * index + Vector2i(2, 2), TILE - Vector2i(4, 4)))
	tile.resize(SIZE.x, SIZE.y, Image.INTERPOLATE_LANCZOS)
	return tile

## 沿纸张纤维取样，渐变收尖。只写磨损通道，保留底层的纸纹和墨层密度。
func _scratch(sheet: Image, start: Vector2, end: Vector2, amount: float) -> void:
	var normal := (end - start).normalized().orthogonal()
	var steps := int(start.distance_to(end) * SCALE)
	for i in steps:
		var t := float(i) / steps
		var p := start.lerp(end, t)
		var pressure := noise.get_noise_2dv(p * 0.26)
		var bend := noise.get_noise_2dv(p * 0.075) * 0.9 + pressure * 0.31
		for j in range(-2, 3):
			var point := Vector2i((p + normal * (bend + j / SCALE)) * SCALE + Vector2(SIZE) * 0.5)
			var col := sheet.get_pixelv(point)
			var weight := (1.0 - smoothstep(0.16, 1.0, t)) * amount
			var width := maxf(0.55, 1.42 + pressure * 1.8)
			var fiber := clampf(0.72 + 0.95 * pressure + (col.g - 0.5), 0.0, 1.0)
			col.r = maxf(col.r, weight * fiber * (1.0 - smoothstep(0.1, width, absf(j))))
			sheet.set_pixelv(point, col)

## 露纸集中在四角与几处手指反复摩擦的位置，边缘中间保留大段完好的油墨。
func _edge(p: Vector2, mottling: float, chips: float, tooth: float) -> float:
	var corner := smoothstep(104.0, 147.0, absf(p.x)) * smoothstep(163.0, 205.0, absf(p.y))
	var d := 21.0 - (p.abs() - Vector2(128.0, 189.0)).max(Vector2.ZERO).length()
	d += 15.0 * (1.0 - smoothstep(24.0, 42.0, absf(p.y + 151.0)))
	var loss := mottling * 3.3 + chips * 2.2 + tooth * 0.9 + corner * 4.1
	var main := smoothstep(-0.45, 0.65, loss - d)
	var flecks := smoothstep(0.46, 0.77, chips + tooth * 0.34 + mottling * 0.46)
	return maxf(main, (1.0 - smoothstep(0.0, 14.0, d)) * flecks)

## 保留折痕的窄亮脊、间断和分叉，只在细处补足手牌缩放会丢失的覆盖率。
func _crease(tile: Image, x: int, y: int, slope: int) -> float:
	var center := tile.get_pixel(x, y).r
	var above := tile.get_pixel(mini(SIZE.x - 1, x + slope), maxi(0, y - 1)).r
	var below := tile.get_pixel(maxi(0, x - slope), mini(SIZE.y - 1, y + 1)).r
	var ridge := center * 0.44 + (above + below) * 0.28
	return smoothstep(0.01, 0.22, ridge) * 0.70 + smoothstep(0.08, 0.86, ridge) * 0.30
