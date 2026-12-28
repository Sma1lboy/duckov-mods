"""M14 琥珀、StG 77 透明壳共用的零件：齿轮、摆杆、发条、刻度、铭文、金箔、气泡。全部自己画，铭文用 Blender 自带的思源黑体（开放字体许可）。"""
from gunkit import *
import gunkit, kit, random, bmesh
FONT = os.path.join(bpy.utils.resource_path('LOCAL'), "datafiles", "fonts", "Noto Sans CJK Regular.woff2"); _font = None
N = lambda a, b: a if LOD else b
def rezone(part, m):
    """整件换分区：木头换琥珀、塑料换玻璃。"""
    k = {kit.ZONES.index(a): kit.ZONES.index(b) for a, b in m.items()}
    for o in part.obs:
        for p in o.data.polygons: p.material_index = k.get(p.material_index, p.material_index)
def smooth(o):
    for p in o.data.polygons: p.use_smooth = True
    return o
def gear(z, y, x0, x1, r, teeth, zone="brass", spokes=5, hub=.18, rim=.74, phase=0):
    """直齿轮：齿顶收窄，中间镂空成辐条。module = 2r / teeth，两轮中心距 = 半径和就能咬上。"""
    if LOD: teeth = max(8, teeth // 2)
    m = 2 * r / teeth; pts = []
    for i in range(teeth):
        for f, h in ((-.27, -1.1), (-.14, .95), (.14, .95), (.27, -1.1)): a = 2 * math.pi * (i + f + phase) / teeth; pts.append((z + (r + m * h) * math.cos(a), y + (r + m * h) * math.sin(a)))
    o = prof(pts, x0, x1, zone, name="gear")
    if spokes and not LOD:
        w = .16; ho = []
        for i in range(spokes):
            a0, a1 = 2 * math.pi * (i + w) / spokes, 2 * math.pi * (i + 1 - w) / spokes; q = [(r * rim, a0 + (a1 - a0) * k / 6) for k in range(7)] + [(r * (hub + .14), (a0 + a1) / 2 + (a1 - a0) * .30 * (1 - 2 * k / 2)) for k in range(3)]; ho.append([(z + d * math.cos(a), y + d * math.sin(a)) for d, a in q])
        o = dig(o, ho, zone)
    return bevel(o, .0004, 1, 40)
def arbor(P, z, y, x, r=.0022, jewel=True):
    """轴：钢轴头加红宝石轴眼。"""
    P.add(bevel(pin(z, y, -x, x, r, "steel", n=N(6, 12)), .0004, 1))
    if jewel and not LOD:
        for s in (1, -1): P.add(smooth(pin(z, y, s * (x - .0014), s * (x + .0002), r * 2.1, "jewel", n=16)), bevel(pin(z, y, s * (x - .0002), s * (x + .0006), r * .9, "steel", n=10), .0003, 1))
def bridge(pts, w, x0, x1, zone="trim", eyes=.0062):
    """夹板：一条折线，两端和转角处放圆，像钟表里的桥。"""
    obs = []
    for a, b in zip(pts, pts[1:]):
        d = (Vector(b) - Vector(a)).normalized(); n = Vector((-d.y, d.x)) * w; obs.append(prof([tuple(Vector(a) + n), tuple(Vector(b) + n), tuple(Vector(b) - n), tuple(Vector(a) - n)], x0, x1, zone))
    obs += [pin(z, y, x0, x1, eyes, zone, n=N(8, 20)) for z, y in pts]; o = obs[0]
    for q in obs[1:]:
        m = o.modifiers.new("u", 'BOOLEAN'); m.operation = 'UNION'; m.solver = 'EXACT'; m.object = q; bake(o); bpy.data.objects.remove(q)
    return bevel(o, .0006, 1, 40)
def spiral(z, y, x, r0, r1, turns, zone="steel", r=.0006):
    """盘簧。"""
    n = int(turns * 26); return wire([B(z + (r0 + (r1 - r0) * i / n) * math.cos(6.2832 * turns * i / n), y + (r0 + (r1 - r0) * i / n) * math.sin(6.2832 * turns * i / n), x) for i in range(n + 1)], r, zone, 4)
def text(s, z, y, x, h, zone="mark", side=1, deep=0, align='LEFT'):
    """铭文：贴在 x 这个侧面上，从外面看是正的。"""
    global _font
    if LOD: return None
    if _font is None: _font = bpy.data.fonts.load(FONT)
    c = bpy.data.curves.new("t", 'FONT'); c.body = s; c.font = _font; c.size = h * 3.2      # 这个字体的字高只有标称的三成左右，换算后 h 就是真实字高
    c.extrude = deep; c.align_x = align; c.resolution_u = 2; o = bpy.data.objects.new("t", c); bpy.context.collection.objects.link(o); dg = bpy.context.evaluated_depsgraph_get(); me = bpy.data.meshes.new_from_object(o.evaluated_get(dg)); bpy.data.objects.remove(o)
    # 字的横向：右侧看枪口在右，左侧看枪口在左
    me.transform(Matrix(((side, 0, 0, z), (0, 0, -side, -x), (0, 1, 0, y), (0, 0, 0, 1)))); me.materials.clear()
    for n in kit.ZONES: me.materials.append(bpy.data.materials[n])
    for p in me.polygons: p.material_index = kit.ZONES.index(zone); p.use_smooth = False
    bm = bmesh.new(); bm.from_mesh(me); bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5); 
    for f in bm.faces:
        if f.normal.y * -side < 0: f.normal_flip()      # 只有朝外一面，另一侧的字不会透过来变成反的
    bm.to_mesh(me); bm.free(); o = bpy.data.objects.new("text", me); bpy.context.collection.objects.link(o); return o
def ruler(P, z0, z1, y, x, step=.005, h=.0032, side=1, zone="mark", numbers=True, up=1, deep=.0003):
    """刻度：每五格一长线，每十格标数字。"""
    if LOD: return
    n = round((z1 - z0) / step)
    for i in range(n + 1):
        z = z0 + i * step; k = h * (2.0 if i % 10 == 0 else 1.5 if i % 5 == 0 else 1); w = .00028; P.add(prof([(z - w, y), (z + w, y), (z + w, y + up * k), (z - w, y + up * k)], *sorted((side * x, side * (x + deep))), zone))
        if numbers and i % 10 == 0: P.add(text(str(i), z, y + up * (h * 2.4) - (0 if up > 0 else .0040), side * x, .0052, zone, side, align='CENTER'))
def foil(points, seed, lo=.0010, hi=.0042):
    """金箔：揉皱的小碎片，每片几个三角形，法线乱朝，转动时一片片亮。points 是 [(z, y, x)…]。"""
    R = random.Random(seed); vs, fs = [], []
    for z, y, x in points:
        s = lo * (hi / lo) ** (R.random() ** 3.4); c = B(z, y, x); n = Vector((R.gauss(0, 1), R.gauss(0, 1) * 1.5, R.gauss(0, 1))).normalized(); u = n.orthogonal().normalized(); u.rotate(Matrix.Rotation(R.random() * 6.28, 3, n)); v = n.cross(u); k = R.randint(4, 6); i0 = len(vs); vs.append(tuple(c + n * R.gauss(0, s * .16)))
        for i in range(k): a = 6.2832 * (i + R.uniform(-.3, .3)) / k; d = s * R.uniform(.45, 1.1); vs.append(tuple(c + u * math.cos(a) * d * 1.35 + v * math.sin(a) * d * .8 + n * R.gauss(0, s * .24)))
        fs += [[i0, i0 + 1 + i, i0 + 1 + (i + 1) % k] for i in range(k)]
    me = bpy.data.meshes.new("foil"); me.from_pydata(vs, [], fs + [f[::-1] for f in fs] if False else fs); 
    for n in kit.ZONES: me.materials.append(bpy.data.materials[n])
    for p in me.polygons: p.material_index = kit.ZONES.index("foil"); p.use_smooth = False
    o = bpy.data.objects.new("foil", me); bpy.context.collection.objects.link(o); return o
def bubbles(points, seed, lo=.0003, hi=.0016):
    R = random.Random(seed); obs = []; base = bmesh.new(); bmesh.ops.create_icosphere(base, subdivisions=1 if LOD else 2, radius=1); V = [v.co.copy() for v in base.verts]; F = [[v.index for v in f.verts] for f in base.faces]; base.free(); vs, fs = [], []
    for z, y, x in points: r = lo * (hi / lo) ** (R.random() ** 3); c = B(z, y, x); i0 = len(vs); vs += [tuple(c + Vector((q.x * R.uniform(1, 1.25), q.y, q.z)) * r) for q in V] if False else [tuple(c + q * r) for q in V]; fs += [[i0 + i for i in f] for f in F]
    me = bpy.data.meshes.new("bubbles"); me.from_pydata(vs, [], fs)
    for n in kit.ZONES: me.materials.append(bpy.data.materials[n])
    for p in me.polygons: p.material_index = kit.ZONES.index("bubble"); p.use_smooth = True
    o = bpy.data.objects.new("bubbles", me); bpy.context.collection.objects.link(o); return o
def fuse(part, *names):
    """把几块透明料并成一整块：内部重叠的面会一层层叠出雾，必须去掉。"""
    got = [next(o for o in part.obs if o.name.startswith(n)) for n in names]; o = got[0]
    for q in got[1:]:
        m = o.modifiers.new("u", 'BOOLEAN'); m.operation = 'UNION'; m.solver = 'EXACT'; m.object = q; bake(o); part.obs.remove(q); bpy.data.objects.remove(q)
    return o
def uncap(part, axis, lo, hi):
    """删掉两块透明料贴着的端面，不然中间多一片反光的板。axis：0 沿枪身，2 上下。"""
    for o in part.obs:
        bm = bmesh.new(); bm.from_mesh(o.data); bmesh.ops.delete(bm, geom=[f for f in bm.faces if abs(f.normal[axis]) > .95 and lo < f.calc_center_median()[axis] < hi], context='FACES'); bm.to_mesh(o.data); bm.free()
def poke(poly, x, y):
    c = False
    for (a, b), (u, v) in zip(poly, poly[1:] + poly[:1]):
        if (b > y) != (v > y) and x < (u - a) * (y - b) / (v - b) + a: c = not c
    return c
