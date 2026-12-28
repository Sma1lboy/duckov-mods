"""命中和击杀音效，全部用公式合成，没有采样别人的声音。改完运行：python 合成.py"""
import wave
from pathlib import Path
import numpy as np

RATE = 48000; rng = np.random.default_rng(7)
def t(sec): return np.arange(int(RATE * sec)) / RATE
def tone(f, sec, decay, phase=0.0): x = t(sec); return np.sin(2 * np.pi * f * x + phase) * np.exp(-x * decay)
def sweep(a, b, sec, decay): x = t(sec); f = b + (a - b) * np.exp(-x * 26); return np.sin(2 * np.pi * np.cumsum(f) / RATE) * np.exp(-x * decay)
def noise(lo, hi, sec, decay):
    n = int(RATE * sec); s = np.fft.rfft(rng.standard_normal(n)); f = np.fft.rfftfreq(n, 1 / RATE); s *= np.exp(-((np.log2(np.maximum(f, 1)) - np.log2((lo * hi) ** 0.5)) / (np.log2(hi / lo) / 2)) ** 2 / 1.5); y = np.fft.irfft(s, n); return y / np.abs(y).max() * np.exp(-t(sec) * decay)
def mix(sec, *parts):
    y = np.zeros(int(RATE * sec))
    for at, gain, p in parts: i = int(at * RATE); n = min(len(p), len(y) - i); y[i:i + n] += gain * p[:n]
    return y
def save(name, y, peak):
    edge = int(RATE * 0.004); y[:24] *= np.linspace(0, 1, 24); y[-edge:] *= np.linspace(1, 0, edge); y = np.tanh(y * 1.3); y *= peak / np.abs(y).max()
    with wave.open(str(Path(__file__).parent / (name + ".wav")), "wb") as w: w.setnchannels(1); w.setsampwidth(2); w.setframerate(RATE); w.writeframes((y * 32767).astype("<i2").tobytes())

# 命中：短促的「嗒」。能量在 600 Hz 和 1-2 kHz
save("hit", mix(0.06, (0, 0.8, tone(1450, 0.05, 95)), (0, 0.55, tone(620, 0.06, 70)), (0, 0.5, noise(900, 3200, 0.02, 220))), 0.42)
# 爆头：更亮更脆，带一点金属尾巴
save("head", mix(0.16, (0, 0.8, tone(2350, 0.14, 38)), (0, 0.45, tone(3520, 0.12, 46)), (0, 0.4, tone(1180, 0.05, 80)), (0, 0.6, noise(2200, 7000, 0.02, 240))), 0.5)
# 破甲：先裂一声，再散几片
shards = [(0.018 + 0.021 * i + 0.006 * rng.random(), 0.42 * 0.8 ** i, tone(f, 0.09, 55)) for i, f in enumerate((2750, 3380, 2210, 4100, 3010, 2490))]
save("break", mix(0.26, (0, 1.0, noise(500, 5200, 0.09, 48)), (0, 0.6, tone(410, 0.08, 45)), *shards), 0.55)
# 击杀：「咚」压住底，「叮」落在上面
save("kill", mix(0.42, (0, 1.0, sweep(170, 58, 0.24, 15)), (0, 0.35, noise(300, 2200, 0.03, 130)), (0.035, 0.42, tone(1318, 0.38, 13)), (0.035, 0.2, tone(1976, 0.3, 18)), (0.035, 0.08, tone(3951, 0.15, 34))), 0.68)
# 每出一行的轻「嗒」，游戏里逐行升调
save("tick", mix(0.045, (0, 0.8, tone(1080, 0.04, 105)), (0, 0.4, tone(620, 0.04, 90)), (0, 0.3, noise(1200, 3600, 0.012, 330))), 0.3)
# 最后一行打完，落定
save("settle", mix(0.2, (0, 0.9, tone(622, 0.18, 26)), (0, 0.5, tone(1244, 0.14, 34)), (0, 0.5, sweep(210, 95, 0.12, 30)), (0, 0.3, noise(700, 2600, 0.02, 200))), 0.46)
