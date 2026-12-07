"""Values across the border, without .NET."""
import pytest

from openhdt._values import from_hex, to_bytes, to_hex


def test_an_int_goes_as_hex_digits():
    assert to_hex(0xBEEF) == "BEEF"
    assert to_hex(0) == "0"
    assert to_hex(1 << 127) == "8" + "0" * 31


def test_hex_of_the_facade_is_an_int_of_any_width():
    assert from_hex("0000BEEF") == 0xBEEF
    assert from_hex("00000000000000000000000000000001") == 1
    assert from_hex("") == 0


@pytest.mark.parametrize("value", [-1, 1.5, "12", True])
def test_only_non_negative_ints_are_values(value):
    with pytest.raises((TypeError, ValueError)):
        to_hex(value)


def test_memory_takes_bytes_or_a_list_of_ints():
    assert to_bytes([0x90, 0xCC]) == b"\x90\xcc"
    assert to_bytes(bytearray(b"OK")) == b"OK"
    with pytest.raises(ValueError):
        to_bytes([256])
