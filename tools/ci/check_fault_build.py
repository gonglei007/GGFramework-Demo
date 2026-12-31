"""Verify the Mono Windows builds made by the two ShowcaseTools menus."""
import argparse
from pathlib import Path

# IL metadata names and #US string literals. Require a development positive control
# from the same tree, so a renamed marker or the wrong assembly can't pass silently.
METHODS = ("RuntimeFault", "InjectAsync", "ProbeLocalAsync", "VerifyOnlineFaultsAsync",
           "DrawFaults", "DrawRecoveryFaults", "DrawReconnectInterruptions", "DrawStartupTools")
LABELS = ("故障注入  /  仅开发版    ·    ", "任务超时", "资源缺失", "断开连接", "Token 过期", "资料 503",
          "Fail lobby initialization", "Fail home once", "Interrupt v2 at 50%",
          "模拟后台断线", "模拟在线断线", "模拟服务端断线", "过期后恢复", "模拟切场失败",
          "模拟过期并刷新", "模拟过期且刷新被拒", "加载缺失资源", "模拟首图缺失",
          "演练 3 秒超时", "服务不可用 503", "注入一次登录失败", "双断线 + 并发 401 + 503",
          "--showcase-smoke", "--showcase-startup", "--showcase-skyport", "--boot-regression")


def check(development, release):
    for name, data in (("development", development), ("release", release)):
        if b"RuntimePanel\0" not in data or "运行诊断".encode("utf-16le") not in data:
            raise ValueError(f"{name}: missing read-only panel")
    for label in METHODS + LABELS:
        if label in METHODS:
            marker = b"\0" + label.encode("ascii") + b"\0"
        else:
            # CLI #US entries start with the byte length including a trailing flag.
            # Distinguish exact button labels from longer read-only explanatory text.
            raw = label.encode("utf-16le")
            if len(raw) + 1 >= 128:
                raise ValueError("expected short user string")
            marker = bytes([len(raw) + 1]) + raw
        if marker not in development:
            raise ValueError(f"missing development marker: {label}")
        if marker in release:
            raise ValueError(f"development marker found in release: {label}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("development", type=Path)
    parser.add_argument("release", type=Path)
    args = parser.parse_args()
    check(args.development.read_bytes(), args.release.read_bytes())
    print(f"PASS: read-only panel in both builds, {len(METHODS) + len(LABELS)} development-only markers")
