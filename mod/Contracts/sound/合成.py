"""把悬赏和空投用到的声音合成成 wav。只用 numpy，没有采样素材。python 合成.py"""
import numpy as np, wave; from pathlib import Path
R = 44100; here = Path(__file__).parent; rng = np.random.default_rng(7)
def t(s): return np.arange(int(R * s)) / R
def low(x, hz): # 一阶低通，正反各一遍
    X = np.fft.rfft(x); f = np.fft.rfftfreq(len(x), 1 / R); return np.fft.irfft(X / (1 + (f / hz) ** 4), len(x))
def high(x, hz): return x - low(x, hz)
def noise(s): return rng.standard_normal(int(R * s))
def tone(f, s, decay, attack=0.004): a = t(s); return np.sin(2 * np.pi * f * a) * np.exp(-a / decay) * np.minimum(1, a / attack)
def put(y, x, at): i = int(at * R); n = min(len(x), len(y) - i); y[i:i + n] += x[:n]; return y
def save(n, y, peak=0.8):
    y = y / (np.abs(y).max() + 1e-9) * peak; k = int(R * 0.006); y[-k:] *= np.linspace(1, 0, k)
    with wave.open(str(here / (n + ".wav")), "wb") as w: w.setnchannels(1); w.setsampwidth(2); w.setframerate(R); w.writeframes((y * 32767).astype("<i2").tobytes()); print(n, f"{len(y) / R:.2f} 秒")
def bell(f, s, d): return sum(tone(f * k, s, d / (1 + i * .7)) * g for i, (k, g) in enumerate([(1, 1), (2.01, .35), (3.02, .16), (4.9, .06)]))
# 电台提示：一小段电流声带出两个音
y = np.zeros(int(R * 1.1)); hiss = high(low(noise(.16), 5200), 900) * np.hanning(int(R * .16)); put(y, hiss * .35, 0); put(y, bell(587, .7, .22), .1); put(y, bell(880, .8, .3), .24); save("notice", y, .55)
# 接单：纸拍在桌上再盖一个章
y = np.zeros(int(R * .7)); a = t(.5); put(y, high(low(noise(.09), 7000), 700) * np.exp(-t(.09) / .02) * .6, 0); put(y, np.sin(2 * np.pi * (95 * a - 45 * a * a)) * np.exp(-a / .07) * 1.2, .12); put(y, low(noise(.12), 2600) * np.exp(-t(.12) / .018) * .8, .12); put(y, bell(784, .4, .12) * .22, .18); save("take", y, .75)
# 位置暴露：一声下行的声呐
y = np.zeros(int(R * 1.3)); a = t(1.2); f = 1180 - 240 * (1 - np.exp(-a / .12)); p = np.sin(2 * np.pi * np.cumsum(f) / R) * np.exp(-a / .2) * np.minimum(1, a / .003); put(y, p, 0); put(y, p * .3, .21); put(y, p * .1, .42); save("leak", y, .6)
# 拿到目标物：上行三个音
y = np.zeros(int(R * 1.0)); [put(y, bell(f, .7, .2) * g, i * .075) for i, (f, g) in enumerate([(523, .8), (784, .9), (1047, 1)])]; save("got", y, .6)
# 结账：硬币连响，落在一个和弦上
y = np.zeros(int(R * 1.9)); [put(y, high(tone(rng.uniform(2600, 5200), .12, .025, .001), 1500) * rng.uniform(.25, .6), i * .045 + rng.uniform(0, .015)) for i in range(16)]; [put(y, bell(f, 1.1, .45) * .7, .74) for f in (523, 659, 784, 1047)]; save("paid", y, .75)
# 失败：两个低音往下走
y = np.zeros(int(R * 1.1)); put(y, bell(294, .7, .22), 0); put(y, bell(208, .8, .3), .19); save("lost", low(y, 1800), .55)
# 四发螺旋桨飞机，可以循环：桨叶频率的谐波加气流，音量由游戏里按距离推
s = 3.0; a = t(s); y = np.zeros(len(a))
for f0, g in ((68, 1), (69, .9), (67 + 1 / 3, .8), (69 + 2 / 3, .8)): # 都是 1/3 赫兹的整数倍，三秒正好接上
    for k in range(1, 9): y += np.sin(2 * np.pi * f0 * k * a + rng.uniform(0, 6)) * g / k ** 1.15
n = noise(s); N = np.fft.rfft(n); f = np.fft.rfftfreq(len(n), 1 / R); air = np.fft.irfft(N / (1 + (f / 420) ** 2), len(n)); y += air / air.std() * .55
k = int(R * .006); y = y / np.abs(y).max() * .85
with wave.open(str(here / "plane.wav"), "wb") as w: w.setnchannels(1); w.setsampwidth(2); w.setframerate(R); w.writeframes((y * 32767).astype("<i2").tobytes())
# 箱子落地：闷响、木板、扬起的土
y = np.zeros(int(R * 1.6)); a = t(.7); put(y, np.sin(2 * np.pi * (62 * a - 24 * a * a)) * np.exp(-a / .13) * 1.5, 0); put(y, low(noise(.4), 900) * np.exp(-t(.4) / .07) * 1.1, 0); [put(y, high(low(noise(.07), 2400), 300) * np.exp(-t(.07) / .014) * g, d) for d, g in ((.05, .6), (.13, .4), (.24, .22))]; put(y, low(noise(1.3), 1500) * np.exp(-t(1.3) / .3) * .14, .08); save("thud", y, .9)
# 开伞：布一下绷紧
y = np.zeros(int(R * .8)); put(y, low(noise(.5), 1400) * np.exp(-t(.5) / .06), .02); put(y, high(low(noise(.6), 3800), 500) * np.exp(-((t(.6) - .12) / .07) ** 2) * .7, 0); save("chute", y, .7)
# 发烟筒：点着后一直嘶嘶响，可以循环
n = noise(2.0); N = np.fft.rfft(n); f = np.fft.rfftfreq(len(n), 1 / R); y = np.fft.irfft(N * (f / 3000) / (1 + (f / 3600) ** 4), len(n)); y = y / np.abs(y).max() * .5
with wave.open(str(here / "smoke.wav"), "wb") as w: w.setnchannels(1); w.setsampwidth(2); w.setframerate(R); w.writeframes((y * 32767).astype("<i2").tobytes())
# 箱子的定位蜂鸣
save("beep", tone(1480, .16, .05, .002) + tone(2960, .16, .03, .002) * .3, .5)
