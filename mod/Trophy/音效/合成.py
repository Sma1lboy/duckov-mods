"""收藏室的声音，全部用公式合成，没有采样。python 合成.py 在本目录写出 wav，并打印响度和首尾接缝。"""
import numpy as np, wave, os
HERE = os.path.dirname(os.path.abspath(__file__)); R = np.random.default_rng(11)
def noise(n): return R.uniform(-1, 1, n)
def band(x, lo, hi, sr): X = np.fft.rfft(x); f = np.fft.rfftfreq(len(x), 1 / sr); return np.fft.irfft(X / (1 + (lo / np.maximum(f, 1e-3)) ** 4) / (1 + (f / hi) ** 4), len(x))
def save(name, x, peak, sr, fade=True):
    x = x / np.abs(x).max() * peak
    if fade: n = int(sr * .01); x[-n:] *= np.linspace(1, 0, n)
    with wave.open(os.path.join(HERE, name + ".wav"), "wb") as w: w.setnchannels(1); w.setsampwidth(2); w.setframerate(sr); w.writeframes((x * 32767).astype("<i2").tobytes())
    print(f"{name:7} {len(x)/sr:5.2f} 秒  平均 {20*np.log10(np.sqrt((x**2).mean())):6.1f} dB  接缝 {abs(x[0]-x[-1]):.4f}")
# 屋里的底噪：频域滤波的噪声本身就首尾相接；几个整周期的低音让它有点暖
sr = 22050; n = sr * 16; t = np.arange(n) / sr; per = lambda f: round(f * 16) / 16
x = band(noise(n), 50, 260, sr) * 3 + band(noise(n), 400, 1400, sr) * .22
for f, a in ((55, .10), (82.5, .06), (110.2, .035)): x += a * np.sin(2 * np.pi * per(f) * t) * (.7 + .3 * np.sin(2 * np.pi * per(.19) * t + f))
x *= .85 + .15 * np.sin(2 * np.pi * per(.125) * t); save("room", x, .5, sr, False)
# 木头偶尔轻轻响一声
for i, (f0, f1, d) in enumerate(((190, 150, .5), (240, 260, .35), (150, 118, .7))):
    n = int(sr * d); t = np.arange(n) / sr; k = t / d; ph = 2 * np.pi * np.cumsum(f0 + (f1 - f0) * k + 6 * np.sin(2 * np.pi * 9 * t)) / sr; g = np.maximum(0, np.sin(2 * np.pi * (14 + 10 * k) * t)) ** 3
    save("creak%d" % (i + 1), (np.sin(ph) + .5 * np.sin(2.1 * ph) + band(noise(n), 300, 1500, sr) * .6) * g * np.sin(np.pi * k) ** 1.5, .5, sr)
# 踩在木地板上：一下闷响，带一点板子的空声
for i, f in enumerate((92, 101, 86, 110)):
    n = int(sr * .22); t = np.arange(n) / sr; b = np.sin(2 * np.pi * f * t * (1 + .4 * np.exp(-t * 60))) * np.exp(-t * 32) + .45 * np.sin(2 * np.pi * f * 2.7 * t) * np.exp(-t * 48) + band(noise(n), 700, 2600, sr) * .7 * np.exp(-t * 130)
    save("step%d" % (i + 1), b * np.minimum(1, t * 900), .6, sr)
# 零件浮起来、归位：很小的一声金属
sr = 44100
for name, f, d in (("part", 2300, .09), ("home", 1250, .12)):
    n = int(sr * d * 4); t = np.arange(n) / sr; s = sum(a * np.sin(2 * np.pi * f * r * t + r) * np.exp(-t / (d * q)) for r, a, q in ((1, 1, 1), (1.51, .6, .7), (2.33, .4, .5), (3.9, .2, .3))); save(name, (s + band(noise(n), 1500, 7000, sr) * 1.2 * np.exp(-t * 160)) * np.minimum(1, t * 3000), .5, sr)
