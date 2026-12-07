# Wiring: debug header pinout and signal levels

This document tells how to connect the FT232H adapter to the HDT debug header of a K7 or K8 board: which pin is
which signal and at what voltage the CPU side runs.

Marks: **[H]** checked on a board, **[S]** not checked on a board. A fact without a mark is [H].

## Signal levels

The JTAG and HDT lines of the CPU are not 3.3 V lines. The FT232H drives 3.3 V, so every line goes through a level
shifter. A direct 3.3 V connection overdrives the CPU pins.

| | K7 (Socket A) | K8 (Socket 754/939) |
|---|---|---|
| CPU side of the lines | VCC_CORE: 1.35-1.75 V by model and VID | +2.5 V (the board pulls the lines up to +2.5 V) |
| Supply for the CPU side of the shifters | header pin 1 (VCC_CORE) | header pins 21, 23 (+2.5 V) |
| Input low (VIL) | -0.3 V to 0.35 V | |
| Input high (VIH) | VCC_CORE / 2 + 0.2 V to VCC_CORE + 0.3 V | |
| Absolute maximum on a signal pin | VCC_CORE max + 0.5 V | |

The K7 figures are from the "General AC and DC Characteristics" table of the Athlon XP datasheet. On K7 the 0.35 V
VIL leaves little room: a shifter whose output low rises above about 0.3 V under the board pull-ups is not
reliable.

Rules for the shifters:

- Every line has one direction, so plain one-way translators fit; no bidirectional auto-sensing parts are needed.
- The CPU side of the shifters is powered from the board header, not from the adapter. Without the target powered
  no signal reaches the header.
- The board already pulls TCK, TMS, TDI, TRST# and DBREQ# up to the CPU-side voltage. TDO and DBRDY need a pull-up
  on the adapter side if the board has none (the reference adapter uses 680 Ohm to the CPU-side voltage on both).
- The shifter outputs are enabled only while OpenHDT holds the adapter (output enable on ACBUS1). Closed, the
  adapter does not drive the header.

## FT232H pins

| FT232H pin | Line | Direction | Active level |
|---|---|---|---|
| ADBUS0 | TCK | out | |
| ADBUS1 | TDI | out | |
| ADBUS2 | TDO | in | |
| ADBUS3 | TMS | out | |
| ADBUS4 | TRST# | out | low |
| ADBUS5 | DBREQ# | out | low |
| ADBUS6 | DBRDY | in | high |
| ACBUS0 | SYS_RST# (board reset) | out | high on the FT232H pin, through a transistor that pulls the board RESET low |
| ACBUS1 | output enable of the shifters | out | high |

ADBUS0-3 are fixed by the FT232H MPSSE engine. The other lines and their polarity are set in `openhdt.json`
(`Adapter.Lines`, `Adapter.OutputEnable`), so another wiring needs no code change.

The board is reset through SYS_RST#: the RESET pin of the front panel header, pulled to ground by an N-channel
transistor (open drain, the board has its own pull-up). The CPU_RST# pin of the K7 header is not used: a reset on
it hangs the CPU until the board is reset.

## K7 header (Socket A)

16 pins, 2 x 8, 2.54 mm pitch. Pin numbers as on the board.

| Pin | Signal | Pin | Signal |
|---|---|---|---|
| 1 | VCC_CORE | 2 | TCK |
| 3 | NC | 4 | TMS |
| 5 | NC | 6 | NC |
| 7 | NC | 8 | TDI |
| 9 | NC | 10 | TRST# |
| 11 | GND | 12 | TDO |
| 13 | DBREQ# | 14 | DBRDY |
| 15 | CPU_RST# | 16 | PLLTEST# |

- Pin 1 supplies the CPU side of the shifters; draw no other load from it.
- Pin 15 (CPU_RST#) is left unconnected, see above.
- Pin 16 (PLLTEST#) must stay high: a low level puts the CPU PLL into test mode. Leave it unconnected.

## K8 header (Socket 939)

26 positions, 2 x 13, pin 25 absent (key). Taken from the board view of an nForce4 Socket 939 board (ASUS A8N-SLI
SE); other K8 boards may differ [S].

| Pin | Signal | Pin | Signal |
|---|---|---|---|
| 1 | GND | 2 | GND |
| 3 | NC | 4 | GND |
| 5 | NC | 6 | GND |
| 7 | DBREQ# | 8 | GND |
| 9 | DBRDY | 10 | GND |
| 11 | TCK | 12 | GND |
| 13 | TMS | 14 | GND |
| 15 | TDI | 16 | GND |
| 17 | TRST# | 18 | GND |
| 19 | TDO | 20 | GND |
| 21 | +2.5 V | 22 | GND |
| 23 | +2.5 V | 24 | NC |
| 25 | (absent) | 26 | GND |

- Every signal has a ground next to it (even pins).
- On that board TCK, TMS, TDI, TRST#, DBREQ# and DBRDY are pulled up to +2.5 V by a resistor array, TDO by a
  separate resistor to the +2.5 V standby rail.
