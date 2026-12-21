#!/usr/bin/env python3
"""glyph.svg から、各アプリのアイコンを作る。

macOS で実行する。rsvg-convert（Homebrew の librsvg）と iconutil が要る。
作ったものはリポにコミットする。アプリのビルドでは作らない。
"""

import pathlib
import re
import struct
import subprocess
import tempfile
import zlib

ROOT = pathlib.Path(__file__).resolve().parents[2]
GLYPH = pathlib.Path(__file__).with_name("glyph.svg")

MACOS = ROOT / "apps/macos/Sode/Resources"
WINDOWS_ICO = ROOT / "apps/windows/Sode/sode.ico"

# 藍。上が明るい。
GRADIENT = """<linearGradient id="indigo" x1="0" y1="0" x2="0" y2="1">
  <stop offset="0" stop-color="#3a63c9"/>
  <stop offset="1" stop-color="#1b2f6b"/>
</linearGradient>"""

WINDOWS_SIZES = (16, 20, 24, 32, 40, 48, 64, 128, 256)

# これより大きいものは PNG のまま入れる。小さいものは、古い読み手でも読める DIB にする。
WINDOWS_DIB_MAX = 64


def glyph_body():
    svg = GLYPH.read_text()
    return re.search(r"<svg[^>]*>(.*)</svg>", svg, re.S).group(1)


def white_glyph(x, y, size):
    return f'<g color="#fff" transform="translate({x} {y}) scale({size / 24})">{glyph_body()}</g>'


def macos_app_svg():
    # 1024 の枠に、macOS のアプリのアイコンの決まりの大きさ（824、角の半径 185）で背景を置く。
    glyph = 456
    return f"""<svg xmlns="http://www.w3.org/2000/svg" width="1024" height="1024" viewBox="0 0 1024 1024">
<defs>{GRADIENT}</defs>
<rect x="100" y="100" width="824" height="824" rx="185" fill="url(#indigo)"/>
{white_glyph(512 - glyph / 2, 512 - glyph / 2, glyph)}
</svg>"""


def windows_svg():
    # 通知領域の 16px でも形が読めるよう、余白を小さくする。
    return f"""<svg xmlns="http://www.w3.org/2000/svg" width="32" height="32" viewBox="0 0 32 32">
<defs>{GRADIENT}</defs>
<rect x="0.5" y="0.5" width="31" height="31" rx="7" fill="url(#indigo)"/>
{white_glyph(4, 4, 24)}
</svg>"""


def render(svg_path, png_path, size):
    subprocess.run(
        ["rsvg-convert", "-w", str(size), "-h", str(size), "-o", str(png_path), str(svg_path)],
        check=True,
    )


def make_icns(work):
    svg = work / "macos.svg"
    svg.write_text(macos_app_svg())
    iconset = work / "AppIcon.iconset"
    iconset.mkdir()
    for size in (16, 32, 128, 256, 512):
        render(svg, iconset / f"icon_{size}x{size}.png", size)
        render(svg, iconset / f"icon_{size}x{size}@2x.png", size * 2)
    subprocess.run(
        ["iconutil", "-c", "icns", "-o", str(MACOS / "AppIcon.icns"), str(iconset)], check=True
    )


def make_status_icon():
    # メニューバーの項目の大きさ（18pt）。色は OS が付ける（template 画像）。
    render(GLYPH, MACOS / "StatusIcon.png", 18)
    render(GLYPH, MACOS / "StatusIcon@2x.png", 36)


def read_rgba(png):
    """rsvg-convert が書く PNG（8 ビットの RGBA、インターレース無し）を読む。"""
    data = png.read_bytes()
    pos = 8
    idat = b""
    while pos < len(data):
        length, kind = struct.unpack(">I4s", data[pos : pos + 8])
        body = data[pos + 8 : pos + 8 + length]
        if kind == b"IHDR":
            width, height, depth, color, _, _, interlace = struct.unpack(">IIBBBBB", body)
            assert (depth, color, interlace) == (8, 6, 0), png
        elif kind == b"IDAT":
            idat += body
        pos += 12 + length

    raw = zlib.decompress(idat)
    stride = width * 4
    rows = []
    previous = bytearray(stride)
    for y in range(height):
        start = y * (stride + 1)
        kind = raw[start]
        line = bytearray(raw[start + 1 : start + 1 + stride])
        for i in range(stride):
            left = line[i - 4] if i >= 4 else 0
            up = previous[i]
            upper_left = previous[i - 4] if i >= 4 else 0
            if kind == 1:
                line[i] = (line[i] + left) & 0xFF
            elif kind == 2:
                line[i] = (line[i] + up) & 0xFF
            elif kind == 3:
                line[i] = (line[i] + (left + up) // 2) & 0xFF
            elif kind == 4:
                p = left + up - upper_left
                pa, pb, pc = abs(p - left), abs(p - up), abs(p - upper_left)
                predictor = left if pa <= pb and pa <= pc else up if pb <= pc else upper_left
                line[i] = (line[i] + predictor) & 0xFF
        rows.append(bytes(line))
        previous = line
    return width, height, rows


def dib(png):
    width, height, rows = read_rgba(png)
    header = struct.pack("<IiiHHIIiiII", 40, width, height * 2, 1, 32, 0, 0, 0, 0, 0, 0)
    pixels = b""
    for row in reversed(rows):
        for i in range(0, len(row), 4):
            r, g, b, a = row[i : i + 4]
            pixels += bytes((b, g, r, a))
    # 不透明度は画素が持つので、マスクは全部 0。行は 4 バイトにそろえる。
    mask = bytes(((width + 31) // 32) * 4 * height)
    return header + pixels + mask


def make_ico(work):
    svg = work / "windows.svg"
    svg.write_text(windows_svg())
    images = []
    for size in WINDOWS_SIZES:
        png = work / f"windows-{size}.png"
        render(svg, png, size)
        images.append((size, png.read_bytes() if size > WINDOWS_DIB_MAX else dib(png)))

    out = struct.pack("<HHH", 0, 1, len(images))
    offset = 6 + 16 * len(images)
    for size, image in images:
        edge = 0 if size >= 256 else size
        out += struct.pack("<BBBBHHII", edge, edge, 0, 0, 1, 32, len(image), offset)
        offset += len(image)
    for _, image in images:
        out += image
    WINDOWS_ICO.write_bytes(out)


def main():
    MACOS.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory() as work:
        work = pathlib.Path(work)
        make_icns(work)
        make_status_icon()
        make_ico(work)


if __name__ == "__main__":
    main()
