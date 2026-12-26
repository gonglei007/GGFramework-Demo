"""Verify the Windows adapter in a bounded child process (including non-terminating Lua)."""
import ctypes as c
from pathlib import Path
import subprocess
import sys


def check():
    dll = c.CDLL(str(Path(__file__).resolve().parents[2] / "unity_project/Assets/Plugins/x86_64/ggreward.dll"))
    dll.gg_reward_open.restype = c.c_void_p
    dll.gg_reward_close.argtypes = [c.c_void_p]
    dll.gg_reward_close.restype = None
    run = dll.gg_reward_run
    run.argtypes = [c.c_void_p, c.c_char_p, c.c_int, c.c_char_p, c.c_char_p, c.c_double,
                    c.POINTER(c.c_double), c.c_int, c.c_int, c.c_int]
    for script, expected, count, duration in [
        (b"return n*2", 0, 1000000, 250),
        (b"while true do end", 2, 1000000, 250),
        (b"while true do end", 3, 2000000000, 5),
        (b"local t={} for i=1,600000 do t[i]=i end", 4, 10000000, 2000),
        (b"return nil", 6, 1000000, 250),
        (b"return '3'", 6, 1000000, 250),
    ]:
        state = dll.gg_reward_open()
        assert state
        try:
            src = b"Reward_HF={Grant=function(n) " + script + b" end}"
            args = (state, None, 0, b"Reward_HF", b"Grant", 7.0)
            budget = (1000000, 250, 4 << 20)
            assert run(state, src, len(src), None, None, 0, None, *budget) == 0
            assert run(*args, None, *budget) == 0
            value = c.c_double()
            code = run(*args, c.byref(value), count, duration, 4 << 20)
            print("expected", expected, "actual", code, value.value, flush=True)
            assert code == expected and (code or value.value == 14)
        finally:
            dll.gg_reward_close(state)
    state = dll.gg_reward_open()
    try:
        src = b"while true do end"
        assert run(state, src, len(src), None, None, 0, None, 1000000, 250, 4 << 20) == 2
    finally:
        dll.gg_reward_close(state)


if __name__ == "__main__":
    if "--child" in sys.argv:
        check()
    else:
        subprocess.run([sys.executable, "-B", __file__, "--child"], check=True, timeout=12)
