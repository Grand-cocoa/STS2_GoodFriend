extends RefCounted
## 在各印刷部件上方复用原纹理的透明轮廓。所有部件采样同一张整卡纸面，
## 原材质、流光、文字、费用、附魔和富文本内嵌图标保持原版绘制顺序。

const PAPER := preload("res://GoodFriend/aged/paper.png")
const MARKS := preload("res://GoodFriend/aged/marks.png")
const WEAR := preload("res://GoodFriend/aged/wear.gdshader")
const LAYERS := &"goodfriend_print_layers"
const PARTS := ["Portrait", "Frame", "PortraitBorder", "TitleBanner", "TypePlaque",
	"AncientPortrait", "AncientBorder", "AncientTextBg", "AncientBanner"]

static func apply(card: Control, pattern: int, defect: int) -> void:
	var layers: Array = card.get_meta(LAYERS, [])
	if layers.is_empty():
		for part in PARTS:
			var original := card.get_node_or_null("%" + part) as Control
			if original is TextureRect or original is NinePatchRect:
				layers.append(_add_layer(original))
		card.set_meta(LAYERS, layers)
	for layer in layers:
		var original: Control = layer.get_parent()
		var source: Texture2D = original.get("texture")
		layer.visible = original.visible and source != null
		layer.texture = source if layer.visible else null
		if not layer.visible:
			continue
		var mat: ShaderMaterial = layer.material
		mat.set_shader_parameter("pattern", pattern)
		mat.set_shader_parameter("defect", defect)
		_align(layer)

## 回池或换成普通牌时不保留高清插画引用。再次显示老旧牌可直接复用节点。
static func clear(card: Control) -> void:
	for layer in card.get_meta(LAYERS, []):
		layer.visible = false
		layer.texture = null

static func _add_layer(original: Control) -> Control:
	var layer: Control
	if original is NinePatchRect:
		var plaque := NinePatchRect.new()
		for side in [SIDE_LEFT, SIDE_TOP, SIDE_RIGHT, SIDE_BOTTOM]:
			plaque.set_patch_margin(side, original.get_patch_margin(side))
		layer = plaque
	else:
		var rect := TextureRect.new()
		rect.expand_mode = TextureRect.EXPAND_IGNORE_SIZE
		rect.stretch_mode = original.stretch_mode
		layer = rect
	layer.name = "GoodFriendWear"
	layer.mouse_filter = Control.MOUSE_FILTER_IGNORE
	var mat := ShaderMaterial.new()
	mat.shader = WEAR
	mat.set_shader_parameter("paper", PAPER)
	mat.set_shader_parameter("marks", MARKS)
	layer.material = mat
	original.add_child(layer)
	# 类型标签是底牌的子节点，必须先画底牌纹理，再画字。
	original.move_child(layer, 0)
	layer.set_anchors_and_offsets_preset(Control.PRESET_FULL_RECT)
	# 原版会推迟一帧按语言调整类型底牌的位置和宽度。
	original.item_rect_changed.connect(_align.bind(layer))
	return layer

static func _align(layer: Control) -> void:
	var original := layer.get_parent() as Control
	var source: Texture2D = layer.get("texture")
	if source == null:
		return
	# 坐标只到 CardContainer 为止，随整卡一起位移、旋转、缩放，检查页换高清图也不改变定位。
	var transform := original.get_transform()
	if original.get_parent() is CanvasGroup:
		transform = original.get_parent().get_transform() * transform
	var mat := layer.material as ShaderMaterial
	mat.set_shader_parameter("part_rect", Vector4(transform.origin.x, transform.origin.y,
		transform.x.x, transform.y.y))
	var bounds := Rect2(Vector2.ZERO, source.get_size())
	var pixels := source.get_size()
	if source is AtlasTexture and source.atlas != null:
		bounds = source.region
		pixels = source.atlas.get_size()
	var low := (bounds.position + Vector2(0.5, 0.5)) / pixels
	var high := (bounds.end - Vector2(0.5, 0.5)) / pixels
	mat.set_shader_parameter("uv_limits", Vector4(low.x, low.y, high.x, high.y))
	mat.set_shader_parameter("ink_step", 1.65 * source.get_width() / (pixels.x * maxf(1.0, original.size.x * transform.x.x)))
