#!/usr/bin/env python3
"""
Phase 3D-2 임시 합성음 생성기(docs/PHASE3D_TECH.md 6.3절).
표준 라이브러리(wave, math, struct, random)만 사용해 44.1kHz 16-bit mono WAV를 game/audio/에 생성한다.
최종 음원으로 교체할 때는 같은 파일명으로 덮어쓰면 된다.
"""

from __future__ import annotations

import math
import random
import struct
import wave
from pathlib import Path

SAMPLE_RATE = 44100
OUT_DIR = Path(__file__).resolve().parent.parent / "game" / "audio"


def write_wav(path: Path, samples: list[float]) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    with wave.open(str(path), "wb") as wf:
        wf.setnchannels(1)
        wf.setsampwidth(2)
        wf.setframerate(SAMPLE_RATE)
        frames = bytearray()
        for s in samples:
            clamped = max(-1.0, min(1.0, s))
            frames.extend(struct.pack("<h", int(clamped * 32767)))
        wf.writeframes(frames)


def env_ar(t: float, attack: float, duration: float, release: float) -> float:
    if t < attack and attack > 0:
        return t / attack
    rem = duration - t
    if rem < release and release > 0:
        return max(0.0, rem / release)
    return 1.0


def gen_asmr_rail_loop() -> list[float]:
    """4.0초 심리스 루프: 저주파 레일 리듬(타-닥 타-닥) + 부드러운 증기/바람 노이즈."""
    dur = 4.0
    n = int(SAMPLE_RATE * dur)
    rng = random.Random(42)
    lp = 0.0
    lp2 = 0.0
    raw: list[float] = []

    # 4초 동안 2사이클(2초당 1마디, 레일 이음매 리듬)
    beat_times = [0.0, 0.22, 1.0, 1.22, 2.0, 2.22, 3.0, 3.22]

    for i in range(n):
        t = i / SAMPLE_RATE
        # 부드러운 로우패스 필터링 노이즈(증기·주행 공기음)
        white = rng.uniform(-1.0, 1.0)
        lp = lp * 0.94 + white * 0.06
        lp2 = lp2 * 0.985 + lp * 0.015
        bed = lp2 * 0.42 + math.sin(2.0 * math.pi * 55.0 * t) * 0.06 + math.sin(2.0 * math.pi * 110.0 * t) * 0.03

        # 레일 이음매 칙-칙 타격(주기적 랩어라운드로 경계 심리스)
        clack = 0.0
        for bt in beat_times:
            dt = (t - bt) % dur
            if dt < 0.14:
                e = math.exp(-dt * 32.0) * (1.0 - math.exp(-dt * 400.0))
                clack += e * (
                    0.22 * math.sin(2.0 * math.pi * 135.0 * dt)
                    + 0.14 * math.sin(2.0 * math.pi * 290.0 * dt)
                    + 0.08 * lp
                )

        raw.append((bed + clack) * 0.55)

    # 끝 0.08초를 시작과 크로스페이드해 루프 경계 클릭음 제거
    xfade = int(SAMPLE_RATE * 0.08)
    for i in range(xfade):
        alpha = i / xfade
        raw[i] = raw[i] * alpha + raw[n - xfade + i] * (1.0 - alpha)
    return raw


def gen_sfx_station_bell() -> list[float]:
    """1.4초 맑은 황동 역 종소리."""
    dur = 1.4
    n = int(SAMPLE_RATE * dur)
    partials = [(880.0, 0.50, 2.6), (1760.0, 0.28, 3.8), (2637.0, 0.14, 5.2), (3520.0, 0.08, 7.0)]
    out: list[float] = []
    for i in range(n):
        t = i / SAMPLE_RATE
        atk = min(1.0, t / 0.004)
        v = sum(amp * math.exp(-t * dec) * math.sin(2.0 * math.pi * freq * t) for freq, amp, dec in partials)
        out.append(v * atk * 0.55)
    return out


def gen_sfx_depart_whistle() -> list[float]:
    """1.2초 따뜻한 증기 기적 2화음(F4 + A4 + C5 배음)."""
    dur = 1.2
    n = int(SAMPLE_RATE * dur)
    rng = random.Random(7)
    lp = 0.0
    out: list[float] = []
    for i in range(n):
        t = i / SAMPLE_RATE
        env = env_ar(t, 0.08, dur, 0.28)
        vib = 1.0 + 0.004 * math.sin(2.0 * math.pi * 5.2 * t)
        # 초반 피치 살짝 올라가는 증기압 느낌
        glide = 0.97 + 0.03 * min(1.0, t / 0.12)
        f1 = 349.23 * glide * vib
        f2 = 440.00 * glide * vib
        f3 = 523.25 * glide * vib
        tone = (
            0.42 * math.sin(2.0 * math.pi * f1 * t)
            + 0.30 * math.sin(2.0 * math.pi * f2 * t)
            + 0.16 * math.sin(2.0 * math.pi * f3 * t)
            + 0.08 * math.sin(2.0 * math.pi * f1 * 2.0 * t)
        )
        lp = lp * 0.88 + rng.uniform(-1.0, 1.0) * 0.12
        out.append((tone + lp * 0.08) * env * 0.45)
    return out


def gen_sfx_fuel_stall() -> list[float]:
    """1.0초 하강하는 증기 감압·정지음."""
    dur = 1.0
    n = int(SAMPLE_RATE * dur)
    rng = random.Random(19)
    lp = 0.0
    phase = 0.0
    out: list[float] = []
    for i in range(n):
        t = i / SAMPLE_RATE
        freq = 220.0 * math.exp(-t * 1.4) + 55.0
        phase += 2.0 * math.pi * freq / SAMPLE_RATE
        env = env_ar(t, 0.02, dur, 0.35) * math.exp(-t * 1.2)
        lp = lp * 0.90 + rng.uniform(-1.0, 1.0) * 0.10
        out.append((0.55 * math.sin(phase) + 0.25 * math.sin(phase * 0.5) + 0.25 * lp) * env * 0.55)
    return out


def gen_sfx_alert() -> list[float]:
    """0.55초 부드러운 2음 시계태엽 차임 알림."""
    dur = 0.55
    n = int(SAMPLE_RATE * dur)
    notes = [(659.25, 0.0, 0.32), (880.0, 0.14, 0.41)]  # E5 -> A5
    out: list[float] = []
    for i in range(n):
        t = i / SAMPLE_RATE
        v = 0.0
        for freq, start, length in notes:
            dt = t - start
            if 0.0 <= dt < length:
                e = min(1.0, dt / 0.008) * math.exp(-dt * 6.5)
                v += e * (0.75 * math.sin(2.0 * math.pi * freq * dt) + 0.25 * math.sin(2.0 * math.pi * freq * 2.0 * dt))
        out.append(v * 0.45)
    return out


def gen_sfx_unlock() -> list[float]:
    """1.8초 따뜻한 아르페지오 화음(C5-E5-G5-C6) 감정 해금음."""
    dur = 1.8
    n = int(SAMPLE_RATE * dur)
    notes = [
        (523.25, 0.00, 1.80),
        (659.25, 0.12, 1.68),
        (783.99, 0.24, 1.56),
        (1046.50, 0.38, 1.42),
    ]
    out: list[float] = []
    for i in range(n):
        t = i / SAMPLE_RATE
        v = 0.0
        for freq, start, length in notes:
            dt = t - start
            if 0.0 <= dt < length:
                e = min(1.0, dt / 0.015) * math.exp(-dt * 2.2)
                v += e * (0.7 * math.sin(2.0 * math.pi * freq * dt) + 0.22 * math.sin(2.0 * math.pi * freq * 2.0 * dt))
        out.append(v * 0.30)
    return out


def gen_sfx_ui_click() -> list[float]:
    """0.06초 정갈한 태엽 틱 클릭음."""
    dur = 0.06
    n = int(SAMPLE_RATE * dur)
    out: list[float] = []
    for i in range(n):
        t = i / SAMPLE_RATE
        e = min(1.0, t / 0.002) * math.exp(-t * 70.0)
        v = 0.65 * math.sin(2.0 * math.pi * 1250.0 * t) + 0.35 * math.sin(2.0 * math.pi * 2400.0 * t)
        out.append(v * e * 0.40)
    return out


def main() -> None:
    generators = {
        "asmr_rail_loop.wav": gen_asmr_rail_loop,
        "sfx_station_bell.wav": gen_sfx_station_bell,
        "sfx_depart_whistle.wav": gen_sfx_depart_whistle,
        "sfx_fuel_stall.wav": gen_sfx_fuel_stall,
        "sfx_alert.wav": gen_sfx_alert,
        "sfx_unlock.wav": gen_sfx_unlock,
        "sfx_ui_click.wav": gen_sfx_ui_click,
    }
    for filename, fn in generators.items():
        path = OUT_DIR / filename
        samples = fn()
        write_wav(path, samples)
        print(f"generated {path.relative_to(OUT_DIR.parent.parent)} ({len(samples) / SAMPLE_RATE:.2f}s)")


if __name__ == "__main__":
    main()
