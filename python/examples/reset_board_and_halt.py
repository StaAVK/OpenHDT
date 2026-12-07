"""A reset of the whole board by SYS_RST#; the CPU stays halted at the reset vector F000:FFF0.

DBREQ# is held over SYS_RST#, so the CPU comes out of the reset halted before the first instruction of the BIOS.
The breakpoints are forgotten by the reset. To let the BIOS boot, resume the CPU afterwards (MCP resume, GDB
continue or hdt.resume()).

    $env:PYTHONPATH='python'; python python/examples/reset_board_and_halt.py

If the MCP server holds the adapter, call release_adapter first.
"""
import openhdt


def main():
    with openhdt.open() as hdt:
        hdt.reset_board()
        stop = hdt.halt()
        print(f"board reset, CPU halted at {stop.at}")


if __name__ == "__main__":
    main()
