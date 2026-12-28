"""每款自己的标题字：笔画自己画在 100×100 的格子里，不用任何字体。python 题.py 款 输出.npy [看图.png]
雷暴棱镜：每一笔像一根切好的晶条，中间起脊；四个字被同一刀斜切开，下半边错开一点，像隔着棱镜看。"""
import sys, numpy as np
from PIL import Image, ImageDraw
from scipy.ndimage import distance_transform_edt, gaussian_filter
Z = {
'雷': ['18,8 82,8', '9,37 12,22 90,22 87,35', '50,8 50,47', '23,30 39,33', '23,41 39,44', '61,33 77,30', '61,44 77,41', '20,55 80,55 80,94 20,94 20,55', '20,74 80,74', '50,55 50,94'],
'暴': ['28,5 72,5 72,29 28,29 28,5', '28,17 72,17', '16,39 84,39', '37,30 37,51', '63,30 63,51', '5,51 95,51', '35,52 6,73', '65,52 94,73', '50,58 50,96 41,90', '25,66 38,75', '16,94 42,79', '76,64 61,75', '59,79 84,94'],
'棱': ['3,28 42,28', '23,3 23,97', '22,31 3,64', '25,38 40,55', '53,14 91,14', '72,3 72,29', '47,29 98,29', '64,34 47,49', '79,34 95,47', '64,46 45,71', '61,57 87,57 74,80 44,96', '56,67 74,84 98,96'],
'镜': ['21,3 3,30', '17,17 39,17', '10,34 37,34', '5,51 39,51', '23,34 23,91 41,78', '70,1 73,10', '49,14 95,14', '58,18 62,28', '85,18 81,28', '44,32 99,32', '54,41 89,41 89,67 54,67 54,41', '54,54 89,54', '64,68 57,84 43,97', '78,68 78,93 98,93 98,81'],
'琥': ['4,12 37,12', '6,43 35,43', '20,12 20,78', '2,82 38,74', '71,1 71,19', '71,9 92,9', '49,21 99,21 95,33', '49,21 48,60 38,96', '59,38 90,33', '73,27 73,48 94,48', '62,63 60,81 52,97', '62,63 83,63 83,90 101,90 101,77'],
'珀': ['4,12 37,12', '6,43 35,43', '20,12 20,78', '2,82 38,74', '73,2 65,19', '53,21 92,21 92,92 53,92 53,21', '53,56 92,56'],
'透': ['80,4 50,12', '40,25 95,25', '67,11 67,45', '64,27 42,45', '70,27 95,43', '48,51 85,51 79,64 95,64 91,86 80,82', '62,51 58,68 42,84', '11,7 22,20', '4,37 22,37 22,72 5,91', '17,79 40,93 99,94'],
'视': ['18,2 28,13', '5,25 39,25 4,62', '22,45 22,97', '29,51 41,65', '52,8 90,8 90,62', '52,8 52,62', '71,22 70,60 45,96', '77,58 77,92 98,92 98,79']}
def rounds(word, u, wide, gap, drip=False):
    """圆头圆角的笔画，拐弯磨圆。drip：几笔末梢挂一滴蜜。"""
    n = len(word); W = int((n * 100 + (n - 1) * gap + 30) * u); H = int(140 * u); im = Image.new('L', (W, H), 0); d = ImageDraw.Draw(im); w = wide * u; rnd = np.random.default_rng(4)
    for i, ch in enumerate(word):
        for s in Z[ch]:
            P = np.array([[float(v) for v in p.split(',')] for p in s.split()]); shut = (P[0] == P[-1]).all()
            for _ in range(3):      # 削角，直线段还是直的
                Q = [P[0]] if not shut else []
                for j in range(len(P) - 1): t = min(.25, 5 / max(np.hypot(*(P[j + 1] - P[j])), 1)); Q += [P[j] + (P[j + 1] - P[j]) * t, P[j + 1] - (P[j + 1] - P[j]) * t]
                P = np.array(Q + ([P[-1]] if not shut else [Q[0]]))
            q = [((x + 15 + i * (100 + gap)) * u, (y + 13) * u) for x, y in P]; d.line(q, fill=255, width=int(w), joint='curve')
            for x, y in q: d.ellipse([x - w / 2, y - w / 2, x + w / 2, y + w / 2], fill=255)
    a = np.asarray(im)
    if drip:
        for x0 in (.115, .30, .62, .845):
            x = int(x0 * W); col = np.where(a[:, x] > 128)[0]
            if len(col): y = col.max(); L = rnd.uniform(5, 13) * u; r = rnd.uniform(3.0, 4.2) * u; d.polygon([(x - r * 1.5, y - 2 * u), (x + r * 1.5, y - 2 * u), (x + r * .38, y + L * .55), (x + r * .5, y + L), (x - r * .5, y + L), (x - r * .38, y + L * .55)], fill=255); d.ellipse([x - r, y + L - r * .6, x + r, y + L + r * 1.7], fill=255)
    return np.asarray(im).astype(np.float32) / 255
def honeyed(a, u, wide):
    """蜜：圆鼓鼓的面，上沿一道亮高光，厚处色深，里面有气泡。"""
    H, W = a.shape; e = distance_transform_edt(a > .5); R = wide * u / 2; h = np.sqrt(np.maximum(0, 1 - (1 - np.minimum(e / R, 1)) ** 2)) * R; h = gaussian_filter(h, .5 * u); gy, gx = np.gradient(h); nz = np.full_like(gx, .75); l = np.sqrt(gx * gx + gy * gy + nz * nz); n = np.stack([-gx, gy, nz], -1) / l[..., None]; yy, xx = np.mgrid[:H, :W]
    dot = lambda x, y, z: np.clip((n * (np.array([x, y, z]) / np.sqrt(x * x + y * y + z * z))).sum(-1), 0, 1); r = 2 * n[..., 2:3] * n - np.array([0, 0, 1]); box = lambda x, y, z, p: np.clip((r * (np.array([x, y, z]) / np.sqrt(x * x + y * y + z * z))).sum(-1), 0, 1) ** p; rnd = np.random.default_rng(9); bub = np.zeros((H, W), np.float32); ys, xs = np.where(e > R * .45)
    for k in rnd.integers(0, len(ys), 90): q = rnd.uniform(.35, 1.1) * u; y, x = ys[k], xs[k]; m = int(q * 2); Y, X = np.mgrid[-m:m + 1, -m:m + 1]; g = np.exp(-((np.hypot(X, Y) - q) / (.22 * u)) ** 2); y0, x0 = max(0, y - m), max(0, x - m); s = bub[y0:y + m + 1, x0:x + m + 1]; s[:] = np.maximum(s, g[:s.shape[0], :s.shape[1]])
    flow = gaussian_filter(rnd.standard_normal((H // 8 + 1, W // 8 + 1)), (3, 10)); flow = np.asarray(Image.fromarray((flow / flow.std()).astype(np.float32)).resize((W, H), Image.BICUBIC)); white = .10 + .16 * dot(-.3, .8, .5) + 1.5 * box(-.35, .85, .45, 26) + .5 * box(.5, -.7, .5, 18) + .35 * bub; tone = .30 + .42 * dot(.2, -.75, .5) + .14 * np.clip(flow, -1, 1) + .25 * (1 - np.minimum(e / R, 1)); return white, tone, a
def bones(a, u, wide, core):
    """X 光：半透明的管壁，边上亮，中间一根实的骨。"""
    e = distance_transform_edt(a > .5) / u; rim = np.exp(-(e / 1.0) ** 2); c = gaussian_filter(core, .35 * u); body = np.clip(.20 + .10 * np.sin(np.mgrid[:a.shape[0], :a.shape[1]][0] / u * 1.6) ** 8 + .85 * rim + 1.1 * c, 0, 1); return .12 + 1.0 * c + .55 * rim, .55 + .25 * c, a * body
def draw(word, u, wide, gap, cut):
    """笔画画成平头斜切的晶条。返回遮罩。横略细，竖略粗。"""
    n = len(word); W = int((n * 100 + (n - 1) * gap + 30) * u); H = int(128 * u); im = Image.new('L', (W, H), 0); d = ImageDraw.Draw(im)
    for i, ch in enumerate(word):
        ox, oy = 15 + i * (100 + gap), 13
        for s in Z[ch]:
            P = np.array([[float(v) for v in p.split(',')] for p in s.split()]); shut = (P[0] == P[-1]).all(); k = len(P) - 1
            for j in range(k):
                a, b = P[j], P[j + 1]; t = (b - a) / np.hypot(*(b - a)); m = np.array([-t[1], t[0]]); flat = abs(t[1]) < .25; w = wide * (.80 if flat else 1.0) / 2 * (.86 if ch in '暴镜' else 1); ea = w if j or shut else w * .25; eb = w if j < k - 1 or shut else w * .25
                sa = 0 if j or shut else w * .8; sb = 0 if j < k - 1 or shut else w * .8      # 起笔收笔斜着切
                q = [a - t * (ea + sa) + m * w, a - t * (ea - sa) - m * w, b + t * (eb + sb) - m * w, b + t * (eb - sb) + m * w]; d.polygon([((x + ox) * u, (y + oy) * u) for x, y in q], fill=255)
    a = np.asarray(im).astype(np.float32) / 255
    if cut:      # 一刀：从左下到右上，切口留缝，下半边往右错开
        yy, xx = np.mgrid[:H, :W]; line = (.70 - .42 * xx / W) * H; up = yy < line - 1.1 * u; dn = yy > line + 1.1 * u; sh = int(2.6 * u); b = np.roll(a, sh, 1); a = np.where(up, a, 0) + np.where(dn, b, 0)
    return a
def carve(a, u, ridge):
    """遮罩变成起脊的浮雕，再打光。返回 白、彩 两层和透明。"""
    e = distance_transform_edt(a > .5); h = np.minimum(e, ridge * u); h = gaussian_filter(h, .35 * u); gy, gx = np.gradient(h); nz = np.full_like(gx, .85); l = np.sqrt(gx * gx + gy * gy + nz * nz); n = np.stack([gx, -gy, nz], -1) / l[..., None] * np.array([-1, -1, 1]); H, W = a.shape; yy, xx = np.mgrid[:H, :W]
    dot = lambda x, y, z: np.clip((n * (np.array([x, y, z]) / np.sqrt(x * x + y * y + z * z))).sum(-1), 0, 1); r = 2 * n[..., 2:3] * n - np.array([0, 0, 1]); box = lambda x, y, z, p: np.clip((r * (np.array([x, y, z]) / np.sqrt(x * x + y * y + z * z))).sum(-1), 0, 1) ** p
    streak = np.sin((xx * .9 + yy * .5) / (9 * u)) * .5 + .5; streak = gaussian_filter((streak > .62).astype(np.float32), .5 * u); low = yy / H
    white = .16 + .55 * dot(-.5, .75, .5) + 1.1 * box(-.6, .7, .4, 10) + .10 * streak * (.4 + dot(-.4, .6, .5)); tone = .10 + .60 * dot(.55, -.65, .45) + .9 * box(.7, -.5, .4, 7) + .35 * low * (1 - e / max(e.max(), 1)) + .10 * streak
    return white, tone
def make(who, scale=4.0, ss=3):
    u = scale * ss
    if who == 'storm': a = draw('雷暴棱镜', u, 11.4, 10, True); w, t = carve(a, u, 5.6)
    elif who == 'amber': w, t, a = honeyed(rounds('琥珀', u, 9.4, 20, True), u, 9.4)
    else: w, t, a = bones(rounds('透视', u, 11.5, 16), u, 11.5, rounds('透视', u, 2.6, 16))
    H, W = a.shape; f = lambda x: np.asarray(Image.fromarray(x.astype(np.float32)).resize((W // ss // 4 * 4, H // ss // 4 * 4), Image.BOX)); al = f(a); return np.stack([f(w * a) / np.maximum(al, 1e-3), f(t * a) / np.maximum(al, 1e-3), np.zeros_like(al), al], -1)
if __name__ == '__main__':
    o = make(sys.argv[1]); np.save(sys.argv[2], o.astype(np.float32)); print(o.shape)
    if len(sys.argv) > 3:
        rows = []
        for c in ((.55, .8, 1), (1, .68, .2), (1, .25, .35)): bg = np.full((*o.shape[:2], 3), .012); x = o[..., :1] * np.array([.95, .97, 1]) + o[..., 1:2] * np.array(c); rows.append(bg * (1 - o[..., 3:]) + x * o[..., 3:])
        x = np.clip(np.concatenate(rows, 0), 0, None); x = x / (1 + x * .25); Image.fromarray((np.clip(x, 0, 1) ** (1 / 2.2) * 255).astype('u1')).save(sys.argv[3])
