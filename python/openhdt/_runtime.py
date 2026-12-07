"""Starts .NET in this process once and loads the facade (pythonnet 3.2.1, .NET 10)."""
import os
import sys

_REPO_BIN = os.path.normpath(os.path.join(os.path.dirname(__file__), "..", "..", "src", "OpenHdt.Python", "bin", "Release", "net10.0"))

_loaded = None


def bin_dir() -> str:
    """OPENHDT_BIN, or the Release output of src/OpenHdt.Python in this repository."""
    return os.environ.get("OPENHDT_BIN") or _REPO_BIN


def load() -> str:
    """Loads the runtime and the assemblies; returns the folder they came from."""
    global _loaded
    if _loaded is not None:
        return _loaded

    folder = bin_dir()
    config = os.path.join(folder, "OpenHdt.Python.runtimeconfig.json")
    if not os.path.isfile(config):
        raise FileNotFoundError(f"{config} is missing: build src/OpenHdt.Python -c Release or set OPENHDT_BIN")

    # the runtime starts without deps.json: the native SQLite is found only through PATH, set before the load;
    # os.add_dll_directory does not help (2026-11-18)
    native = os.path.join(folder, "runtimes", "win-x64", "native")
    os.environ["PATH"] = native + os.pathsep + os.environ.get("PATH", "")

    from pythonnet import load as start

    start("coreclr", runtime_config=config)

    import clr

    sys.path.append(folder)
    clr.AddReference(os.path.join(folder, "OpenHdt.Python.dll"))
    _loaded = folder

    return folder
