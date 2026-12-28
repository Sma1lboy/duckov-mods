"""M7、M14 共用的小工具，接在 kit.py 上：圆角轮廓、批量挖孔、看不到的里侧不倒角、弹簧、钢丝、螺丝。命令行带 lod 时自动出简化版。"""
import sys, os
from kit import *
import kit, export
ARGS = sys.argv[sys.argv.index("--") + 1:]; OUT, MODE = ARGS[0], ARGS[1]; LOD = "lod" in ARGS
reset()
try: import crystal; crystal.zones()                       # 分区 7–12 和皮肤那边同一套编号
except ImportError:
    for n in ("shard", "flake", "glass", "smoke", "brass", "rim"): kit.ZONES.append(n); bpy.data.materials.new(n)
RELIC = "皮肤" in ARGS      # 皮肤用的几个分区：琥珀、金箔、气泡、铭文、虹边、宝石轴眼；棱边单独分区
if RELIC:
    for n in ("amber", "foil", "bubble", "mark", "holo", "jewel", "cloud"): kit.ZONES.append(n); bpy.data.materials.new(n)
    kit.EDGE = True
export.COL.update({n: (.8, .62, .3, 1) for n in kit.ZONES[7:]})
at = lambda f, *p: [f(*q) for q in p]

# ---- 小工具 ----
_bevel = kit.bevel
def bevel(o, w=.0016, seg=2, ang=35, hide=None):
    """倒角。hide(x, y, z) 为真的边在里侧，看不到，不倒，省面。大部分倒角一段就够，靠硬化法线显得圆。"""
    seg = min(seg, 1) if seg < 3 else 2
    if w == 0 and not LOD:
        for p_ in o.data.polygons: p_.use_smooth = False
        return o
    if not LOD and not hide: return _bevel(o, w, seg, ang)
    if not LOD:
        bm = bmesh.new(); bm.from_mesh(o.data); bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=2e-5); bmesh.ops.dissolve_limit(bm, angle_limit=math.radians(1), verts=bm.verts, edges=bm.edges, delimit={'MATERIAL'}); lay = bm.edges.layers.float.get("bevel_weight_edge") or bm.edges.layers.float.new("bevel_weight_edge")
        for f in bm.faces: f.smooth = True
        for e in bm.edges:
            sharp = len(e.link_faces) != 2 or e.calc_face_angle(0) > math.radians(ang); e.smooth = not sharp
            if sharp and not all(hide(-v.co.y, v.co.z, v.co.x) for v in e.verts): e[lay] = 1; e.smooth = True
        bm.to_mesh(o.data); bm.free(); m = o.modifiers.new("b", 'BEVEL'); m.width = w; m.segments = seg; m.limit_method = 'WEIGHT'
        if kit.EDGE: z_ = [kit.ZONES[p.material_index] for p in o.data.polygons]; z_ = max(set(z_), key=z_.count); m.material = kit.ZONES.index("polyedge" if z_ == "polymer" else "edge") if z_ in ("paint", "steel", "polymer") else -1
        m.use_clamp_overlap = True; m.use_clamp_overlap = True; m.harden_normals = True; m.miter_outer = 'MITER_SHARP'; bake(o); return o
    bm = bmesh.new(); bm.from_mesh(o.data); bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=2e-5); bmesh.ops.dissolve_limit(bm, angle_limit=math.radians(4), verts=bm.verts, edges=bm.edges, delimit={'MATERIAL'})
    for f in bm.faces: f.smooth = True
    for e in bm.edges: e.smooth = len(e.link_faces) == 2 and e.calc_face_angle(0) < math.radians(32)
    bm.to_mesh(o.data); bm.free(); return o
def rnd(pts, r, n=3):
    """把多边形的每个角磨圆。"""
    if LOD: n, r = 1, r * .55
    out, m = [], len(pts)
    for i in range(m):
        a, b, c = (Vector(pts[(i + k) % m]) for k in (-1, 0, 1)); u, v = (a - b), (c - b); h = u.angle(v) / 2; d = min(r / math.tan(h), u.length * .48, v.length * .48); p, q = b + u.normalized() * d, b + v.normalized() * d
        if n == 1: out += [tuple(p), tuple(q)]; continue
        for k in range(n + 1): t = k / n; w = (p * (1 - t) ** 2 + b * 2 * t * (1 - t) + q * t * t); out.append(tuple(w))
    return out
def slot(z0, z1, y, h, r=None): return rnd([(z0, y - h / 2), (z1, y - h / 2), (z1, y + h / 2), (z0, y + h / 2)], r or h * .48)
def rect(z0, z1, y0, y1, r=.003): return rnd([(z0, y0), (z1, y0), (z1, y1), (z0, y1)], r)
def merge(obs):
    if len(obs) == 1: return obs[0]
    bpy.ops.object.select_all(action='DESELECT'); [o.select_set(True) for o in obs]; bpy.context.view_layer.objects.active = obs[0]; bpy.ops.object.join(); return bpy.context.object
def dig(o, polys, zone="dark", x0=-.2, x1=.2):
    """一次挖掉一组互不重叠的侧面轮廓。"""
    return cut(o, merge([prof(p, x0, x1, zone) for p in polys]))
def both(P, o): P.add(o, mirror(o))
def half(pts): return [(-w, y) for y, w in pts] + [(w, y) for y, w in reversed(pts)]     # 截面：(高, 半宽) 从下到上
def inter(o, c):
    m = o.modifiers.new("i", 'BOOLEAN'); m.operation = 'INTERSECT'; m.solver = 'EXACT'; m.object = c; bake(o); bpy.data.objects.remove(c); return o
def dup(o): c = o.copy(); c.data = o.data.copy(); bpy.context.collection.objects.link(c); return c
def vlathe(rs, zone, z, x, n=22):
    """竖着的转轴零件：rs = [(高, 半径)…]。"""
    if LOD: n = 10
    vs = [B(z + r * math.cos(2 * math.pi * i / n), y, x + r * math.sin(2 * math.pi * i / n)) for y, r in rs for i in range(n)]; k = len(rs)
    return mesh("v", vs, [list(range(n)), [i + n * (k - 1) for i in range(n)]] + [[j * n + i, j * n + (i + 1) % n, (j + 1) * n + (i + 1) % n, (j + 1) * n + i] for j in range(k - 1) for i in range(n)], zone)
def coil(z0, z1, y, x, R, r, turns, zone="trim", a=9, n=5):
    if LOD: return lathe([(z0, R), (z1, R)], zone, y=y, x=x, n=8)
    m = turns * a; c = [(z0 + (z1 - z0) * i / m, 2 * math.pi * i / a) for i in range(m + 1)]; vs = [B(z + r * math.sin(2 * math.pi * k / n), y + (R + r * math.cos(2 * math.pi * k / n)) * math.sin(t), x + (R + r * math.cos(2 * math.pi * k / n)) * math.cos(t)) for z, t in c for k in range(n)]
    o = mesh("coil", vs, [list(range(n)), [i + n * m for i in range(n)]] + [[j * n + i, j * n + (i + 1) % n, (j + 1) * n + (i + 1) % n, (j + 1) * n + i] for j in range(m) for i in range(n)], zone)
    for p in o.data.polygons: p.use_smooth = True
    return o
def L(rs, zone="steel", y=.1628, x=0, n=26, w=.0008, seg=1, **k): return bevel(lathe(rs, zone, y=y, x=x, n=10 if LOD else n, **k), w, seg)
def screw(P, z, y, x, r=.0048, zone="steel", two=False):
    """内六角螺丝：带凹坑。x 带正负号，表示在哪一侧。"""
    s = 1 if x > 0 else -1; z0_s, y0_s = z, y; o = pin(z, y, x - s * .003, x + s * .0022, r, zone, n=8 if LOD else 12)
    if not LOD: o = cut(o, pin(z, y, x + s * .0002, x + s * .01, r * .5, "dark", n=6))
    P.add(bevel(o, .0006, 1, 35, lambda X, y, z: abs(X) < abs(x + s * .0015) or (z - z0_s) ** 2 + (y - y0_s) ** 2 < (r * .6) ** 2)); 
    if two: screw(P, z, y, -x, r, zone)
def fine(f):
    """只有手持版才有的小细节。"""
    if not LOD: f()

def crown(pts, k=.002):
    """给壳的轮廓：直壁外鼓，灯条才会滑动。"""
    out = []
    for (x, y), (x2, y2) in zip(pts, pts[1:] + pts[:1]):
        out.append((x, y))
        if abs(x - x2) < .003 and abs(y - y2) > .02:
            for i in range(1, 5): t = i / 5; out.append((x + (x2 - x) * t + math.copysign(k * math.sin(math.pi * t), x), y + (y2 - y) * t))
    return [[round(x, 5), round(y, 5)] for x, y in out]
def wire(P, r, zone="trim", n=5):
    """沿点列走的钢丝，不补曲线。"""
    vs = []; m = len(P); up = Vector((.3, .2, 1)).normalized()
    for i, q in enumerate(P): t = (P[min(i + 1, m - 1)] - P[max(i - 1, 0)]).normalized(); u = t.cross(up).normalized(); w = u.cross(t); vs += [q + (u * math.cos(6.2832 * k / n) + w * math.sin(6.2832 * k / n)) * r for k in range(n)]
    o = mesh("wire", vs, [list(range(n)), [i + n * (m - 1) for i in range(n)]] + [[j * n + i, j * n + (i + 1) % n, (j + 1) * n + (i + 1) % n, (j + 1) * n + i] for j in range(m - 1) for i in range(n)], zone)
    for p in o.data.polygons: p.use_smooth = True
    return o
def strap(pts, t, x, zone="polymer"):
    """沿一条折线走的加强边，t 是厚度（正数往左侧长），x 是半宽。"""
    P = [Vector(p) for p in pts]; q = []
    for i, p in enumerate(P):
        a = (p - P[i - 1]).normalized() if i else (P[1] - p).normalized(); b = (P[i + 1] - p).normalized() if i < len(P) - 1 else a; d = (a + b).normalized(); n = Vector((-d.y, d.x)); q.append(p + n * t / max(.6, n.dot(Vector((-b.y, b.x)))))
    return [bevel(prof([tuple(p) for p in P] + [tuple(p) for p in reversed(q)], -x, x, zone, name="strap"), .0022)]
