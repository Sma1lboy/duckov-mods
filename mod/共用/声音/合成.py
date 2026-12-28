"""界面音效，全部用公式合成，没有采样。改完运行：python 合成.py
统一的底子：木琴一样的短音，都落在 D 大调五声音阶上；越贵、越要紧，音越多、越往低处垫。"""
import wave
from pathlib import Path
import numpy as np

RATE = 48000; rng = np.random.default_rng(11)
N = {n: 440 * 2 ** ((i - 9) / 12) for i, n in enumerate("C4 C#4 D4 D#4 E4 F4 F#4 G4 G#4 A4 A#4 B4 C5 C#5 D5 D#5 E5 F5 F#5 G5 G#5 A5 A#5 B5 C6 C#6 D6 D#6 E6 F6 F#6 G6 G#6 A6".split())}
def t(sec): return np.arange(int(RATE * sec)) / RATE
def tone(f, sec, decay): x = t(sec); return np.sin(2 * np.pi * f * x) * np.exp(-x * decay)
def sweep(a, b, sec, decay, k=22): x = t(sec); f = b + (a - b) * np.exp(-x * k); return np.sin(2 * np.pi * np.cumsum(f) / RATE) * np.exp(-x * decay)
def noise(lo, hi, sec, decay=0, shape=None):
    n = int(RATE * sec); s = np.fft.rfft(rng.standard_normal(n)); f = np.fft.rfftfreq(n, 1 / RATE); s *= np.exp(-((np.log2(np.maximum(f, 1)) - np.log2((lo * hi) ** 0.5)) / (np.log2(hi / lo) / 2)) ** 2 / 1.5); y = np.fft.irfft(s, n); y = y / np.abs(y).max() * np.exp(-t(sec) * decay)
    return y * np.interp(np.linspace(0, 1, n), *zip(*shape)) if shape else y
def note(n, sec=0.35, decay=13):
    """木琴：基音、四倍音、敲击的一点木头声"""
    f = N[n] if isinstance(n, str) else n; y = tone(f, sec, decay) + 0.22 * tone(f * 3.98, sec, decay * 3) + 0.1 * tone(f * 2, sec, decay * 1.6); k = noise(900, 4200, 0.012, 300) * 0.25; y[:len(k)] += k; return y
def pad(fs, sec, up=0.35):
    """一团慢慢亮起来的和弦"""
    x = t(sec); y = sum(np.sin(2 * np.pi * f * d * x + p) for f in fs for d, p in ((1, 0), (1.004, 1.3), (0.997, 2.1))); return y / len(fs) / 3 * np.interp(x / sec, [0, up, 1], [0, 1, 0]) ** 1.5
def mix(sec, *parts):
    y = np.zeros(int(RATE * sec))
    for at, g, p in parts: i = int(at * RATE); n = min(len(p), len(y) - i); y[i:i + n] += g * p[:n]
    return y
def save(name, y, peak):
    e = int(RATE * 0.006); y[:32] *= np.linspace(0, 1, 32); y[-e:] *= np.linspace(1, 0, e); y = np.tanh(y * 1.15); y *= peak / np.abs(y).max()
    with wave.open(str(Path(__file__).parent / (name + ".wav")), "wb") as w: w.setnchannels(1); w.setsampwidth(2); w.setframerate(RATE); w.writeframes((y * 32767).astype("<i2").tobytes())

# ---- 按钮和页面 ----
save("hover", mix(0.05, (0, 0.7, tone(N["A5"], 0.045, 90)), (0, 0.25, noise(1800, 5200, 0.01, 380))), 0.12)
save("press", mix(0.09, (0, 0.9, tone(N["D5"], 0.08, 60)), (0, 0.5, sweep(260, 140, 0.06, 55)), (0, 0.4, noise(900, 3600, 0.012, 300))), 0.3)
save("open", mix(0.26, (0, 0.5, noise(500, 2600, 0.2, 0, [(0, 0), (0.45, 1), (1, 0)])), (0.03, 0.6, note("D5", 0.2, 22)), (0.08, 0.5, note("A5", 0.18, 24))), 0.24)
save("close", mix(0.22, (0, 0.45, noise(400, 2000, 0.17, 0, [(0, 0), (0.3, 1), (1, 0)])), (0, 0.55, note("A4", 0.16, 26)), (0.05, 0.5, note("D4", 0.17, 26))), 0.22)
save("deny", mix(0.2, (0, 0.8, tone(196, 0.09, 30)), (0.085, 0.8, tone(165, 0.11, 28)), (0, 0.3, noise(300, 900, 0.03, 120))), 0.3)
save("tick", mix(0.04, (0, 0.8, tone(N["D6"], 0.035, 120)), (0, 0.3, noise(2200, 6000, 0.008, 420))), 0.16)
# ---- 出击：选中目的地、装填、盖章、起飞 ----
save("target", mix(0.5, (0, 0.8, sweep(120, 62, 0.3, 14)), (0.02, 0.6, note("D4", 0.45, 9)), (0.02, 0.45, note("A4", 0.4, 10)), (0.09, 0.4, note("F#5", 0.35, 12))), 0.42)
save("stamp", mix(0.7, (0, 1.0, sweep(190, 48, 0.4, 10)), (0, 0.7, noise(250, 2600, 0.08, 45)), (0.03, 0.5, note("D5", 0.6, 7)), (0.03, 0.4, note("A5", 0.55, 8)), (0.03, 0.3, note("D6", 0.5, 9))), 0.62)
save("launch", mix(1.5, (0, 0.8, noise(180, 2400, 1.4, 0, [(0, 0), (0.45, 1), (0.6, 0.6), (1, 0)])), (0, 0.7, pad([73.4, 110, 146.8], 1.5, 0.45)), (0.62, 0.9, sweep(150, 40, 0.7, 6))), 0.55)
save("arrive", mix(1.8, (0, 0.8, sweep(110, 44, 1.0, 5)), (0.02, 0.6, pad([146.8, 220, 293.7, 440], 1.7, 0.12)), (0.05, 0.3, note("D5", 1.2, 4)), (0.2, 0.25, note("A5", 1.0, 5))), 0.46)
# ---- 搜出来的东西：绿、蓝、紫、金、橙红、红；白的不出声 ----
save("find1", mix(0.16, (0, 0.8, note("D5", 0.16, 30))), 0.13)
save("find2", mix(0.2, (0, 0.8, note("A5", 0.2, 26))), 0.15)
save("find3", mix(0.42, (0, 0.8, note("D5", 0.3, 15)), (0.07, 0.8, note("A5", 0.32, 13))), 0.24)
save("find4", mix(0.75, *[(0.06 * i, 0.8, note(n, 0.5, 9)) for i, n in enumerate(("D5", "F#5", "A5"))], (0, 0.35, sweep(150, 73, 0.4, 9))), 0.34)
# 红：先一下闷的，屏住 0.25 秒（画面上只有剪影），再亮开
save("find5", mix(1.4, (0, 0.55, sweep(120, 46, 0.2, 18)), (0.25, 0.9, sweep(180, 49, 0.8, 5)), *[(0.25 + 0.05 * i, 0.7, note(n, 0.9, 6)) for i, n in enumerate(("D5", "A5", "D6"))], (0.25, 0.4, pad([146.8, 220, 370], 1.1, 0.2)), (0.25, 0.14, noise(5000, 12000, 0.8, 5))), 0.52)
save("find6", mix(2.4, (0, 0.8, sweep(125, 40, 0.24, 15)), (0.25, 1.0, sweep(210, 36.7, 1.3, 3.2)), (0.25, 0.45, noise(300, 5000, 0.12, 30)), (0.25, 0.75, pad([146.8, 220, 293.7, 370, 440], 2.0, 0.14)),
    *[(0.25 + 0.065 * i, 0.6, note(n, 1.4, 3.6)) for i, n in enumerate(("D5", "A5", "D6", "F#6", "A6"))], (0.32, 0.22, noise(6000, 13000, 1.7, 2))), 0.72)
# ---- 局内 ----
save("heart", mix(0.5, (0, 1.0, sweep(78, 44, 0.2, 18)), (0.17, 0.7, sweep(70, 40, 0.2, 20))), 0.5)
save("graze", mix(0.12, (0, 0.9, tone(1720, 0.1, 42)), (0, 0.5, tone(2590, 0.08, 55)), (0, 0.8, noise(800, 3800, 0.03, 120))), 0.34)
save("count", mix(0.16, (0, 0.9, note("D5", 0.15, 28)), (0, 0.4, tone(146.8, 0.1, 35))), 0.34)
save("out", mix(2.6, (0, 0.9, sweep(140, 49, 1.0, 5)), (0, 0.7, pad([146.8, 220, 293.7, 370], 2.5, 0.1)), *[(0.09 * i, 0.7, note(n, 1.6, 3.2)) for i, n in enumerate(("D4", "A4", "D5", "F#5", "A5", "D6"))], (0.3, 0.2, noise(5000, 12000, 1.6, 2.4))), 0.62)
# ---- 结算 ----
save("coin", mix(0.09, (0, 0.8, tone(N["A5"], 0.08, 55)), (0, 0.4, tone(N["A5"] * 2.76, 0.05, 80)), (0, 0.25, noise(3000, 8000, 0.01, 350))), 0.22)
save("paid", mix(0.9, (0, 0.8, sweep(150, 73, 0.4, 9)), (0, 0.7, note("D5", 0.8, 6)), (0.05, 0.7, note("A5", 0.8, 6)), (0.1, 0.7, note("D6", 0.8, 6)), (0.1, 0.15, noise(5000, 11000, 0.5, 7))), 0.5)
save("fallen", mix(2.2, (0, 1.0, sweep(98, 36, 1.6, 2.6)), (0, 0.5, pad([110, 130.8, 164.8], 2.2, 0.15)), (0.04, 0.35, note(220, 1.6, 3)), (0.34, 0.3, note(196, 1.5, 3)), (0.68, 0.3, note(164.8, 1.4, 3))), 0.52)
