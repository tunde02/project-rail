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


def gen_sfx_upgrade() -> list[float]:
    """0.48초 황동 렌치 체결 + 상승 2화음 차임."""
    dur = 0.48
    n = int(SAMPLE_RATE * dur)
    notes = [(587.33, 0.02, 0.28), (880.00, 0.11, 0.37), (1174.66, 0.18, 0.30)]  # D5-A5-D6
    out: list[float] = []
    for i in range(n):
        t = i / SAMPLE_RATE
        v = 0.0
        # 초반 금속 클릭
        if t < 0.04:
            v += math.exp(-t * 90.0) * 0.30 * math.sin(2.0 * math.pi * 920.0 * t)
        for freq, start, length in notes:
            dt = t - start
            if 0.0 <= dt < length:
                e = min(1.0, dt / 0.006) * math.exp(-dt * 7.5)
                v += e * (0.70 * math.sin(2.0 * math.pi * freq * dt) + 0.25 * math.sin(2.0 * math.pi * freq * 2.0 * dt))
        out.append(v * 0.38)
    return out


def gen_sfx_car_expand() -> list[float]:
    """0.72초 묵직한 철제 커플러 체결 + 짧은 증기 방출 + 황동 확인음."""
    dur = 0.72
    n = int(SAMPLE_RATE * dur)
    rng = random.Random(31)
    lp = 0.0
    out: list[float] = []
    for i in range(n):
        t = i / SAMPLE_RATE
        v = 0.0
        # 묵직한 철제 체결 타격
        if t < 0.18:
            e = min(1.0, t / 0.004) * math.exp(-t * 24.0)
            v += e * (0.55 * math.sin(2.0 * math.pi * 115.0 * t) + 0.35 * math.sin(2.0 * math.pi * 240.0 * t))
        # 짧은 증기 쉬익
        lp = lp * 0.86 + rng.uniform(-1.0, 1.0) * 0.14
        if 0.08 <= t < 0.45:
            dt = t - 0.08
            v += lp * min(1.0, dt / 0.03) * math.exp(-dt * 8.0) * 0.35
        # 마무리 황동 2음
        for freq, start in [(523.25, 0.22), (783.99, 0.32)]:
            dt = t - start
            if dt >= 0.0:
                e = min(1.0, dt / 0.008) * math.exp(-dt * 6.0)
                v += e * 0.45 * math.sin(2.0 * math.pi * freq * dt)
        out.append(v * 0.48)
    return out


def gen_sfx_coin() -> list[float]:
    """0.32초 맑은 황동 금화 2연속 짤랑임."""
    dur = 0.32
    n = int(SAMPLE_RATE * dur)
    hits = [(1975.53, 0.0, 0.20), (2637.02, 0.075, 0.24)]  # B6 -> E7
    out: list[float] = []
    for i in range(n):
        t = i / SAMPLE_RATE
        v = 0.0
        for freq, start, length in hits:
            dt = t - start
            if 0.0 <= dt < length:
                e = min(1.0, dt / 0.003) * math.exp(-dt * 14.0)
                v += e * (0.72 * math.sin(2.0 * math.pi * freq * dt) + 0.28 * math.sin(2.0 * math.pi * freq * 1.5 * dt))
        out.append(v * 0.36)
    return out


def gen_sfx_crew_assign() -> list[float]:
    """0.24초 부드러운 배지 딸깍 + 따뜻한 2음."""
    dur = 0.24
    n = int(SAMPLE_RATE * dur)
    out: list[float] = []
    for i in range(n):
        t = i / SAMPLE_RATE
        v = 0.0
        for freq, start in [(440.0, 0.0), (659.25, 0.07)]:
            dt = t - start
            if dt >= 0.0:
                e = min(1.0, dt / 0.005) * math.exp(-dt * 15.0)
                v += e * 0.55 * math.sin(2.0 * math.pi * freq * dt)
        out.append(v * 0.40)
    return out


def gen_sfx_denied() -> list[float]:
    """0.18초 낮은 둔탁 기계식 거절음."""
    dur = 0.18
    n = int(SAMPLE_RATE * dur)
    out: list[float] = []
    for i in range(n):
        t = i / SAMPLE_RATE
        e = min(1.0, t / 0.005) * math.exp(-t * 18.0)
        freq = 185.0 - 45.0 * min(1.0, t / 0.12)
        v = 0.65 * math.sin(2.0 * math.pi * freq * t) + 0.30 * math.sin(2.0 * math.pi * freq * 1.41 * t)
        out.append(v * e * 0.42)
    return out


def gen_sfx_page_turn() -> list[float]:
    """0.12초 부드러운 종이 넘김 + 미세 태엽 틱."""
    dur = 0.12
    n = int(SAMPLE_RATE * dur)
    rng = random.Random(55)
    lp = 0.0
    out: list[float] = []
    for i in range(n):
        t = i / SAMPLE_RATE
        lp = lp * 0.80 + rng.uniform(-1.0, 1.0) * 0.20
        e = env_ar(t, 0.015, dur, 0.06)
        tick = math.exp(-t * 60.0) * 0.20 * math.sin(2.0 * math.pi * 880.0 * t)
        out.append((lp * 0.32 * e + tick) * 0.45)
    return out


def gen_sfx_view_switch() -> list[float]:
    """0.14초 부드러운 기계식 셔터 뷰 전환음."""
    dur = 0.14
    n = int(SAMPLE_RATE * dur)
    rng = random.Random(71)
    lp = 0.0
    out: list[float] = []
    for i in range(n):
        t = i / SAMPLE_RATE
        lp = lp * 0.85 + rng.uniform(-1.0, 1.0) * 0.15
        e = min(1.0, t / 0.008) * math.exp(-t * 26.0)
        v = 0.45 * math.sin(2.0 * math.pi * (320.0 + 480.0 * t) * t) + 0.30 * lp
        out.append(v * e * 0.38)
    return out


def gen_bgm_main() -> list[float]:
    """64.0초 심리스 루프: A-A'-B-C 4파트(32마디) 잔잔한 황혼 스팀펑크 오르골·로즈 피아노 왈츠."""
    dur = 64.0
    n = int(SAMPLE_RATE * dur)

    # 음계 주파수 (F major / D minor)
    C4, D4, E4, F4, G4, A4, Bb4 = 261.63, 293.66, 329.63, 349.23, 392.00, 440.00, 466.16
    C5, D5, E5, F5, G5, A5 = 523.25, 587.33, 659.25, 698.46, 783.99, 880.00
    F2, G2, A2, Bb2, C3, D3, E3 = 87.31, 98.00, 110.00, 116.54, 130.81, 146.83, 164.81

    # (시작초, 주파수, 길이, 볼륨, 음색: 'box'|'bell')
    melody: list[tuple[float, float, float, float, str]] = [
        # --- Part A (0~16s): 잔잔한 황혼 오르골 주제 ---
        (0.00, A4, 1.4, 0.20, "box"), (0.67, C5, 1.1, 0.18, "box"), (1.33, F5, 1.6, 0.21, "box"),
        (2.00, E5, 1.3, 0.19, "box"), (2.67, C5, 1.1, 0.17, "box"), (3.33, G4, 1.6, 0.18, "box"),
        (4.00, D5, 1.4, 0.20, "box"), (4.67, A4, 1.1, 0.17, "box"), (5.33, C5, 1.5, 0.19, "box"),
        (6.00, Bb4, 1.6, 0.19, "box"), (7.33, A4, 1.3, 0.16, "box"),
        (8.00, F4, 1.4, 0.18, "box"), (8.67, A4, 1.1, 0.18, "box"), (9.33, C5, 1.5, 0.20, "box"),
        (10.00, D5, 1.3, 0.19, "box"), (10.67, Bb4, 1.1, 0.17, "box"), (11.33, A4, 1.5, 0.18, "box"),
        (12.00, G4, 1.4, 0.18, "box"), (12.67, C5, 1.1, 0.19, "box"), (13.33, E5, 1.6, 0.20, "box"),
        (14.00, C5, 2.0, 0.18, "box"),

        # --- Part A' (16~32s): 고음 반짝임 변주 + 대선율 ---
        (16.00, A4, 1.3, 0.19, "box"), (16.67, C5, 1.1, 0.18, "box"), (17.33, F5, 1.6, 0.21, "box"), (17.33, A5, 1.8, 0.08, "bell"),
        (18.00, G5, 1.3, 0.20, "box"), (18.67, E5, 1.1, 0.18, "box"), (19.33, C5, 1.5, 0.18, "box"),
        (20.00, F5, 1.4, 0.20, "box"), (20.67, D5, 1.1, 0.18, "box"), (21.33, A4, 1.5, 0.17, "box"),
        (22.00, Bb4, 1.3, 0.18, "box"), (22.67, D5, 1.2, 0.19, "box"), (23.33, F5, 1.6, 0.19, "box"),
        (24.00, E5, 1.3, 0.19, "box"), (24.67, C5, 1.1, 0.17, "box"), (25.33, A4, 1.5, 0.18, "box"),
        (26.00, Bb4, 1.3, 0.18, "box"), (26.67, G4, 1.1, 0.17, "box"), (27.33, D5, 1.5, 0.19, "box"),
        (28.00, C5, 1.4, 0.19, "box"), (28.67, G4, 1.1, 0.17, "box"), (29.33, Bb4, 1.5, 0.18, "box"),
        (30.00, A4, 2.2, 0.18, "box"), (30.67, F5, 1.8, 0.09, "bell"),

        # --- Part B (32~48s): 아련한 Dm / Bb 서정 브리지 (여백 강조) ---
        (32.00, D5, 1.8, 0.19, "box"), (33.33, E5, 1.4, 0.18, "box"),
        (34.00, F5, 1.8, 0.20, "box"), (35.33, C5, 1.4, 0.17, "box"),
        (36.00, Bb4, 1.6, 0.19, "box"), (36.67, C5, 1.2, 0.18, "box"), (37.33, D5, 1.6, 0.19, "box"),
        (38.00, A4, 2.2, 0.17, "box"),
        (40.00, G4, 1.5, 0.17, "box"), (40.67, Bb4, 1.2, 0.18, "box"), (41.33, D5, 1.6, 0.19, "box"),
        (42.00, C5, 1.6, 0.19, "box"), (42.67, A4, 1.2, 0.17, "box"), (43.33, F4, 1.6, 0.17, "box"),
        (44.00, G4, 1.5, 0.18, "box"), (44.67, A4, 1.2, 0.18, "box"), (45.33, Bb4, 1.6, 0.19, "box"),
        (46.00, C5, 2.2, 0.19, "box"), (46.67, G5, 1.8, 0.08, "bell"),

        # --- Part C (48~64s): 구름 위 잔잔한 숨 고르기 아웃트로 ---
        (48.00, F5, 2.0, 0.18, "box"), (49.33, C5, 1.6, 0.16, "box"),
        (50.00, D5, 1.8, 0.17, "box"), (51.33, A4, 1.6, 0.15, "box"),
        (52.00, Bb4, 2.0, 0.17, "box"), (53.33, G4, 1.6, 0.15, "box"),
        (54.00, C5, 2.2, 0.16, "box"),
        (56.00, A4, 1.8, 0.16, "box"), (57.33, C5, 1.6, 0.15, "box"),
        (58.00, Bb4, 1.8, 0.15, "box"), (59.33, A4, 1.6, 0.14, "box"),
        (60.00, G4, 2.0, 0.14, "box"), (61.33, C5, 1.6, 0.14, "box"),
        (62.00, F4, 2.4, 0.15, "box"), (62.00, A4, 2.4, 0.10, "bell"),
    ]

    # 32마디 저음 화음 패드 (2초당 1마디)
    bass_bars = [
        # Part A
        (0.0, F2, C3), (2.0, E3 * 0.5, C3), (4.0, D3 * 0.5, A2), (6.0, Bb2, F2 * 2),
        (8.0, F2, C3), (10.0, G2, D3), (12.0, C3 * 0.5, G2), (14.0, F2, C3),
        # Part A'
        (16.0, F2, C3), (18.0, C3 * 0.5, G2), (20.0, D3 * 0.5, A2), (22.0, Bb2, F2 * 2),
        (24.0, A2, E3), (26.0, G2, D3), (28.0, C3 * 0.5, Bb2), (30.0, F2, C3),
        # Part B
        (32.0, D3 * 0.5, A2), (34.0, A2, E3), (36.0, Bb2, F2 * 2), (38.0, F2, C3),
        (40.0, G2, D3), (42.0, F2, C3), (44.0, G2, D3), (46.0, C3 * 0.5, G2),
        # Part C
        (48.0, F2, C3), (50.0, D3 * 0.5, A2), (52.0, Bb2, F2 * 2), (54.0, C3 * 0.5, G2),
        (56.0, F2, C3), (58.0, Bb2, F2 * 2), (60.0, C3 * 0.5, G2), (62.0, F2, C3),
    ]

    raw = [0.0] * n
    # 1) 오르골 / 첼레스타 멜로디
    for start, freq, length, amp, kind in melody:
        i0 = int(start * SAMPLE_RATE)
        i1 = min(n, int((start + length) * SAMPLE_RATE))
        dec = 2.1 if kind == "box" else 1.6
        for i in range(i0, i1):
            dt = (i - i0) / SAMPLE_RATE
            e = min(1.0, dt / 0.015) * math.exp(-dt * dec)
            if kind == "box":
                v = (
                    0.74 * math.sin(2.0 * math.pi * freq * dt)
                    + 0.18 * math.sin(2.0 * math.pi * freq * 2.0 * dt) * math.exp(-dt * 4.5)
                    + 0.06 * math.sin(2.0 * math.pi * freq * 3.0 * dt) * math.exp(-dt * 8.0)
                )
            else:
                v = 0.80 * math.sin(2.0 * math.pi * freq * dt) + 0.20 * math.sin(2.0 * math.pi * freq * 2.0 * dt)
            raw[i] += v * e * amp

    # 2) 따뜻한 2화음 저음 패드 (부드러운 숨결)
    for start, bf1, bf2 in bass_bars:
        i0 = int(start * SAMPLE_RATE)
        i1 = min(n, int((start + 2.0) * SAMPLE_RATE))
        for i in range(i0, i1):
            dt = (i - i0) / SAMPLE_RATE
            e = env_ar(dt, 0.25, 2.0, 0.45)
            v = (
                0.55 * math.sin(2.0 * math.pi * bf1 * dt)
                + 0.30 * math.sin(2.0 * math.pi * bf2 * dt)
                + 0.15 * math.sin(2.0 * math.pi * bf1 * 2.0 * dt)
            )
            raw[i] += v * e * 0.12

    # 루프 경계 0.35초 부드러운 크로스페이드
    xfade = int(SAMPLE_RATE * 0.35)
    for i in range(xfade):
        alpha = i / xfade
        raw[i] = raw[i] * alpha + raw[n - xfade + i] * (1.0 - alpha)
    return raw


# ── 동반자 v2 단위 ②: 설비 환경음 3채널 + 기상 조율기 냉각음(COMPANION_V2_TECH 3절, AUD-21~24) ──


def _loop_crossfade(raw: list[float], seconds: float = 0.1) -> list[float]:
    """끝 구간을 시작과 크로스페이드해 루프 경계 클릭음을 없앤다."""
    n = len(raw)
    xfade = int(SAMPLE_RATE * seconds)
    for i in range(xfade):
        alpha = i / xfade
        raw[i] = raw[i] * alpha + raw[n - xfade + i] * (1.0 - alpha)
    return raw


def gen_asmr_firebox_loop() -> list[float]:
    """6.0초 심리스 루프: 화실 낮은 불길 웅웅거림 + 장작 타닥임(랩어라운드 배치)."""
    dur = 6.0
    n = int(SAMPLE_RATE * dur)
    rng = random.Random(211)
    pops = [(rng.uniform(0.0, dur), rng.uniform(0.25, 0.7), rng.uniform(900.0, 2400.0)) for _ in range(26)]
    lp = 0.0
    lp2 = 0.0
    raw: list[float] = []
    for i in range(n):
        t = i / SAMPLE_RATE
        white = rng.uniform(-1.0, 1.0)
        lp = lp * 0.97 + white * 0.03
        lp2 = lp2 * 0.992 + lp * 0.008
        # 6초를 정수로 나누는 주기(2초·3초)의 맥동이라 루프 경계가 이어진다
        breath = 0.75 + 0.15 * math.sin(2.0 * math.pi * t / 2.0) + 0.10 * math.sin(2.0 * math.pi * t / 3.0)
        bed = (lp2 * 1.6 + lp * 0.25) * breath + math.sin(2.0 * math.pi * 48.0 * t) * 0.025
        crackle = 0.0
        for pt, amp, freq in pops:
            dt = (t - pt) % dur
            if dt < 0.035:
                crackle += amp * math.exp(-dt * 160.0) * math.sin(2.0 * math.pi * freq * dt) * (0.6 + 0.4 * white)
        raw.append((bed + crackle * 0.35) * 0.6)
    return _loop_crossfade(raw)


def gen_asmr_clocktower_loop() -> list[float]:
    """4.0초 심리스 루프: 멀리서 들리는 시계탑 톱니 째깍(1초 간격, 틱·톡 교대) + 잔잔한 실내 잡음."""
    dur = 4.0
    n = int(SAMPLE_RATE * dur)
    rng = random.Random(307)
    lp = 0.0
    raw: list[float] = []
    ticks = [(0.0, 1850.0), (1.0, 1420.0), (2.0, 1850.0), (3.0, 1420.0)]
    for i in range(n):
        t = i / SAMPLE_RATE
        lp = lp * 0.995 + rng.uniform(-1.0, 1.0) * 0.005
        bed = lp * 0.5
        tick = 0.0
        for bt, freq in ticks:
            dt = (t - bt) % dur
            if dt < 0.09:
                e = math.exp(-dt * 70.0) * (1.0 - math.exp(-dt * 2000.0))
                tick += e * (0.30 * math.sin(2.0 * math.pi * freq * dt) + 0.12 * math.sin(2.0 * math.pi * freq * 2.7 * dt))
            # 톱니 맞물림의 작은 뒷소리
            dt2 = (t - bt - 0.045) % dur
            if dt2 < 0.03:
                tick += 0.06 * math.exp(-dt2 * 150.0) * math.sin(2.0 * math.pi * 620.0 * dt2)
        raw.append((bed + tick) * 0.6)
    return _loop_crossfade(raw, 0.06)


def gen_asmr_night_wind_loop() -> list[float]:
    """8.0초 심리스 루프: 창밖 밤바람(대역 잡음 + 느린 숨결 변조, 8초를 나누는 주기)."""
    dur = 8.0
    n = int(SAMPLE_RATE * dur)
    rng = random.Random(401)
    lp = 0.0
    lp2 = 0.0
    raw: list[float] = []
    for i in range(n):
        t = i / SAMPLE_RATE
        white = rng.uniform(-1.0, 1.0)
        lp = lp * 0.93 + white * 0.07
        lp2 = lp2 * 0.96 + lp * 0.04
        band = lp - lp2 * 0.8
        gust = 0.55 + 0.30 * math.sin(2.0 * math.pi * t / 8.0 - 1.2) + 0.15 * math.sin(2.0 * math.pi * t / 4.0)
        whistle = 0.02 * math.sin(2.0 * math.pi * 420.0 * t) * max(0.0, gust - 0.6)
        raw.append((band * gust * 1.4 + whistle) * 0.55)
    return _loop_crossfade(raw, 0.15)


def gen_sfx_weather_tuner_cool() -> list[float]:
    """1.6초 기상 조율기 냉각 정차음: 증기 배출 쉬익 + 하강 금속 공명 + 끝 딸깍."""
    dur = 1.6
    n = int(SAMPLE_RATE * dur)
    rng = random.Random(509)
    lp = 0.0
    phase = 0.0
    out: list[float] = []
    for i in range(n):
        t = i / SAMPLE_RATE
        white = rng.uniform(-1.0, 1.0)
        lp = lp * 0.55 + white * 0.45
        hiss = (white - lp) * env_ar(t, 0.03, dur, 0.9) * math.exp(-t * 1.6) * 0.45
        freq = 880.0 * math.exp(-t * 0.9) + 330.0
        phase += 2.0 * math.pi * freq / SAMPLE_RATE
        ring = (0.30 * math.sin(phase) + 0.10 * math.sin(phase * 2.76)) * math.exp(-t * 2.2) * env_ar(t, 0.01, dur, 0.3)
        click = 0.0
        dt = t - 1.32
        if 0.0 <= dt < 0.05:
            click = 0.35 * math.exp(-dt * 120.0) * math.sin(2.0 * math.pi * 1600.0 * dt)
        out.append((hiss + ring + click) * 0.7)
    return out


def main() -> None:
    generators = {
        "asmr_rail_loop.wav": gen_asmr_rail_loop,
        "bgm_main.wav": gen_bgm_main,
        "sfx_station_bell.wav": gen_sfx_station_bell,
        "sfx_depart_whistle.wav": gen_sfx_depart_whistle,
        "sfx_fuel_stall.wav": gen_sfx_fuel_stall,
        "sfx_alert.wav": gen_sfx_alert,
        "sfx_unlock.wav": gen_sfx_unlock,
        "sfx_ui_click.wav": gen_sfx_ui_click,
        "sfx_upgrade.wav": gen_sfx_upgrade,
        "sfx_car_expand.wav": gen_sfx_car_expand,
        "sfx_coin.wav": gen_sfx_coin,
        "sfx_crew_assign.wav": gen_sfx_crew_assign,
        "sfx_denied.wav": gen_sfx_denied,
        "sfx_page_turn.wav": gen_sfx_page_turn,
        "sfx_view_switch.wav": gen_sfx_view_switch,
        "asmr_firebox_loop.wav": gen_asmr_firebox_loop,
        "asmr_clocktower_loop.wav": gen_asmr_clocktower_loop,
        "asmr_night_wind_loop.wav": gen_asmr_night_wind_loop,
        "sfx_weather_tuner_cool.wav": gen_sfx_weather_tuner_cool,
    }
    for filename, fn in generators.items():
        path = OUT_DIR / filename
        samples = fn()
        write_wav(path, samples)
        print(f"generated {path.relative_to(OUT_DIR.parent.parent)} ({len(samples) / SAMPLE_RATE:.2f}s)")


if __name__ == "__main__":
    main()
