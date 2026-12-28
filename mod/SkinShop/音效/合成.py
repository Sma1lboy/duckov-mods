"""抽枪过场和商城的声音，全部用公式合成，没有采样。python 合成.py 会在本目录写出 wav（44.1k 单声道 16 位）。"""
import numpy as np, wave, os
SR = 44100; R = np.random.default_rng(7); HERE = os.path.dirname(os.path.abspath(__file__))
t = lambda s: np.arange(int(SR * s)) / SR
def noise(n): return R.uniform(-1, 1, n)
def band(x, lo, hi):
    """频域带通，边缘柔一点。lo、hi 可以是数。"""
    X = np.fft.rfft(x); f = np.fft.rfftfreq(len(x), 1 / SR); g = 1 / (1 + (lo / np.maximum(f, 1e-3)) ** 6) / (1 + (f / hi) ** 6); return np.fft.irfft(X * g, len(x))
def env(n, a, d, p=1.0): x = np.arange(n) / SR; return np.minimum(1, x / max(a, 1e-4)) * np.exp(-np.maximum(0, x - a) / d) ** p
def add(to, x, at, k=1.0): i = int(at * SR); m = min(len(x), len(to) - i); to[i:i + m] += x[:m] * k
def ping(f, d, bright=1.0):
    """玻璃碰一下：几个不成倍数的泛音，高的先没。"""
    x = t(d * 5); o = np.zeros(len(x))
    for r, a, q in ((1, 1, 1), (2.76, .55, .55), (5.40, .33, .3), (8.93, .18, .17), (13.3, .09, .1)): o += a * bright ** (r > 1) * np.sin(2 * np.pi * f * r * x + R.uniform(0, 6)) * np.exp(-x / (d * q))
    return o * np.minimum(1, x / .0012)
def verb(x, s=1.4, wet=.3, lo=300, hi=7000): n = int(SR * s); ir = band(noise(n), lo, hi) * np.exp(-np.arange(n) / SR / (s * .28)); ir /= np.sqrt((ir ** 2).sum()); y = np.zeros(len(x) + n); y[:len(x)] = x; w = np.fft.irfft(np.fft.rfft(y) * np.fft.rfft(ir, len(y)), len(y)); return y + w * wet
def save(name, x, peak=.85, fade=.02):
    n = int(SR * fade); x = x.copy(); x[-n:] *= np.linspace(1, 0, n); x = np.tanh(x / max(1e-6, np.abs(x).max()) * 1.25) / np.tanh(1.25) * peak
    with wave.open(os.path.join(HERE, name + ".wav"), "wb") as w: w.setnchannels(1); w.setsampwidth(2); w.setframerate(SR); w.writeframes((x * 32767).astype("<i2").tobytes())
    print(name, round(len(x) / SR, 2), "s")
# 暗场的低鸣：两个略微走调的低音加一点气流，首尾能接上
x = t(6); d = sum(a * np.sin(2 * np.pi * round(f * 6) / 6 * x) for f, a in ((41, 1), (41.5, .8), (82.3, .35), (123.5, .16))); d += band(np.tile(noise(SR * 3), 2), 90, 420) * .5; save("hum", d * (0.8 + .2 * np.sin(2 * np.pi * x / 3)), .42, .001)
# 开场看一眼黑枪：低低的一口气
n = int(SR * 1.3); x = np.arange(n) / SR; save("scan", band(noise(n), 140, 900) * np.sin(np.pi * x / 1.3) ** 2, .5, .1)
# 数字滚一格：很短很干
save("roll", ping(1750, .006, .4)[:int(SR * .03)] + band(noise(int(SR * .03)), 1500, 5000)[:len(ping(1750, .006, .4)[:int(SR * .03)])] * .25, .35, .015)
# 零件归位：一声玻璃轻碰，播放时换音高
save("clink", ping(1568, .16), .55, .05)
# 极品：低音托着一个大和弦慢慢铺开，上面三个亮音往上走
o = np.zeros(int(SR * 3.2))
for i, f in enumerate((98, 147, 196, 294, 370, 440, 587)): m = t(2.8); add(o, (np.sin(2 * np.pi * f * m) + .45 * np.sin(2 * np.pi * f * 1.004 * m) + .2 * np.sin(2 * np.pi * f * 2 * m)) * np.minimum(1, m / .035) * np.exp(-m / (1.2 - i * .08)), i * .012, .4)
for i, f in enumerate((1175, 1480, 1760)): add(o, ping(f, .42, .6), .1 + i * .085, .42)
save("fine", verb(o, 1.8, .3, 200, 9000), .9, .8)
# 优品：两个清楚的音，利落收住
o = np.zeros(int(SR * .9))
for i, f in enumerate((784, 1175)): add(o, ping(f, .16, .5), i * .075, .8)
save("good", verb(o, .6, .16), .6, .2)
# 盖章、数字、按键、付款
o = np.zeros(int(SR * .5)); m = t(.25); add(o, np.sin(2 * np.pi * np.cumsum(70 + 160 * np.exp(-m / .012)) / SR) * np.exp(-m / .06), 0, 1.4); add(o, ping(430, .07), 0, .5); add(o, band(noise(2600), 900, 7000) * env(2600, .0005, .012), 0, 1); save("stamp", o, .85)
save("tick", ping(2350, .012, .6)[:int(SR * .06)], .3, .02)
o = np.zeros(int(SR * .45)); add(o, ping(1046, .07, .5), 0, .7); add(o, ping(1568, .1, .5), .07, .8); save("pay", o, .5, .1)

# ---------- 改装台 ----------
def drive(x): return np.tanh(x * 1.6)
def motor(n, f0, f1, wob=6.0, grit=.5):
    """伺服电机：基频滑动，带齿轮的咬合声。"""
    x = np.arange(n) / SR; k = np.linspace(0, 1, n); f = f0 + (f1 - f0) * k; ph = 2 * np.pi * np.cumsum(f * (1 + .012 * np.sin(2 * np.pi * wob * x))) / SR; saw = sum(np.sin(ph * h) / h for h in range(1, 9)); return drive(band(saw, 80, 1700) * .7 + band(noise(n), 500, 3200) * (.5 + .5 * np.sin(ph * .5)) * grit)
def hit(f, d, body=1.0, metal=.5, dirt=.8):
    """金属砸在金属上：低音下坠、一把不成倍数的泛音、碎屑。"""
    n = int(SR * (d * 6 + .3)); m = np.arange(n) / SR; o = body * np.sin(2 * np.pi * np.cumsum(f + f * 2.6 * np.exp(-m / .014)) / SR) * np.exp(-m / d)
    for r, a, q in ((3.1, 1, .5), (4.7, .7, .36), (7.3, .5, .25), (11.9, .35, .16), (17.1, .2, .1)): o += metal * a * np.sin(2 * np.pi * f * r * m + R.uniform(0, 6)) * np.exp(-m / (d * q))
    return o + dirt * band(noise(n), 700, 7500) * np.exp(-m / .018)
# 臂动起来：起步一声闷响，电机爬上去，气阀放气，停住时咔一下
n = int(SR * .95); x = np.arange(n) / SR; w = motor(n, 78, 128, 7, .45) * np.minimum(1, x / .05) * np.clip((.80 - x) / .10, 0, 1) * .55; add(w, hit(58, .05, .9, .25, .4), 0, .7); add(w, band(noise(int(SR * .4)), 2200, 9000) * env(int(SR * .4), .02, .09), .52, .35); save("servo", verb(w, .5, .16, 150, 5000), .72, .25)
# 压到位、锁死：两下，后一下更重
o = np.zeros(int(SR * 1.0)); add(o, hit(96, .035, .6, .8, .8), 0, .6); add(o, hit(47, .11, 1.5, .45, .6), .045, 1.2); save("clunk", verb(o, .8, .22, 90, 4500), .95, .3)
# 灯圈通电：继电器一声，变压器嗡地起来
o = np.zeros(int(SR * 1.6)); add(o, hit(150, .02, .5, .9, 1), 0, .7); n = int(SR * 1.5); x = np.arange(n) / SR; b = sum(a * np.sin(2 * np.pi * f * x) for f, a in ((50, 1), (100, .8), (150, .3), (200, .35), (300, .2))) * np.minimum(1, x / .18) * np.exp(-np.maximum(0, x - .3) / .35); add(o, drive(b) * .7, .02); add(o, band(noise(n), 3000, 9000) * np.exp(-x / .10) * .25, .03)
for i in range(14): add(o, ping(2100 + 60 * i, .006, .5), .05 + i * .034, .10)
save("power", verb(o, .8, .2, 100, 6000), .85, .4)
# 门架走过去：齿条一格格咬，底下是滚轮，高处是那条亮缝的吱吱声
n = int(SR * 1.78); x = np.arange(n) / SR; k = x / 1.78; w = motor(n, 62, 92, 5, .3) * .5; 
for i in range(36): add(w, hit(210 + 5 * (i % 4), .006, .2, .8, .5)[:int(SR * .05)], .02 + i * .0478, .34)
w += (np.sin(2 * np.pi * np.cumsum(1480 + 520 * k) / SR) * .5 + band(noise(n), 2600, 5200)) * .16 * (.6 + .4 * np.sin(2 * np.pi * 27 * x)) ; w *= np.minimum(1, x / .04) * np.clip((1.78 - x) / .08, 0, 1); save("gate", verb(w, .6, .16, 120, 7000), .72, .1)
# 刻字：钢印砸下去，烫过的铁皮嘶一声
o = np.zeros(int(SR * 1.5)); add(o, hit(40, .20, 1.9, .4, .9), 0, 1.5); add(o, hit(132, .05, .5, .9, .6), .012, .6); m = int(SR * .9); add(o, band(noise(m), 3200, 11000) * env(m, .03, .17), .06, .42); save("engrave", verb(drive(o * .8), 1.2, .26, 70, 5000), .97, .5)
# 贴过去：吸气一样往上卷
n = int(SR * .52); x = np.arange(n) / SR; k = x / .52; w = sum(band(noise(n), 160 * 2 ** i, 330 * 2 ** i) * np.clip(1 - np.abs(k - (.25 + i * .15)) / .26, 0, 1) for i in range(5)) * k ** 1.6; w += np.sin(2 * np.pi * np.cumsum(44 + 70 * k ** 2) / SR) * k ** 2 * .8; save("dive", w, .85, .03)
# 甩出来：短促一刀风，后面拖着重量
n = int(SR * .55); x = np.arange(n) / SR; k = x / .55; w = sum(band(noise(n), 2600 / 2 ** i, 5600 / 2 ** i) * np.clip(1 - np.abs(k - (.10 + i * .13)) / .17, 0, 1) for i in range(5)); w += np.sin(2 * np.pi * np.cumsum(120 * np.exp(-k * 1.6)) / SR) * np.exp(-k * 3) * .9; save("whip", verb(w, .5, .15), .85, .15)
# 停住：很低的一下
o = np.zeros(int(SR * 1.2)); add(o, hit(36, .22, 1.8, .14, .25), 0, 1.3); save("thud", verb(drive(o), 1.0, .22, 50, 2500), .95, .5)
# 主题图案转出来：棘轮由快到慢，最后一声亮的
o = np.zeros(int(SR * 2.0)); a = 0.0
for i in range(13): add(o, hit(330, .008, .25, .9, .5)[:int(SR * .06)], a, .4); a += .022 + .0052 * i
for i, f in enumerate((587, 880, 1175, 1760)): add(o, ping(f, .5, .55), .56 + i * .02, .5)
add(o, hit(62, .12, 1.2, .2, .3), .55, .8); save("crest", verb(o, 1.4, .3, 150, 8000), .85, .5)
