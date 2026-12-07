"""Big multicoloured letters XYZ in pseudo-graphics over the whole VGA text screen of the board.

Writes the text buffer (B8000, 80x25, a character byte and an attribute byte per cell) over the I/O side while the
CPU is halted, then lets the CPU go on if it was running. The screen as it was is saved to a file first;
--restore puts it back.

    $env:PYTHONPATH='python'; python python/examples/vga_xyz.py            # draw
    $env:PYTHONPATH='python'; python python/examples/vga_xyz.py --restore  # put the old screen back

If the MCP server holds the adapter, call release_adapter first.
"""
import argparse
import pathlib
import tempfile

import openhdt

VGA = 0xB8000
COLS, ROWS = 80, 25
SIZE = COLS * ROWS * 2
# outside the repository: the saved screen is of one board and one moment
BACKUP = pathlib.Path(tempfile.gettempdir()) / "openhdt_vga_backup.bin"

BLOCK = 0xDB    # full block
SHADE = 0xB1    # medium shade, for the edges of the strokes
DOTS = 0xFA     # middle dot, for the background

# bright colours of the VGA palette: blue, green, cyan, red, magenta, yellow, white
RAINBOW = [0x9, 0xA, 0xB, 0xC, 0xD, 0xE, 0xF]


def letter_x(u, v):
    return min(abs(u - v), abs(u - (1 - v)))


def letter_y(u, v):
    if v < 0.5:
        return min(abs(u - v), abs(u - (1 - v)))

    return abs(u - 0.5)


def letter_z(u, v):
    return min(v, 1 - v, abs(u - (1 - v)))


LETTERS = [letter_x, letter_y, letter_z]


def draw() -> bytes:
    """The screen: three letters side by side, colour by diagonal stripes, dots in the background."""
    cells = bytearray(SIZE)
    width = COLS // len(LETTERS)          # 26 columns a letter
    margin_x, margin_y = 2, 1
    for row in range(ROWS):
        for col in range(COLS):
            char, attr = DOTS, 0x08       # dark grey dot on black
            n = min(col // width, len(LETTERS) - 1)
            left = n * width + margin_x
            u = (col - left) / (width - 2 * margin_x - 1)
            v = (row - margin_y) / (ROWS - 2 * margin_y - 1)
            if 0 <= u <= 1 and 0 <= v <= 1:
                distance = LETTERS[n](u, v)
                if distance < 0.09:
                    char = BLOCK
                elif distance < 0.13:
                    char = SHADE

                if char != DOTS:
                    attr = RAINBOW[(row + col // 2 + 2 * n) % len(RAINBOW)]

            offset = 2 * (row * COLS + col)
            cells[offset] = char
            cells[offset + 1] = attr

    return bytes(cells)


def main():
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--restore", action="store_true", help="put back the screen saved before drawing")
    args = parser.parse_args()

    with openhdt.open() as hdt:
        stop = hdt.halt()
        try:
            if args.restore:
                hdt.write_memory(VGA, BACKUP.read_bytes(), physical=True, dest="io", cache="uc")
                print(f"screen restored from {BACKUP}")
            else:
                if not BACKUP.exists():
                    BACKUP.write_bytes(hdt.read_memory(VGA, SIZE, physical=True, dest="io", cache="uc"))
                    print(f"old screen saved to {BACKUP}")

                screen = draw()
                hdt.write_memory(VGA, screen, physical=True, dest="io", cache="uc")
                same = hdt.read_memory(VGA, SIZE, physical=True, dest="io", cache="uc") == screen
                print("XYZ drawn" if same else "XYZ written, but the screen reads back differently")
        finally:
            if stop.was_running:
                hdt.resume()


if __name__ == "__main__":
    main()
