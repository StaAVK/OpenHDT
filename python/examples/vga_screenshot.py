"""A screenshot of the VGA text screen of the board, saved as PNG.

Reads the geometry of the text mode from the VGA registers (CRTC: columns, rows, character height, start address,
cursor; graphics controller: text or graphics, B8000 or B0000), the text buffer over the I/O side, and the font of the
same height from the video BIOS (C0000), then draws the screen as a VGA does: characters 9 dots wide, the ninth
column of the line graphics C0-DF repeating the eighth, the 16 colours of the default palette, the cursor. The index
registers of VGA are put back as they were. The CPU is halted for the reads and let go on if it was running.

    $env:PYTHONPATH='python'; python python/examples/vga_screenshot.py                  # screenshot-<time>.png here
    $env:PYTHONPATH='python'; python python/examples/vga_screenshot.py out.png --scale 2

Graphics modes are not drawn. If the MCP server holds the adapter, call release_adapter first.
"""
import argparse
import datetime
import pathlib

from PIL import Image, ImageDraw, ImageFont

import openhdt

# the default 16 colours of the VGA text palette
PALETTE = [
    (0x00, 0x00, 0x00), (0x00, 0x00, 0xAA), (0x00, 0xAA, 0x00), (0x00, 0xAA, 0xAA),
    (0xAA, 0x00, 0x00), (0xAA, 0x00, 0xAA), (0xAA, 0x55, 0x00), (0xAA, 0xAA, 0xAA),
    (0x55, 0x55, 0x55), (0x55, 0x55, 0xFF), (0x55, 0xFF, 0x55), (0x55, 0xFF, 0xFF),
    (0xFF, 0x55, 0x55), (0xFF, 0x55, 0xFF), (0xFF, 0xFF, 0x55), (0xFF, 0xFF, 0xFF),
]

VIDEO_BIOS = 0xC0000
# the option ROM header gives the size in units of 512 bytes; the video BIOS ends below D0000
VIDEO_BIOS_MAX = 0x10000

CHAR_WIDTH = 9


class Vga:
    """Index registers of VGA, each put back as it was."""

    def __init__(self, hdt):
        self._hdt = hdt
        # Miscellaneous Output, bit 0: the CRTC at 3D4 (colour) or 3B4 (mono)
        self.crtc_port = 0x3D4 if hdt.read_io(0x3CC) & 1 else 0x3B4

    def indexed(self, port: int, index: int) -> int:
        saved = self._hdt.read_io(port)
        self._hdt.write_io(port, index)
        value = self._hdt.read_io(port + 1)
        self._hdt.write_io(port, saved)

        return value

    def crtc(self, index: int) -> int:
        return self.indexed(self.crtc_port, index)

    def graphics(self, index: int) -> int:
        return self.indexed(0x3CE, index)


def read_mode(vga: Vga) -> dict:
    misc = vga.graphics(6)
    if misc & 1:
        raise SystemExit("the VGA is in a graphics mode: only text modes are drawn")

    # memory map select, bits 3:2 of the graphics controller Miscellaneous register
    base = {0: 0xA0000, 1: 0xA0000, 2: 0xB0000, 3: 0xB8000}[(misc >> 2) & 3]

    max_scan = vga.crtc(0x09)
    height = (max_scan & 0x1F) + 1
    overflow = vga.crtc(0x07)
    lines = vga.crtc(0x12) | ((overflow >> 1) & 1) << 8 | ((overflow >> 6) & 1) << 9
    lines += 1
    if max_scan & 0x80:
        lines //= 2

    columns = vga.crtc(0x01) + 1
    rows = lines // height
    # the offset register counts the words of a row in pairs; below the visible width it is not a text layout
    stride = max(vga.crtc(0x13) * 4, columns * 2)
    start = (vga.crtc(0x0C) << 8 | vga.crtc(0x0D)) * 2
    cursor = (vga.crtc(0x0E) << 8 | vga.crtc(0x0F)) * 2
    cursor_start = vga.crtc(0x0A)
    cursor_end = vga.crtc(0x0B) & 0x1F

    return {
        "base": base, "columns": columns, "rows": rows, "height": height, "stride": stride, "start": start,
        "cursor": None if cursor_start & 0x20 else cursor,
        "cursor_lines": (cursor_start & 0x1F, cursor_end),
    }


def find_font(bios: bytes, height: int):
    """
    The 256 glyphs of the height from the video BIOS, or None. Found by what every VGA font has: characters 0 and 20
    blank, the full block DB all ones, the light shade B0 and A with dots; the glyphs themselves differ by card.
    """
    block = bytes([0xFF]) * height
    at = bios.find(block)
    while at >= 0:
        table = at - 0xDB * height
        if table >= 0 and table + 256 * height <= len(bios):
            glyph = lambda c: bios[table + c * height:table + (c + 1) * height]
            if (glyph(0) == bytes(height) and glyph(0x20) == bytes(height) and any(glyph(0xB0)) and any(glyph(0x41))
                    and glyph(0x41) != block):
                return [glyph(c) for c in range(256)]

        at = bios.find(block, at + 1)

    return None


def draw_glyph(pixels, x, y, glyph, char, fg, bg, height):
    for line in range(height):
        bits = glyph[line]
        for dot in range(CHAR_WIDTH):
            if dot < 8:
                on = bits >> (7 - dot) & 1
            else:
                # line graphics continue into the ninth column, as the VGA does
                on = bits & 1 if 0xC0 <= char <= 0xDF else 0

            pixels[x + dot, y + line] = fg if on else bg


def render(mode: dict, text: bytes, font) -> Image.Image:
    columns, rows, height = mode["columns"], mode["rows"], mode["height"]
    image = Image.new("RGB", (columns * CHAR_WIDTH, rows * height))
    pixels = image.load()
    fallback = None if font else ImageFont.load_default()
    canvas = None if font else ImageDraw.Draw(image)

    for row in range(rows):
        for col in range(columns):
            offset = row * mode["stride"] + col * 2
            char, attr = text[offset], text[offset + 1]
            # bit 7 of the attribute blinks by default: the background has three bits
            fg, bg = PALETTE[attr & 0x0F], PALETTE[(attr >> 4) & 0x07]
            x, y = col * CHAR_WIDTH, row * height
            if font:
                draw_glyph(pixels, x, y, font[char], char, fg, bg, height)
            else:
                canvas.rectangle([x, y, x + CHAR_WIDTH - 1, y + height - 1], fill=bg)
                canvas.text((x, y), bytes([char]).decode("cp437"), fill=fg, font=fallback)

    cursor = mode["cursor"]
    if cursor is not None and mode["start"] <= cursor < mode["start"] + rows * mode["stride"]:
        cell = (cursor - mode["start"]) // 2
        row, col = divmod(cell, mode["stride"] // 2)
        first, last = mode["cursor_lines"]
        if col < columns and first <= last < height:
            fg = PALETTE[text[cursor - mode["start"] + 1] & 0x0F]
            ImageDraw.Draw(image).rectangle(
                [col * CHAR_WIDTH, row * height + first, col * CHAR_WIDTH + 7, row * height + last], fill=fg)

    return image


def main():
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    stamp = datetime.datetime.now().strftime("%Y%m%d-%H%M%S")
    parser.add_argument("output", nargs="?", default=f"screenshot-{stamp}.png", help="PNG file to write")
    parser.add_argument("--scale", type=int, default=1, help="enlarge by a whole factor")
    args = parser.parse_args()

    with openhdt.open() as hdt:
        stop = hdt.halt()
        try:
            mode = read_mode(Vga(hdt))
            text_size = mode["rows"] * mode["stride"]
            # the text buffer is VGA memory, on the I/O side whatever the memory map says (in SMM it is SMRAM)
            text = hdt.read_memory(mode["base"] + mode["start"], text_size, physical=True, dest="io", cache="uc")
            # the video BIOS by the memory map: its shadow in DRAM, or the ROM early in POST
            header = hdt.read_memory(VIDEO_BIOS, 3, physical=True)
            rom_size = header[2] * 512 if header[:2] == b"\x55\xaa" and header[2] else VIDEO_BIOS_MAX
            bios = hdt.read_memory(VIDEO_BIOS, min(rom_size, VIDEO_BIOS_MAX), physical=True)
        finally:
            if stop.was_running:
                hdt.resume()

    font = find_font(bios, mode["height"])
    image = render(mode, text, font)
    if args.scale > 1:
        image = image.resize((image.width * args.scale, image.height * args.scale), Image.NEAREST)

    path = pathlib.Path(args.output)
    image.save(path)
    print(f"{mode['columns']}x{mode['rows']} text, font {'of the video BIOS' if font else 'of Pillow'} "
          f"8x{mode['height']}, saved to {path.resolve()} ({image.width}x{image.height})")


if __name__ == "__main__":
    main()
