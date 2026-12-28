"""M14 木托的钻窗：枪托两扇、前护木三扇，都是往前斜的四边形。每扇 = 一圈金属边、深色底、两三层碎片、一块鼓起的玻璃，全部贴着木头的弧面走。
运行：m14.py 后面加 save|bake [lod] 钻窗，只写一个 shell_stock，游戏里替换掉整木的那个。"""
from gunkit import *
import gunkit, crystal
from crystal import shards
R_ = lambda *p, r=.010: rnd(list(p), r, 5)
# 窗的轮廓 (z, y)，逆时针。斜度都一样，看着是一个系列
WINS = [R_((-.2850, -.0700), (-.2050, -.0470), (-.1840, .0560), (-.2640, .0560), r=.012), R_((-.1880, -.0340), (-.1360, -.0190), (-.1160, .0540), (-.1670, .0550), r=.011)] + [R_((z, y0), (z + .0800, y0 + .0060), (z + .0950, .1090), (z + .0150, .1090), r=.009) for z, y0 in ((.4000, .0700), (.5130, .0760), (.6260, .0820))]
def side(section):
    """木头侧面在 (z, y) 处的半宽。"""
    memo = {}
    def X(z, y):
        k = round(z, 3); p = memo.get(k)
        if p is None: p = memo[k] = sorted((yy, x) for x, yy in section(z, 0, 48) if x > 0)
        if y <= p[0][0]: return p[0][1]
        for (a, u), (b, v) in zip(p, p[1:]):
            if y <= b: return u + (v - u) * (y - a) / max(1e-6, b - a)
        return p[-1][1]
    return X
def fine_(p, step=.006):
    """把长边分细，弯面上才贴得住。"""
    if LOD: step *= 2.6
    out = []
    for a, b in zip(p, p[1:] + p[:1]):
        n = max(1, int(math.dist(a, b) / step)); out += [(a[0] + (b[0] - a[0]) * i / n, a[1] + (b[1] - a[1]) * i / n) for i in range(n)]
    return out
def inset(p, d):
    """往里缩一圈。"""
    out = []
    for i in range(len(p)):
        a, b, c = (Vector(p[(i + k) % len(p)]) for k in (-1, 0, 1)); t = ((b - a).normalized() + (c - b).normalized()).normalized(); out.append(tuple(b + Vector((-t.y, t.x)) * d))
    return out
def open_(wood, section):
    X = side(section)
    for p in WINS:
        lo = min(X(z, y) for z, y in p)
        for sx in (1, -1): wood = cut(wood, prof(inset(p, .0004), *sorted((sx * (lo - .0120), sx * .06)), "dark"))
    return wood
def ring(p, X, sx, levels, zone):
    """沿轮廓走一圈的边。levels = [(缩进, 高出木面)…]，围成截面。"""
    q = fine_(p); vs = []
    for d, h in levels: vs += [B(z, y, sx * (X(z0, y0) + h)) for (z, y), (z0, y0) in zip(inset(q, d), q)]
    n, m = len(q), len(levels); return mesh("ring", vs, [[j * n + i, j * n + (i + 1) % n, (j + 1) % m * n + (i + 1) % n, (j + 1) % m * n + i] for j in range(m) for i in range(n)], zone)
def pane(p, X, sx, d, high, zone):
    """玻璃：从边往中间一圈圈收，中间鼓起。"""
    q = inset(fine_(p, .008), d); cz, cy = (sum(v[k] for v in q) / len(q) for k in (0, 1)); ks = (1, .82, .5) if not LOD else (1, .6); vs, n = [], len(q)
    for k in ks: vs += [B(z, y, sx * (X(z, y) + high * (1 - k ** 2.2))) for z, y in ((cz + (z - cz) * k, cy + (y - cy) * k) for z, y in q)]
    vs.append(B(cz, cy, sx * (X(cz, cy) + high))); m = len(ks); o = mesh("pane", vs, [[j * n + i, j * n + (i + 1) % n, (j + 1) * n + (i + 1) % n, (j + 1) * n + i] for j in range(m - 1) for i in range(n)] + [[(m - 1) * n + i, (m - 1) * n + (i + 1) % n, m * n] for i in range(n)], zone)
    bm = bmesh.new(); bm.from_mesh(o.data)
    for f in bm.faces:
        f.smooth = True
        if f.normal.y * -sx < 0: f.normal_flip()       # 单面材质，朝外
    bm.to_mesh(o.data); bm.free(); return o
def inside(p, z, y):
    c = False
    for (a, b), (u, v) in zip(p, p[1:] + p[:1]):
        if (b > y) != (v > y) and z < (u - a) * (y - b) / (v - b) + a: c = not c
    return c
def fill(section):
    kit.LITE = LOD
    X, out = side(section), []
    for i, p in enumerate(WINS):
        z0, z1 = min(q[0] for q in p), max(q[0] for q in p); y0, y1 = min(q[1] for q in p), max(q[1] for q in p); big = inset(p, -.0030)
        for sx in (1, -1):
            def S(a, b, sx=sx):
                z, y, e = z0 + a, y0 + b, .002; n = Vector((-(X(z + e, y) - X(z - e, y)) / (2 * e), -(X(z, y + e) - X(z, y - e)) / (2 * e), 1)).normalized(); return B(z, y, sx * X(z, y)), Vector((n.x, -sx * n.z, n.y))
            hole = lambda z, y, x, big=big: not inside(big, z, y); W, H, s = z1 - z0, y1 - y0, 40 + i * 7 + (sx > 0)
            out += [shards(S, W, H, s, .0085, lo=4e-5, hi=1.0e-3, hole=hole)] + ([] if LOD else [shards(S, W, H, s + 11, .0056, lo=5e-5, hi=5e-4, keep=.16, tilt=22, hole=hole), shards(S, W, H, s + 23, .0032, lo=1.2e-4, hi=9e-4, keep=.16, tilt=12, zone="flake", line=.6, hole=hole)])
            out.append(ring(p, X, sx, [(-.0016, -.0010), (-.0014, .0011), (.0004, .0017), (.0019, .0010), (.0021, -.0110), (.0004, -.0110)] if not LOD else [(-.0016, -.0010), (0, .0016), (.0020, .0008), (.0020, -.0100)], "trim"))
            for f in out[-1].data.polygons: f.use_smooth = True
            out.append(pane(p, X, sx, .0016, .0016, "glass"))
    return out
def save(part):
    import export
    if MODE == "save":
        import bpy as b; [o for o in part.obs]; gunkit.export.join(part); return b.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, "m14w" + ("_lod" if LOD else "") + ".blend"), compress=True)
    os.makedirs(OUT, exist_ok=True); o = export.join(part)
    if not o.data.uv_layers: o.data.uv_layers.new(name="uv")
    o.data.uv_layers.active_index = 0; export.write([part], [o], OUT, "m14w" + ("_lod" if LOD else "")); o.data.calc_loop_triangles(); print("TOTAL", len(o.data.loop_triangles))
