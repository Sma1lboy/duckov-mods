"""钻面做法：深色机件在最里面，中间两层大小悬殊的碎片，外面一层光滑的透明壳。只含护木和弹匣，试样用。"""
import random
from kit import *
import kit
NEW = ["shard", "flake", "glass", "smoke", "brass", "rim", "edge", "polyedge", "glassb"]      # glassb：优品会换成金属盖板的那几块玻璃
def zones():
    for n in NEW:
        if n not in kit.ZONES: kit.ZONES.append(n); bpy.data.materials.new(n)
def area(p): return abs(sum(p[i][0] * p[(i + 1) % len(p)][1] - p[(i + 1) % len(p)][0] * p[i][1] for i in range(len(p)))) / 2
def split(p, R):
    """用一条斜线把多边形切成两半。切线多半沿长边，容易出长条。"""
    cx, cy = [sum(q[k] for q in p) / len(p) for k in (0, 1)]; w = max(q[0] for q in p) - min(q[0] for q in p); h = max(q[1] for q in p) - min(q[1] for q in p)
    a = R.uniform(0, math.pi); cx += R.uniform(-.3, .3) * w; cy += R.uniform(-.3, .3) * h; nx, ny = math.cos(a), math.sin(a); d = [(q[0] - cx) * nx + (q[1] - cy) * ny for q in p]; A, B_ = [], []
    for i in range(len(p)):
        j = (i + 1) % len(p); (A if d[i] >= 0 else B_).append(p[i])
        if d[i] * d[j] < 0: t = d[i] / (d[i] - d[j]); m = (p[i][0] + (p[j][0] - p[i][0]) * t, p[i][1] + (p[j][1] - p[i][1]) * t); A.append(m); B_.append(m)
    return A, B_
def cells(W, H, R, lo, hi):
    """不规则切分：每块的目标面积在 lo 到 hi 之间按对数随机，所以大片夹着碎片。"""
    out, todo = [], [[(0, 0), (W, 0), (W, H), (0, H)]]
    while todo:
        p = todo.pop()
        if len(p) < 3 or area(p) < lo * .5: 
            if len(p) >= 3 and area(p) > lo * .12: out.append(p)
            continue
        if area(p) < math.exp(R.uniform(math.log(lo), math.log(hi))) : out.append(p); continue
        todo += [q for q in split(p, R) if len(q) >= 3]
    return out
ROWS = 8     # 色带贴图的行：0 白 1 白到浅灰 2 浅灰到中灰 3 深灰 4 白带彩边 5 亮棱 6 冷白 7 透明叠片
def shards(S, W, H, seed, depth, lo=2.5e-5, hi=1.2e-3, keep=1, tilt=17, zone="shard", line=.9, fire=.5, hole=None):
    """一层碎片。S(a, b) 给出壳面上的点和朝外的方向，depth 是往里缩多少。
    相邻碎片共用边界，拼起来没有缝。每片只有一个反光方向、一个颜色，所以是平的，转动时整片翻明暗；
    片边一圈细棱线各自朝不同方向，有的亮有的暗；少数几片沿最长的边带一条细色散。"""
    if kit.LITE: lo, hi, line = lo * 6, hi * 2.5, 0
    R = random.Random(seed); vs, fs, uv, nor = [], [], [], []
    def at(q, d=0): P, N = S(q[0], q[1]); return P - N * (depth + d)
    for p in cells(W, H, R, lo, hi):
        if R.random() > keep: continue
        c = [sum(q[k] for q in p) / len(p) for k in (0, 1)]; w, N = S(*c)
        if hole and hole(w.x, w.z, -w.y): continue
        e = 1e-3; U = (S(c[0] + e, c[1])[0] - S(c[0] - e, c[1])[0]).normalized(); V = N.cross(U).normalized(); size = math.sqrt(area(p)); n = len(p); r = R.random()
        def lean(d): return (N + U * math.tan(math.radians(R.gauss(0, d))) + V * math.tan(math.radians(R.gauss(0, d)))).normalized()
        m = lean(tilt); row = 7 if zone == "flake" else 0 if r < .36 else 6 if r < .58 else 1 if r < .72 else 2 if r < .80 else 3; one = (.5, (row + .5) / ROWS); edge = R.random() < line and size > .004; k = max(.6, 1 - .0009 / max(size * .5, 1e-4)) if edge else 1
        inn = [(c[0] + (q[0] - c[0]) * k, c[1] + (q[1] - c[1]) * k) for q in p]; i0 = len(vs); vs.append(at(c)); vs += [at(q) for q in inn]
        for i in range(n): j = (i + 1) % n; fs.append([i0, i0 + 1 + i, i0 + 1 + j]); uv.append([one] * 3); nor.append(m)
        if edge:
            i1 = len(vs); vs += [at(q) for q in p]
            for i in range(n): j = (i + 1) % n; fs.append([i0 + 1 + i, i1 + i, i1 + j, i0 + 1 + j]); uv.append([(.5, 5.5 / ROWS)] * 4); nor.append(lean(26))
        if zone == "shard" and size > .007 and R.random() < fire:
            i = max(range(n), key=lambda i: math.dist(inn[i], inn[(i + 1) % n])); a, b = inn[i], inn[(i + 1) % n]; f = min(.45, .0021 / max(1e-4, size * .5)); q = [a, b, (b[0] + (c[0] - b[0]) * f, b[1] + (c[1] - b[1]) * f), (a[0] + (c[0] - a[0]) * f, a[1] + (c[1] - a[1]) * f)]
            i2 = len(vs); vs += [at(x, -.00025) for x in q]; y = 4.5 / ROWS; fs.append([i2, i2 + 1, i2 + 2, i2 + 3]); uv.append([(.03, y), (.03, y), (.97, y), (.97, y)]); nor.append(lean(20))
    # 正面一律朝外
    for f, q, m in zip(fs, uv, nor):
        a, b, c = (vs[f[k]] for k in (0, 1, 2))
        if (b - a).cross(c - a).dot(m) < 0: f.reverse(); q.reverse()
    me = bpy.data.meshes.new("shards"); me.from_pydata([tuple(v) for v in vs], [], fs); l = me.uv_layers.new(name="uv"); cn = []
    for poly, q, m in zip(me.polygons, uv, nor):
        poly.use_smooth = True
        for li, c in zip(poly.loop_indices, q): l.uv[li].vector = c; cn.append(tuple(m))
    for n in kit.ZONES: me.materials.append(bpy.data.materials[n])
    for poly in me.polygons: poly.material_index = kit.ZONES.index(zone)
    me.normals_split_custom_set(cn); o = bpy.data.objects.new("shards", me); bpy.context.collection.objects.link(o); return o
def layers(S, W, H, seed, deep=(.0100, .0066, .0038), hole=None):
    """底层严丝合缝，中间浮几片不透明的，最上面几片半透明的。"""
    if kit.LITE: return [shards(S, W, H, seed, deep[0], hole=hole)]
    return [shards(S, W, H, seed, deep[0], hole=hole), shards(S, W, H, seed + 11, deep[1], lo=4e-5, hi=6e-4, keep=.13, tilt=22, hole=hole), shards(S, W, H, seed + 23, deep[2], lo=1.2e-4, hi=1.2e-3, keep=.15, tilt=12, zone="flake", line=.6, hole=hole)]
def surf(path, z0):
    """由截面折线 path[(x,y)…] 和起点 z0 得到壳面：a 沿枪身，b 沿截面弧长。"""
    P = [Vector(p) for p in path]; L = [0]
    for i in range(1, len(P)): L.append(L[-1] + (P[i] - P[i - 1]).length)
    def S(a, b):
        b = min(max(b, 0), L[-1] - 1e-6); i = max(k for k in range(len(P) - 1) if L[k] <= b); d = (P[i + 1] - P[i]).normalized(); q = P[i] + d * (b - L[i]); n = Vector((-d.y, d.x)); n = n if n.dot(q - Vector((0, (min(p.y for p in P) + max(p.y for p in P)) / 2))) > 0 else -n; return B(z0 + a, q.y, q.x), Vector((0, -n.x, n.y))
    return S, L[-1]
def smooth(o):
    bm = bmesh.new(); bm.from_mesh(o.data); bmesh.ops.delete(bm, geom=[f for f in bm.faces if len(f.verts) > 8], context='FACES_ONLY'); bm.to_mesh(o.data); bm.free()      # 两头的盖子不要，那是一块平白的面
    for p in o.data.polygons: p.use_smooth = True
    m = o.modifiers.new("b", 'BEVEL'); m.width = .003; m.segments = 4; m.limit_method = 'ANGLE'; m.angle_limit = math.radians(38); m.harden_normals = True; m.use_clamp_overlap = True; bake(o); return o
def lens(o, k=.13):
    """法线沿枪身方向微微外张，像吹出来的玻璃：灯条会弯，会收尾，不是一根通长的直线。外形不变。"""
    me = o.data; xs = [v.co.x for v in me.vertices]; a, b = min(xs), max(xs); out = []
    for i, l in enumerate(me.loops):
        n = Vector(me.corner_normals[i].vector); t = (me.vertices[l.vertex_index].co.x - a) / (b - a) * 2 - 1
        if abs(n.x) < .5: n = (n + Vector((k * t * abs(t) ** .5, 0, .10 * t * t))).normalized()
        out.append(tuple(n))
    me.normals_split_custom_set(out); return o
def rrect(w, y0, y1, r, n=7, bulge=0):
    """圆角矩形截面，从左下角起顺时针走一圈。bulge 让侧面微微鼓出来，玻璃上的灯条才会滑动。"""
    out = []
    for cx, cy, a0 in ((-w + r, y0 + r, 270), (-w + r, y1 - r, 180), (w - r, y1 - r, 90), (w - r, y0 + r, 0)):
        for i in range(n + 1): a = math.radians(a0 - 90 * i / n); out.append((cx + r * math.cos(a), cy + r * math.sin(a)))
        if bulge and a0 in (180 + 90, 90):      # 侧面中段加几个点
            sx = -1 if a0 == 270 else 1
            for k in range(1, 6): t = k / 6; y = (y0 + r) + (y1 - y0 - 2 * r) * (t if sx < 0 else 1 - t); out.append((sx * (w + bulge * math.sin(math.pi * t)), y))
    return out
def crown(p, y0, y1, bulge):
    """拱形截面的直壁也微微鼓出。"""
    return [(x + math.copysign(bulge * math.sin(math.pi * min(1, max(0, (y - y0) / (y1 - y0)))), x), y) for x, y in p]
def marks(z0, y0, sx, x, W):
    """浮在玻璃面上的刻度和一道小闪电，自己的图案。"""
    P = lambda pts: prof(pts, *sorted((sx * x, sx * (x + .0004))), "dark"); out = []
    for i in range(int(W / .0045)): h = .0042 if i % 5 == 0 else .0022; z = z0 + i * .0045; out.append(P([(z, y0), (z + .0006, y0), (z + .0006, y0 + h), (z, y0 + h)]))
    return out
def boltmark(z, y, sx, x, k=1): return prof([(z + a * k, y + b * k) for a, b in ((.0, .0), (.0052, .0075), (.0022, .0075), (.0058, .0150), (.0, .0060), (.0030, .0060))], *sorted((sx * x, sx * (x + .0004))), "dark")
