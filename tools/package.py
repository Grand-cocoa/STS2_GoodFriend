"""Build the gameplay DLL and a resource-only Godot pack, then verify and zip the install."""
import argparse
import json
import re
import shutil
import subprocess
import tempfile
from pathlib import Path
from zipfile import ZIP_DEFLATED, ZipFile

ROOT = Path(__file__).resolve().parents[1]

# 审稿原图只维护一份。事件与附魔使用游戏按模型名查找的路径，遗物和功效走模组目录。
EVENT_ART = {
    "总得有人拍照": "images/events/gf_group_photo.png",
    "最后一口": "images/events/gf_last_sip.png",
    "失物招领": "images/events/gf_lost_property.png",
    "没入镜的人": "GoodFriend/relics/GF_PHOTOGRAPHER.png",
    "空锅": "GoodFriend/relics/GF_EMPTY_POT.png",
    "凑单小票": "GoodFriend/relics/GF_RECEIPT.png",
    "瓶盖收藏家": "GoodFriend/relics/GF_CAP_COLLECTOR.png",
    "半截粉笔": "GoodFriend/relics/GF_CHALK.png",
    "识破_64": "images/enchantments/gf_insight.png",
    "弱点锁定_96": "GoodFriend/icons/GF_WEAK_SPOT.png",
}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--dotnet", default="dotnet")
    parser.add_argument("--godot", default="godot")
    parser.add_argument("--game-data", type=Path, help="Directory containing sts2.dll")
    parser.add_argument("--no-restore", action="store_true")
    parser.add_argument("--output", type=Path, default=ROOT / "dist")
    parser.add_argument("--version", help="Override the version for the manifest, DLL and ZIP")
    args = parser.parse_args()

    manifest = json.loads((ROOT / "GoodFriend.json").read_text(encoding="utf-8"))
    version = manifest["version"] if args.version is None else args.version
    if not re.fullmatch(r"(?:0|[1-9][0-9]*)(?:\.(?:0|[1-9][0-9]*)){2}(?:-ci\.[1-9][0-9]*)?", version):
        parser.error("expected a version such as 0.1.9 or 0.1.9-ci.4")
    manifest["version"] = version

    build = [args.dotnet, "build", str(ROOT / "GoodFriend.csproj"), "-c", "Release", "--nologo", f"-p:Version={version}"]
    if args.no_restore:
        build.append("--no-restore")
    if args.game_data:
        build.append(f"-p:Sts2DataDir={args.game_data.resolve()}")
    subprocess.run(build, check=True)
    args.output.mkdir(parents=True, exist_ok=True)
    archive = args.output / f"GoodFriend-{version}.zip"

    with tempfile.TemporaryDirectory() as tmp:
        staging = Path(tmp) / "assets"
        checker = Path(tmp) / "empty"
        staging.mkdir()
        checker.mkdir()
        for project in (staging, checker):
            shutil.copyfile(ROOT / "project.godot", project / "project.godot")
        # 着色器和纸面脚本按资源路径加载，不把编辑器生成的 UID 旁文件写入资源清单。
        shutil.copytree(ROOT / "GoodFriend", staging / "GoodFriend", ignore=shutil.ignore_patterns("*.import", "*.uid"))
        for name, relative_path in EVENT_ART.items():
            destination = staging / relative_path
            destination.parent.mkdir(parents=True, exist_ok=True)
            shutil.copyfile(ROOT / "docs" / "事件与遗物审稿" / f"{name}.png", destination)
        resources = sorted("res://" + p.relative_to(staging).as_posix()
                           for folder in ("GoodFriend", "images")
                           for p in (staging / folder).rglob("*") if p.is_file())
        resource_list = Path(tmp) / "resources.txt"
        # Godot 按换行符分割清单，Windows 自动添加的回车会被当作文件名的一部分。
        resource_list.write_text("\n".join(resources), encoding="utf-8", newline="\n")
        pck = Path(tmp) / "GoodFriend.pck"
        for project, command in [
            (staging, ["--editor", "--import"]),
            (staging, ["--script", str(ROOT / "tools/pack.gd"), "--", str(pck), str(resource_list)]),
            (checker, ["--script", str(ROOT / "tools/check_pack.gd"), "--", str(pck), str(resource_list)]),
        ]:
            subprocess.run([args.godot, "--headless", "--path", str(project), *command], check=True)
        temporary_zip = archive.with_suffix(".zip.tmp")
        with ZipFile(temporary_zip, "w", compression=ZIP_DEFLATED) as out:
            out.writestr("GoodFriend/GoodFriend.json", json.dumps(manifest, ensure_ascii=False, indent=2) + "\n")
            for path in (ROOT / "bin/Release/net9.0/GoodFriend.dll", pck):
                out.write(path, f"GoodFriend/{path.name}")
        temporary_zip.replace(archive)
    print(archive)


if __name__ == "__main__":
    main()
