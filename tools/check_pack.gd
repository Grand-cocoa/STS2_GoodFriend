extends SceneTree
## 在空工程里挂载生成的 PCK，逐项验证纹理尺寸与本地化 JSON，避免误读源码目录的文件。

func _init() -> void:
	var args := OS.get_cmdline_user_args()
	if args.size() != 2 or not ProjectSettings.load_resource_pack(args[0]):
		push_error("Cannot mount resource pack")
		quit(1)
		return
	var paths := FileAccess.get_file_as_string(args[1]).split("\n", false)
	for path in paths:
		if path.ends_with(".png"):
			var image := ResourceLoader.load(path) as Texture2D
			if not image or not valid_texture_size(path, image.get_size()):
				push_error("Missing or invalid texture " + path)
				quit(1)
				return
		elif not JSON.parse_string(FileAccess.get_file_as_string(path)) is Dictionary:
			push_error("Invalid localization " + path)
			quit(1)
			return
	print("Verified ", paths.size(), " resources from the mounted GoodFriend PCK")
	quit(0)

## 审稿场景保留各自的宽幅比例，遗物使用透明方图。其余资源按固定规格校验。
func valid_texture_size(path: String, size: Vector2i) -> bool:
	if "/events/" in path:
		return size.y > 0 and size.x >= 2 * size.y
	if "/relics/" in path:
		return size.x == size.y and size.x >= 96
	if "/enchantments/" in path:
		return size == Vector2i(64, 64)
	if "/icons/" in path:
		return size == Vector2i(96, 96)
	return size == Vector2i(500, 380)
