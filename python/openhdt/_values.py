"""Values across the border: the facade passes values wider than 64 bits as hex strings."""


def to_hex(value: int) -> str:
    """A non-negative int as hex digits for the facade; it pads them to the register and refuses lost ones."""
    if not isinstance(value, int) or isinstance(value, bool):
        raise TypeError(f"value: an int, not {type(value).__name__}")

    if value < 0:
        raise ValueError(f"value: {value} is negative")

    return format(value, "X")


def from_hex(text: str) -> int:
    """Hex digits of the facade (as many as the register has bits) as an int."""
    return int(text, 16) if text else 0


def to_bytes(data) -> bytes:
    """bytes, bytearray, memoryview or a list of ints 0..255 as bytes."""
    return bytes(data)
