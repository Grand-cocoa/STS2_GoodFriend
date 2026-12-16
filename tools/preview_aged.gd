extends SceneTree
## 使用本机游戏资源及模组的实际纸面脚本渲染《子程序+》，不启动对局或读取玩家存档。
## 在空白工程中运行 Godot --script 该脚本的绝对路径 -- 游戏PCK 模组PCK 输出目录。
## 需要图形渲染器，不能使用 --headless。输出目录和两个包均使用绝对路径。

const TEXTURES := ["基本老旧", "斜向折痕", "纵向折痕", "油墨磨损"]
const DEFECTS := ["无瑕疵", "缺墨", "套印偏移", "条纹"]
const CARD_UI := "res://images/atlases/ui_atlas.sprites/card/"
const CARD_SIZE := Vector2i(1068, 1410)
const CELL := Vector2i(534, 776)
const MARGIN := 42
const CREAM := Color("#fff6e2")
const GOLD := "#efc851"
const BODY_FONT_MIN := 12
const BODY_FONT_MAX := 21
const ENERGY_INLINE := "res://images/packed/sprite_fonts/defect_energy_icon.png"
const BG := Color("141024")

var font: Font
var renderer: GDScript
var output: String

func _init() -> void:
	_start.call_deferred()

func _start() -> void:
	var args := OS.get_cmdline_user_args()
	if args.size() != 3 or DisplayServer.get_name() == "headless":
		_fail("需要图形渲染器，并依次指定游戏包、模组包和输出目录。")
		return
	output = args[2]
	if not ProjectSettings.load_resource_pack(args[0], false) or (args[1] != "-" and not ProjectSettings.load_resource_pack(args[1])):
		_fail("加载资源包失败。")
		return
	DirAccess.make_dir_recursive_absolute(output)
	renderer = load("res://GoodFriend/aged/wear.gd")
	# 原版简中标题、数值与普通正文共用此资源，其中已包含缩放和基线偏移。
	font = load("res://themes/fonts/zhs/noto_sans_mono_cjksc_regular_shared.tres")
	if not renderer or not renderer.can_instantiate() or not font:
		_fail("纸面脚本或简体中文字体未能加载。")
		return
	var viewport := _viewport(CARD_SIZE)
	var card := _subroutine()
	viewport.add_child(card)
	card.position = CARD_SIZE / 2 + Vector2i(0, 24)
	card.scale = Vector2(3, 3)
	var board := _viewport(CELL * 4 + Vector2i(MARGIN, MARGIN) * 2)
	var samples := _viewport(Vector2i(CELL.x * 4, CELL.y) + Vector2i(MARGIN, MARGIN) * 2)
	var hashes := {}
	# 与模组相同的入口，同一张牌依次换样式，检查复用时的清理和普通牌残影。
	var body_text := card.get_node("CardContainer/BodyText") as RichTextLabel
	if not await _fit_body(body_text):
		_fail("正文超过牌面可用高度。")
		return
	var plain := await _render(viewport)
	var plain_hash := hash(plain.get_data())
	for row in TEXTURES.size():
		for col in DEFECTS.size():
			renderer.call("apply", card, row, col)
			var image := await _render(viewport)
			var digest := hash(image.get_data())
			if hashes.has(digest) or digest == plain_hash:
				_fail("未能渲染出独立的纹理与印刷瑕疵组合。")
				return
			hashes[digest] = true
			var name := "%02d-%s-%s.png" % [row * 4 + col + 1, TEXTURES[row], DEFECTS[col]]
			if image.save_png(output.path_join(name)) != OK:
				_fail("保存失败 " + name)
				return
			var texture := ImageTexture.create_from_image(image)
			var caption: String = TEXTURES[row] + "  ·  " + DEFECTS[col]
			_place(board, texture, row, col, caption)
			# 单行样例与设计讨论时的四张牌顺序一致，直接复用总览中的实际渲染结果。
			if row == col:
				_place(samples, texture, 0, col, caption)
	renderer.call("clear", card)
	var reset := await _render(viewport)
	if hash(reset.get_data()) != plain_hash:
		_fail("回池后仍有残留纹理。")
		return
	var result := await _render(board)
	if result.save_png(output.path_join("老旧-子程序-16种组合.png")) != OK:
		_fail("无法保存总览图。")
		return
	var examples := await _render(samples)
	if examples.save_png(output.path_join("老旧-子程序-四组样例.png")) != OK:
		_fail("无法保存四组样例。")
		return
	print("渲染完成，16 种组合均不同，清理后恢复原画。")
	quit()

func _place(board: SubViewport, texture: Texture2D, row: int, col: int, caption: String) -> void:
	var origin := Vector2(MARGIN + col * CELL.x, MARGIN + row * CELL.y)
	var tile := _part(board, "Card", texture, Rect2(origin, Vector2(CARD_SIZE) / 2.0))
	tile.texture_filter = CanvasItem.TEXTURE_FILTER_LINEAR
	_label(board, caption, Rect2(origin + Vector2(0, 701), Vector2(CELL.x, 49)), 28, CREAM)

func _viewport(size: Vector2i) -> SubViewport:
	var viewport := SubViewport.new()
	viewport.size = size
	viewport.disable_3d = true
	viewport.render_target_update_mode = SubViewport.UPDATE_DISABLED
	root.add_child(viewport)
	var background := ColorRect.new()
	background.color = BG
	background.size = size
	viewport.add_child(background)
	return viewport

func _render(viewport: SubViewport) -> Image:
	viewport.render_target_update_mode = SubViewport.UPDATE_ONCE
	await RenderingServer.frame_post_draw
	return viewport.get_texture().get_image()

## 原版正文从最大字号起适配空间，等待排版完成后按实际换行及内嵌图标的高度判断。
func _fit_body(label: RichTextLabel) -> bool:
	for point_size in range(BODY_FONT_MAX, BODY_FONT_MIN - 1, -1):
		label.add_theme_font_size_override("normal_font_size", point_size)
		await process_frame
		if label.get_content_height() <= label.size.y:
			return true
	return false

## 使用原版能力牌各部件的布局、图集、稀有度与角色着色材质。无需游戏的联网和文字脚本。
func _subroutine() -> Control:
	var card := Control.new()
	var body := Control.new()
	body.name = "CardContainer"
	card.add_child(body)
	_own(body, card)
	var portrait_group := CanvasGroup.new()
	body.add_child(portrait_group)
	var portrait := _part(portrait_group, "Portrait", load("res://images/packed/card_portraits/defect/subroutine.png"), Rect2(-125, -168, 250, 190))
	_own(portrait, card)
	var frame := _part(body, "Frame", load(CARD_UI + "card_frame_power_s.tres"), Rect2(-150, -211, 300, 422))
	_own(frame, card)
	frame.material = load("res://materials/cards/frames/card_frame_blue_mat.tres")
	var rarity := load("res://materials/cards/banners/card_banner_uncommon_mat.tres")
	# 正文的能量图标与原版一样由富文本绘制，独立于左上角的费用。
	var text := RichTextLabel.new()
	text.name = "BodyText"
	body.add_child(text)
	text.bbcode_enabled = true
	text.position = Vector2(-122, 37)
	text.size = Vector2(243, 136)
	text.scroll_active = false
	text.vertical_alignment = VERTICAL_ALIGNMENT_CENTER
	text.add_theme_font_override("normal_font", font)
	text.add_theme_constant_override("line_separation", -3)
	text.add_theme_color_override("font_shadow_color", Color("#00000040"))
	text.add_theme_constant_override("shadow_offset_x", 2)
	text.add_theme_constant_override("shadow_offset_y", 2)
	text.add_theme_color_override("default_color", CREAM)
	text.text = ("[center][color=%s]虚无[/color]。\n当你打出一张能力牌时，获得[img]%s[/img]。\n"
		+ "[color=%s]消耗[/color]。\n[color=%s]老旧[/color][/center]") % [GOLD, ENERGY_INLINE, GOLD, GOLD]
	var border := _part(body, "PortraitBorder", load(CARD_UI + "card_portrait_border_power_s.tres"), Rect2(-137.5, -164, 275, 210))
	_own(border, card)
	border.material = rarity
	var ribbon := _part(body, "TitleBanner", load(CARD_UI + "card_banner.tres"), Rect2(-163, -207, 327, 83))
	_own(ribbon, card)
	ribbon.stretch_mode = TextureRect.STRETCH_KEEP_ASPECT_COVERED
	ribbon.material = rarity
	_label(body, "子程序+", Rect2(-105, -204, 210, 54), 26, Color("#7fff00"), 12, Color("#1b6131"))
	var plaque := NinePatchRect.new()
	plaque.name = "TypePlaque"
	body.add_child(plaque)
	_own(plaque, card)
	plaque.texture = load("res://images/ui/cards/card_portrait_border_plaque2.png")
	plaque.material = rarity
	plaque.patch_margin_left = 13
	plaque.patch_margin_right = 12
	plaque.position = Vector2(-30.5, 1)
	plaque.size = Vector2(61, 37)
	_label(plaque, "能力", Rect2(8.5, 4.5, 44, 28), 16, Color("#000000c0"))
	var cost := _part(body, "EnergyIcon", load(CARD_UI + "energy_defect.tres"), Rect2(-166, -227, 64, 64))
	# 检查页展示已获得的升级牌，费用使用常态奶油色及故障机器人的蓝色描边。
	_label(cost, "1", Rect2(9, 6, 46, 56), 32, CREAM, 16, Color("#1d5673"))
	return card

func _own(node: Node, card: Control) -> void:
	node.owner = card
	node.unique_name_in_owner = true

func _part(parent: Node, part: String, texture: Texture2D, rect: Rect2) -> TextureRect:
	var item := TextureRect.new()
	parent.add_child(item)
	item.name = part
	item.texture = texture
	item.expand_mode = TextureRect.EXPAND_IGNORE_SIZE
	item.stretch_mode = TextureRect.STRETCH_KEEP_ASPECT_CENTERED
	item.position = rect.position
	item.size = rect.size
	return item

## 标题与费用使用原版阴影、描边和简体中文字体，类型文字保持半透明。
func _label(parent: Node, value: String, rect: Rect2, size: int, color: Color,
		outline := 0, outline_color := Color.TRANSPARENT) -> void:
	var label := Label.new()
	parent.add_child(label)
	label.position = rect.position
	label.size = rect.size
	label.horizontal_alignment = HORIZONTAL_ALIGNMENT_CENTER
	label.vertical_alignment = VERTICAL_ALIGNMENT_CENTER
	label.add_theme_font_override("font", font)
	label.add_theme_font_size_override("font_size", size)
	label.add_theme_color_override("font_color", color)
	if outline > 0:
		label.add_theme_color_override("font_outline_color", outline_color)
		label.add_theme_constant_override("outline_size", outline)
		label.add_theme_color_override("font_shadow_color", Color("#00000030"))
		label.add_theme_constant_override("shadow_outline_size", outline)
		label.add_theme_constant_override("shadow_offset_x", 2)
		label.add_theme_constant_override("shadow_offset_y", 2)
	label.text = value

func _fail(reason: String) -> void:
	push_error(reason)
	quit(1)
