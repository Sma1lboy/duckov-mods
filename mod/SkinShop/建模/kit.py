"""建模小工具。全部用枪的坐标：z 朝枪口，y 朝上，x 朝右（拉机柄一侧），单位米。Blender 里对应 X=z，Y=-x，Z=y。"""
import bpy, bmesh, math
from mathutils import Vector, Matrix
ZONES = ["paint", "steel", "polymer", "prism", "glow", "dark", "trim"]; LITE = False; EDGE = False   # EDGE：倒角面单独分区，磨损就沿着真实的棱角走。 漆面、钢、聚合物、棱镜嵌片、发光、内腔、镶边
def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    for n in ZONES: bpy.data.materials.new(n)
def B(z, y, x): return Vector((z, -x, y))
class Part:
    """一个可动部件，由许多小块合成。"""
    def __init__(s, name, pivot=(0, 0, 0)): s.name, s.pivot, s.obs = name, pivot, []
    def add(s, *obs):
        for o in obs: s.obs.append(o)
        return obs[0] if obs else None
def mesh(name, vs, fs, zone):
    me = bpy.data.meshes.new(name); me.from_pydata([tuple(v) for v in vs], [], fs); bm = bmesh.new(); bm.from_mesh(me); bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-6); bmesh.ops.recalc_face_normals(bm, faces=bm.faces); bm.to_mesh(me); bm.free()
    for n in ZONES: me.materials.append(bpy.data.materials[n])
    i = ZONES.index(zone)
    for p in me.polygons: p.material_index = i
    o = bpy.data.objects.new(name, me); bpy.context.collection.objects.link(o); return o
def prism(name, a, b, zone):
    """两圈对应的点连成柱体。"""
    n = len(a); return mesh(name, list(a) + list(b), [list(range(n))[::-1], [i + n for i in range(n)]] + [[i, (i + 1) % n, (i + 1) % n + n, i + n] for i in range(n)], zone)
def prof(pts, x0, x1, zone, inset=0, name="prof"):
    """侧面轮廓 (z,y) 沿 x 拉出厚度。inset 让外侧收窄一点，形成斜面。"""
    c = [sum(p[k] for p in pts) / len(pts) for k in (0, 1)]
    def ring(x, s): return [B(c[0] + (z - c[0]) * s, c[1] + (y - c[1]) * s, x) for z, y in pts]
    return prism(name, ring(x0, 1), ring(x1, 1 - inset), zone)
def box(z0, z1, y0, y1, x0, x1, zone, name="box"): return prof([(z0, y0), (z1, y0), (z1, y1), (z0, y1)], x0, x1, zone, name=name)
def sect(secs, zone, name="sect"):
    """沿枪身放样：secs = [(z, [(x,y)…])…]。"""
    n = len(secs[0][1]); vs = [B(z, y, x) for z, r in secs for x, y in r]; fs = [list(range(n))[::-1], [i + n * (len(secs) - 1) for i in range(n)]]
    for k in range(len(secs) - 1): fs += [[k * n + i, k * n + (i + 1) % n, (k + 1) * n + (i + 1) % n, (k + 1) * n + i] for i in range(n)]
    return mesh(name, vs, fs, zone)
def lathe(rs, zone, y=0.1358, x=0, n=28, name="lathe", hollow=0):
    if LITE: n = max(8, n // 2)
    """绕枪管轴旋转：rs = [(z, 半径)…]。hollow 是前端开孔的 (半径, 深度)。"""
    rs = list(rs)
    if hollow: rs += [(rs[-1][0], hollow[0]), (rs[-1][0] - hollow[1], hollow[0] * 0.96)]
    vs, fs = [], []
    for z, r in rs: vs += [B(z, y + r * math.sin(2 * math.pi * i / n), x + r * math.cos(2 * math.pi * i / n)) for i in range(n)]
    for k in range(len(rs) - 1): fs += [[k * n + i, k * n + (i + 1) % n, (k + 1) * n + (i + 1) % n, (k + 1) * n + i] for i in range(n)]
    fs += [list(range(n))[::-1], [i + n * (len(rs) - 1) for i in range(n)]]; return mesh(name, vs, fs, zone)
def pin(z, y, x0, x1, r, zone="steel", n=12, dome=0, name="pin"):
    """横穿枪身的销钉、螺丝、铆钉头。"""
    a = [B(z + r * math.cos(2 * math.pi * i / n), y + r * math.sin(2 * math.pi * i / n), x0) for i in range(n)]; b = [B(z + r * (1 - dome) * math.cos(2 * math.pi * i / n), y + r * (1 - dome) * math.sin(2 * math.pi * i / n), x1) for i in range(n)]; return prism(name, a, b, zone)
def tube(path, r, zone, n=7, name="tube", flat=1):
    """沿一条线走的圆管：path = [(z,y,x)…]，先补成圆滑曲线。"""
    P = [B(*p) for p in path]; Q = []
    for i in range(len(P) - 1):
        a, b, c, d = P[max(0, i - 1)], P[i], P[i + 1], P[min(len(P) - 1, i + 2)]
        for t in (0, .25, .5, .75): Q.append(0.5 * ((2 * b) + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t * t + (3 * b - a - 3 * c + d) * t ** 3))
    Q.append(P[-1]); vs, fs = [], []; up = Vector((0, 1, 0))
    for i, q in enumerate(Q):
        t = (Q[min(i + 1, len(Q) - 1)] - Q[max(i - 1, 0)]).normalized(); u = t.cross(up); u = u.normalized() if u.length > 1e-4 else Vector((0, 0, 1)); w = u.cross(t); vs += [q + (u * math.cos(2 * math.pi * k / n) + w * math.sin(2 * math.pi * k / n) * flat) * r for k in range(n)]
    for k in range(len(Q) - 1): fs += [[k * n + i, k * n + (i + 1) % n, (k + 1) * n + (i + 1) % n, (k + 1) * n + i] for i in range(n)]
    fs += [list(range(n))[::-1], [i + n * (len(Q) - 1) for i in range(n)]]; return mesh(name, vs, fs, zone)
def cut(o, *cs):
    """从 o 里挖掉若干块，切面沿用切刀的材质，所以能挖出发光槽、深色内腔。"""
    for c in cs:
        m = o.modifiers.new("cut", 'BOOLEAN'); m.operation = 'DIFFERENCE'; m.solver = 'EXACT'; m.object = c; bake(o); bpy.data.objects.remove(c)
    return o
def bake(o):
    dg = bpy.context.evaluated_depsgraph_get(); me = bpy.data.meshes.new_from_object(o.evaluated_get(dg)); o.modifiers.clear(); old = o.data; o.data = me; bpy.data.meshes.remove(old)
def bevel(o, w=0.0016, seg=2, ang=35):
    if LITE:
        for p in o.data.polygons: p.use_smooth = False
        return o
    bm = bmesh.new(); bm.from_mesh(o.data); bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=2e-5); bmesh.ops.dissolve_limit(bm, angle_limit=math.radians(1), verts=bm.verts, edges=bm.edges, delimit={'MATERIAL'}); bm.to_mesh(o.data); bm.free()
    area = {}
    for p in o.data.polygons: area[ZONES[p.material_index]] = area.get(ZONES[p.material_index], 0) + p.area
    top = max(area, key=area.get); m = o.modifiers.new("bevel", 'BEVEL'); m.width = w
    if EDGE and top in ("paint", "steel", "polymer"): m.material = ZONES.index("edge" if top != "polymer" else "polyedge")
    m.width = w; m.segments = seg; m.limit_method = 'ANGLE'; m.angle_limit = math.radians(ang); m.use_clamp_overlap = True; m.miter_outer = 'MITER_ARC' if seg > 1 else 'MITER_SHARP'
    for p in o.data.polygons: p.use_smooth = True
    m.harden_normals = True; bake(o); return o
def mirror(o):
    """复制一份到枪的另一侧。"""
    c = o.copy(); c.data = o.data.copy(); bpy.context.collection.objects.link(c); c.data.transform(Matrix.Diagonal((1, -1, 1, 1))); c.data.flip_normals(); return c
def arch(w, y0, y1, n=10, top=1.0, shoulder=0.35):
    """拱形截面：直壁加圆顶。"""
    h = (y1 - y0); ys = y0 + h * shoulder; r = [(-w, y0), (-w, ys)]
    for i in range(1, n): a = math.pi - math.pi * i / n; r.append((w * math.copysign(abs(math.cos(a)) ** (0.72 / top), math.cos(a)), ys + (y1 - ys) * math.sin(a) ** 0.8))
    return r + [(w, ys), (w, y0)]
def rail(z0, z1, zone="steel", n=None, w=0.0212, h=0.022):
    """皮卡汀尼导轨，底面在 y=0，居中。返回放在原点的一块，由调用者移动。"""
    b = w; base = sect([(z, [(-b * .72, 0), (-b * .72, h * .3), (-b, h * .52), (-b, h * .66), (-b * .78, h * .8), (b * .78, h * .8), (b, h * .66), (b, h * .52), (b * .72, h * .3), (b * .72, 0)]) for z in (z0, z1)], zone, "rail"); n = n or max(2, round((z1 - z0) / 0.03)); s = (z1 - z0) / n
    obs = [base] + [sect([(z, [(-b * .97, h * .64), (-b * .74, h), (b * .74, h), (b * .97, h * .64)]) for z in (z0 + s * (i + .18), z0 + s * (i + .82))], zone, "tooth") for i in range(n)]
    return obs
def move(obs, z=0, y=0, x=0, roll=0):
    for o in obs: o.data.transform(Matrix.Translation(B(z, y, x)) @ Matrix.Rotation(math.radians(roll), 4, 'X'))
    return obs

def gems(P, cols, rows, seed, h=(.0008, .0052), thick=.006, name="gems"):
    """钻石切面覆层：错开的三角小面，每个顶点高低不同，所以每片朝向都不一样。P(u, v, 高度) 给出表面上的点，u、v 都是 0..1。"""
    import random; R = random.Random(seed); g = []
    for j in range(rows + 1):
        row = []
        for i in range(cols + 1):
            u, v = i / cols, j / rows; 
            if 0 < i < cols: u += ((j % 2) * .5 - .25 + (R.random() - .5) * .42) / cols
            if 0 < j < rows: v += (R.random() - .5) * .36 / rows
            row.append((u, v, h[0] if i in (0, cols) or j in (0, rows) else h[0] + (h[1] - h[0]) * (R.random() ** .8)))
        g.append(row)
    n = cols + 1; vs = [P(*p) for r in g for p in r]; f = []
    for j in range(rows):
        for i in range(cols): a, b, c, d = j * n + i, j * n + i + 1, (j + 1) * n + i + 1, (j + 1) * n + i; f += [[a, b, c], [a, c, d]] if j % 2 else [[a, b, d], [b, c, d]]
    k = len(vs); vs += [P(p[0], p[1], h[0] - thick) for r in g for p in r]; f += [[k + q for q in reversed(t)] for t in f]; rim = [i for i in range(n)] + [j * n + cols for j in range(1, rows + 1)] + [rows * n + i for i in range(cols - 1, -1, -1)] + [j * n for j in range(rows - 1, 0, -1)]; m = len(rim); f += [[rim[i], k + rim[i], k + rim[(i + 1) % m], rim[(i + 1) % m]] for i in range(m)]; return mesh(name, vs, f, "prism")
def keep(o, c):
    """只留下和 c 重叠的部分。"""
    m = o.modifiers.new("keep", 'BOOLEAN'); m.operation = 'INTERSECT'; m.solver = 'EXACT'; m.object = c; bake(o); bpy.data.objects.remove(c)
    i = ZONES.index("prism")
    for p in o.data.polygons: p.material_index = i
    return o
def cutg(o, *cs):
    cut(o, *cs); i = ZONES.index("prism")
    for p in o.data.polygons: p.material_index = i
    return o
