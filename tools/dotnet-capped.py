"""Run a local Linux/WSL dotnet command only with sufficient build headroom."""

import os
import sys


MIN_KB = 2_621_440


def main(args):
    if not args:
        sys.exit("Usage: python3 tools/dotnet-capped.py COMMAND [ARGS...]")

    # Keep application arguments after -- intact.
    if args[0] == "build":
        end = args.index("--") if "--" in args else len(args)
        options = args[1:end]
        if "--disable-build-servers" not in options:
            options.append("--disable-build-servers")
        limits = [arg for arg in options if arg.startswith(("-", "/"))
                  and arg.lower().lstrip("-/").split(":")[0] in ("m", "maxcpucount")]
        if any(arg.partition(":")[2] not in ("1", "2") for arg in limits):
            sys.exit("Use -m:1 or -m:2 for local builds.")
        if not limits:
            options.append("-m:2")
        args[1:end] = options

    os.environ.update(DOTNET_GCHeapHardLimit="0x60000000", DOTNET_gcServer="0")
    try:
        with open("/proc/meminfo") as info:
            _, value, unit = next(line for line in info if line.startswith("MemAvailable:")).split()
        if unit != "kB" or not value.isdecimal():
            raise ValueError
    except (OSError, StopIteration, ValueError):
        sys.exit("Cannot verify MemAvailable in /proc/meminfo; dotnet not started.")

    print(f"MemAvailable: {value} kB (minimum {MIN_KB} kB)", file=sys.stderr, flush=True)
    if int(value) < MIN_KB:
        sys.exit("Memory low; wait for other builds or close unused applications, then retry.")
    os.execvp("dotnet", ["dotnet", *args])


if __name__ == "__main__":
    main(sys.argv[1:])
