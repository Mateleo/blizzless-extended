"""Snapshot a running Diablo III client under Wine/Proton on Linux (the snapshot.py equivalent).

Reads the executable's .data and .rdata from /proc/<pid>/mem (needs ptrace access: same user,
kernel.yama.ptrace_scope 0) and writes them with snapshot.json, so dumptypes.py, compare_sizes.py
and dump_field_type.py work on it. Attribute encoders are not saved.
Usage: python3 -I snapshot_linux.py <pid> <Diablo III64.exe> <snapshot-dir>
"""
import json
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from pe import PE


def main():
    pid, exe, out = int(sys.argv[1]), sys.argv[2], sys.argv[3]
    os.makedirs(out, exist_ok=True)
    pe = PE(exe)
    base = None
    with open(f"/proc/{pid}/maps") as maps:
        for line in maps:
            fields = line.split()
            if line.rstrip().endswith("Diablo III64.exe") and fields[2] == "00000000":
                base = int(fields[0].split("-")[0], 16)
                break
    if base is None:
        sys.exit(f"Diablo III64.exe is not mapped in process {pid}")
    info = {"runtime_base": base, "image_base": pe.image_base, "sections": {}}
    with open(f"/proc/{pid}/mem", "rb", 0) as mem:
        for name, rva, vsize, rawptr, rawsize in pe.sections:
            if name in (".data", ".rdata"):
                mem.seek(base + rva)
                data = mem.read(vsize)
                with open(os.path.join(out, name.strip(".") + ".bin"), "wb") as f:
                    f.write(data)
                info["sections"][name] = {"rva": rva, "size": len(data)}
    with open(os.path.join(out, "snapshot.json"), "w") as f:
        json.dump(info, f, indent=1)
    print(json.dumps(info))


if __name__ == "__main__":
    main()
