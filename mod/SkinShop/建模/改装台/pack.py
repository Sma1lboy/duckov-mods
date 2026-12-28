"""把烘好的灯层打成游戏能直接上传的包：python pack.py 烘焙目录 输出.bytes
包：DUCKSET1，然后一块块：名字、类型、宽、高、级数、原长、压缩长、数据（raw deflate）。
亮度除以本层的最大值存，倍数写进「数」里，游戏里乘回来。"""
import sys, os, json, struct, zlib, numpy as np, OpenEXR
from PIL import Image
from scipy.ndimage import uniform_filter, gaussian_filter, distance_transform_edt
D, OUT = sys.argv[1:3]; blocks = []; num = {}
def exr(n): return OpenEXR.File(os.path.join(D, n + '.exr')).channels()['RGBA'].pixels.astype(np.float32)
def fit(p, w, h):
    """缩到 w×h，线性空间里做，不会发暗。"""
    return np.stack([np.asarray(Image.fromarray(p[..., i]).resize((w, h), Image.LANCZOS)) for i in range(p.shape[2])], -1)
def srgb(x): x = np.clip(x, 0, 1); return np.where(x <= .0031308, x * 12.92, 1.055 * np.maximum(x, 1e-7) ** (1 / 2.4) - .055)
def put(name, kind, w, h, mips, raw): z = zlib.compressobj(9, zlib.DEFLATED, -15); c = z.compress(raw) + z.flush(); b = name.encode(); blocks.append(struct.pack('<i', len(b)) + b + struct.pack('<6i', kind, w, h, mips, len(raw), len(c)) + c); print(f'{name:10s} {w}x{h} {len(raw)/1e6:.1f} -> {len(c)/1e6:.1f} MB')
# ---- 贴图：和 JPEG 同一个路子（8×8 频率变换、量化），但系数按频率排好再压，游戏里自己在后台解（Kit.Unfold）。比存显卡格式小四五倍
from scipy.fft import dctn, idctn
ZZ = sorted(range(64), key=lambda i: (i // 8 + i % 8, i // 8 if (i // 8 + i % 8) % 2 else i % 8)); QY = np.array([16,11,10,16,24,40,51,61,12,12,14,19,26,58,60,55,14,13,16,24,40,57,69,56,14,17,22,29,51,87,80,62,18,22,37,56,68,109,103,77,24,35,55,64,81,104,113,92,49,64,78,87,103,121,120,101,72,92,95,98,112,100,103,99], np.float32); QC = np.array([17,18,24,47,99,99,99,99,18,21,26,66,99,99,99,99,24,26,56,99,99,99,99,99,47,66,99,99,99,99,99,99] + [99] * 32, np.float32)
def plane(p, q, table):
    """一个通道：返回量化后的系数流，和解回来的样子。"""
    h, w = p.shape; p = np.pad(p, ((0, -h % 8), (0, -w % 8)), 'edge'); H, W = p.shape; t = np.clip(np.round(table * (200 - 2 * q) / 100 if q >= 50 else table * 50 / q), 1, 255); b = p.reshape(H // 8, 8, W // 8, 8).transpose(0, 2, 1, 3).reshape(-1, 8, 8) - 128; c = np.round(dctn(b, axes=(1, 2), norm='ortho') / t.reshape(8, 8)).astype(np.int32); r = idctn(c * t.reshape(8, 8), axes=(1, 2), norm='ortho') + 128; back = r.reshape(H // 8, W // 8, 8, 8).transpose(0, 2, 1, 3).reshape(H, W)[:h, :w]
    c = c.reshape(-1, 64)[:, ZZ]; c[1:, 0] -= c[:-1, 0].copy(); f = c.T.ravel(); big = np.abs(f) > 126; small = np.where(big, 127, f).astype(np.int8); return t[ZZ].astype(np.uint8).tobytes() + struct.pack('<i', int(big.sum())) + f[big].astype(np.int16).tobytes() + small.tobytes(), back
def tex(name, p, top=None, q=86, mode='rgb'):
    """p 是线性的。mode：rgb；rgba；灰，只有明暗；罩，只有透明，颜色全白。上下翻过来，Unity 从下往上读。"""
    h, w = p.shape[:2]; assert w % 16 == 0 and h % 16 == 0, (name, w, h); c = p[..., :3]
    if top is None: top = max(float(np.percentile(c.max(-1), 99.93)), .02)
    if mode == 'rgba':      # 透明的地方也填上旁边的颜色，边上才不会发黑
        ok = p[..., 3] > .5; i = distance_transform_edt(~ok, return_distances=False, return_indices=True); f = c[tuple(i)]; f = gaussian_filter(f, (5, 5, 0)); c = np.where(ok[..., None], c, f)
    num[name] = top; e = (srgb(np.maximum(c, 0) / top) * 255)[::-1].astype(np.float32); al = p[..., 3][::-1] * 255 if p.shape[2] == 4 else None; half = lambda x: x.reshape(h // 2, 2, w // 2, 2).mean((1, 3)); raw = b''; Y = e @ np.array([.299, .587, .114], np.float32)
    if mode in ('rgb', 'rgba', '灰'): d, back = plane(Y, q, QY); raw += d; err = np.sqrt(((back - Y) ** 2).mean())
    if mode in ('rgb', 'rgba'):
        for k in ((e[..., 2] - Y) * .564 + 128, (e[..., 0] - Y) * .713 + 128): raw += plane(half(k), q - 4, QC)[0]
    if mode in ('rgba', '罩'): d, back = plane(al, 90, QY); raw += d; err = np.sqrt(((back - al) ** 2).mean()) if mode == '罩' else err
    put(name, {'灰': 5, 'rgb': 6, 'rgba': 7, '罩': 8}[mode], w, h, 0, raw); print(f'      误差 {err:.2f}/255')
GW, GH = 256, 144; TW, TH = 2560, 1440
def grid(z, gw, gh):
    """格点上的深度。取格点附近最近的那个面，边缘不会塌下去。"""
    h, w = z.shape; ys = np.linspace(0, h - 1, gh + 1).round().astype(int); xs = np.linspace(0, w - 1, gw + 1).round().astype(int); return z[np.ix_(ys, xs)][::-1].astype(np.float32)
z = np.minimum(exr('台_深')[..., 0], 6.0); put('台.深', 0, GW + 1, GH + 1, 1, grid(z, GW, GH).tobytes())
flat = None; base = {}
for k in ('冷', '灯圈', '顶灯', '平'): p = fit(exr('台_' + k)[..., :3], TW, TH); base[k] = p; tex('台.' + k, p if k != '平' else fit(p, 1600, 896), q=93 if k != '平' else 82)
# 每组灯照到台面各处有多亮（除掉台面自己的颜色），给印在台面上的字用
f = gaussian_filter(base['平'].mean(-1), 6)
for k in ('冷', '灯圈', '顶灯'): i = gaussian_filter(base[k], (6, 6, 0)) / np.maximum(f, .01)[..., None]; ys = np.linspace(0, TH - 1, GH + 1).astype(int); xs = np.linspace(0, TW - 1, GW + 1).astype(int); put('照.' + k, 0, GW + 1, GH + 1, 3, np.clip(i[np.ix_(ys, xs)][::-1], 0, 30).astype(np.float32).tobytes())
for n, t in (('ak103c', 238), ('m7c', 788), ('m14c', 787), ('stg77c', 654)):      # 枪在台面上的影子：有枪比没枪暗多少
    for k in ('冷', '灯圈', '顶灯'):
        a, b = exr(f'影_{n}_{k}')[..., :3].mean(-1), exr(f'影_无_{k}')[..., :3].mean(-1); e = max(np.percentile(b, 50) * .15, 1e-4); r = np.clip((gaussian_filter(a, 1.0) + e) / (gaussian_filter(b, 1.0) + e), 0, 1); h, w = r.shape; ys = np.linspace(0, h - 1, GH + 1).round().astype(int); xs = np.linspace(0, w - 1, GW + 1).round().astype(int); put(f'影.{t}.{k}', 2, GW + 1, GH + 1, 1, (r[np.ix_(ys, xs)][::-1] * 255).round().astype(np.uint8).tobytes())
for g in ('臂A', '臂B'):
    z = exr(g + '_深'); m = z[..., 3] > .5; i = distance_transform_edt(~m, return_distances=False, return_indices=True); zz = z[..., 0][tuple(i)]; h, w = zz.shape; gw, gh = 40, max(8, round(40 * h / w)); put(g + '.深', 0, gw + 1, gh + 1, 1, grid(zz, gw, gh).tobytes())
    W4, H4 = w // 16 * 16, h // 16 * 16
    for k in ('冷', '灯圈', '顶灯') + (('灯条',) if g == '臂B' else ()):
        p = fit(exr(g + '_' + k), W4, H4); a = np.clip(p[..., 3:], 0, 1); c = np.where(a > 1e-3, p[..., :3] / np.maximum(a, 1e-3), 0); ii = distance_transform_edt(a[..., 0] < .5, return_distances=False, return_indices=True); c = np.where(a > .5, c, c[tuple(ii)])
        if k == '灯条': v = np.maximum(c.max(-1, keepdims=True), 1e-4); c = c * (1.8 * (1 - np.exp(-v / 1.8)) / v)      # 灯芯收一收，乘上颜色不冲顶，横梁和立柱才是同一个橙、同一个蓝；照到旁边的光几乎不变
        tex(g + '.' + k, np.concatenate([c, a], -1).astype(np.float32), mode='rgba')
c = np.load(os.path.join(D, '字.npy')); tex('字', c, 1.0, mode='罩'); num['字'] = json.load(open(os.path.join(D, '字.json')))
def straight(n, w, h): p = fit(exr(n), w, h); a = np.clip(p[..., 3:], 0, 1); return np.concatenate([np.where(a > 1e-3, p[..., :3] / np.maximum(a, 1e-3), 0), a], -1).astype(np.float32)
for n in ('storm', 'amber', 'xray'):
    
    if os.path.exists(os.path.join(D, f'幕_{n}_后_白.exr')):      # 新的分层布景
        for lay, w, h in (('后', 1280, 720), ('前', 1600, 896), ('粒', 1024, 512)):
            a = exr(f'幕_{n}_{lay}_白'); b = exr(f'幕_{n}_{lay}_彩')[..., :3].mean(-1, keepdims=True); b = fit(b * (np.clip(a[..., 3:], 0, 1) if lay == '粒' else 1), w, h); tex(f'幕_{n}_{lay}_彩', np.repeat(b, 3, 2), float(np.percentile(b[b > .01], 99.6)), mode='灰'); tex(f'幕_{n}_{lay}_白', fit(a[..., :3], w, h) if lay == '后' else straight(f'幕_{n}_{lay}_白', w, h), None if lay == '后' else float(np.percentile(a[..., :3][a[..., 3] > .5], 99.5)), mode='rgb' if lay == '后' else 'rgba')
        t = np.load(os.path.join(D, f'题_{n}.npy')); t = fit(t, t.shape[1] // 16 * 16, t.shape[0] // 16 * 16); al = np.clip(t[..., 3:], 0, 1); g = np.repeat(np.clip(t[..., :1], 0, 1.4), 3, 2); tex(f'题_{n}_白', np.concatenate([g, al], -1), 1.2, mode='rgba'); tex(f'题_{n}_彩', np.concatenate([g * 0 + 1, al * np.clip(t[..., 1:2], 0, 1)], -1), 1.0, mode='罩')
    else: tex('景_' + n, fit(exr('景_' + n)[..., :3], 1280, 720))
    for r in ('外', '里'):
        for k in ('金', '晶'): x = straight(f'章_{n}_{r}_{k}', 768, 768); tex(f'章_{n}_{r}_{k}', x, min(1.0, max(.25, float(np.percentile(x[..., :3][x[..., 3] > .5], 99))) if (x[..., 3] > .5).any() else 1.0), mode='rgba')
num.update({'视角': 32.0, '仰角': 43.0, '距离': 1.80, '看': [0, -.015, 0], '台幅': 1.22, '臂幅': 1.75, '臂A框': [.430, .570, .45, 1.0], '臂B框': [.460, .545, .32, 1.0]})
j = json.dumps(num, ensure_ascii=False).encode(); put('数', 3, 0, 0, 0, j)
with open(OUT, 'wb') as o: o.write(b'DUCKSET1' + struct.pack('<i', len(blocks))); [o.write(b) for b in blocks]
print('共', os.path.getsize(OUT) / 1e6, 'MB')
