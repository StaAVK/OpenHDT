"""OpenHDT for Python scripts.

    import openhdt

    with openhdt.open() as hdt:          # the database of the build; the adapter is taken by the first call
        hdt.halt()
        ip = hdt.read_gpr("rIP")
        hdt.release()                    # for the MCP server; the next call takes it again
"""
from ._runtime import load
from .session import Address, Breakpoint, CacheArray, Field, Hdt, Stop

__all__ = ["open", "load", "Hdt", "Address", "Stop", "Field", "Breakpoint", "CacheArray"]


def open(database: str = None) -> Hdt:
    """The CPU of the bench (K7 or K8, by its IDCODE) with the register database: the given path, otherwise
    OPENHDT_DB, otherwise the one the build puts next to the assemblies; the adapter of openhdt.json. Nothing is
    opened until the first call."""
    load()
    from OpenHdt.Python import ScriptSession

    return Hdt(ScriptSession.Open(database) if database else ScriptSession.Open())
