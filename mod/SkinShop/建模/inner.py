"""透明钻壳里的零件和枪身小件：枪机框、复进簧、击锤扳机组、双排弹、托弹板、枪托配重、螺丝铆钉、刻字。
kit.LITE 打开时是俯视用的简化层：不要刻字和小件，圆柱边数减半。"""
import random
from kit import *
import kit
import crystal
from crystal import smooth, lens, layers, rrect, crown, surf, marks, boltmark, ROWS, shards
def D(*o): return () if kit.LITE else o          # 只有近看才要的东西
# ---------- 小工具 ----------
def coil(P, turns, r, zone, per=10, n=5, name="coil"):
    """弹簧：P(t) 给出 (中心, u, v)，u、v 是这一圈的两个半轴。"""
    if kit.LITE: per, n = 6, 3
    N = int(turns * per); Q = []
    for i in range(N + 1): c, u, v = P(i / N); a = 6.2832 * turns * i / N; Q.append(c + u * math.cos(a) + v * math.sin(a))
    vs, fs = [], []
    for i, q in enumerate(Q):
        t = (Q[min(i + 1, N)] - Q[max(i - 1, 0)]).normalized(); c = P(i / N)[0]; w = (q - c).normalized(); u = t.cross(w).normalized(); w = u.cross(t); vs += [q + (u * math.cos(6.2832 * k / n) + w * math.sin(6.2832 * k / n)) * r for k in range(n)]
    for k in range(N): fs += [[k * n + i, k * n + (i + 1) % n, (k + 1) * n + (i + 1) % n, (k + 1) * n + i] for i in range(n)]
    o = mesh(name, vs, fs, zone)
    for p in o.data.polygons: p.use_smooth = True
    return o
def zcoil(z0, z1, y, R, r, turns, zone="trim", x=0): return coil(lambda t: (B(z0 + (z1 - z0) * t, y, x), B(0, R, 0), B(0, 0, R)), turns, r, zone)
def xcoil(z, y, x0, x1, R, r, turns, zone="brass"): return coil(lambda t: (B(z, y, x0 + (x1 - x0) * t), B(R, 0, 0), B(0, R, 0)), turns, r, zone)
def ycoil(z, x, y0, y1, R, r, turns, zone="trim"): return coil(lambda t: (B(z, y0 + (y1 - y0) * t, x), B(R, 0, 0), B(0, 0, R)), turns, r, zone)
def screw(z, y, sx, x, r=.0042, h=.0022, zone="steel", hexa=6):
    """内六角螺丝：带倒角的头，加一个深色六角孔。"""
    a, b = sx * x, sx * (x + h)
    if kit.LITE: return [pin(z, y, a, b, r, zone, n=6)]
    return [bevel(pin(z, y, a, b, r, zone, n=16), .0005, 1), pin(z, y, b - sx * .0004, b + sx * .00012, r * .52, "dark", n=hexa)]
def rivet(z, y, sx, x, r=.0022, zone="steel"): return [pin(z, y, sx * x, sx * (x + .0011), r, zone, n=10, dome=.45)]
def text(s, z, y, sx, x, size, zone="trim"):
    """刻字。左右两侧都按正着读的方向排。"""
    if kit.LITE: return []
    c = bpy.data.curves.new("t", 'FONT'); c.body = s; c.size = size; c.resolution_u = 1; c.space_character = 1.12; o = bpy.data.objects.new("t", c); bpy.context.collection.objects.link(o); me = bpy.data.meshes.new_from_object(o.evaluated_get(bpy.context.evaluated_depsgraph_get())); bpy.data.objects.remove(o)
    vs = [B(z + v.co.x * sx, y + v.co.y, sx * x) for v in me.vertices]; fs = [list(p.vertices) for p in me.polygons]; out = Vector((0, -sx, 0))
    for f in fs:
        a, b, q = vs[f[0]], vs[f[1]], vs[f[2]]
        if (b - a).cross(q - a).dot(out) < 0: f.reverse()
    m = bpy.data.meshes.new("text"); m.from_pydata([tuple(v) for v in vs], [], fs)
    for n in kit.ZONES: m.materials.append(bpy.data.materials[n])
    for p in m.polygons: p.material_index = kit.ZONES.index(zone)
    o = bpy.data.objects.new("text", m); bpy.context.collection.objects.link(o); return [o]
def spike(base, d, L, r, R):
    """一根晶体：不规则的五六棱柱，尖头，每个面一个方向一个颜色。"""
    d = d.normalized(); u = d.orthogonal().normalized(); v = d.cross(u); n = R.choice((5, 6)); A = [6.2832 * (i + R.uniform(-.28, .28)) / n for i in range(n)]; K = [r * R.uniform(.75, 1.2) for _ in A]; s = L * R.uniform(.58, .74); tip = base + d * L + (u * R.uniform(-.5, .5) + v * R.uniform(-.5, .5)) * r
    lo = [base + (u * math.cos(a) + v * math.sin(a)) * k * .8 for a, k in zip(A, K)]; hi = [base + d * s * R.uniform(.9, 1.1) + (u * math.cos(a) + v * math.sin(a)) * k for a, k in zip(A, K)]
    vs = lo + hi + [tip]; fs = [[i, (i + 1) % n, n + (i + 1) % n, n + i] for i in range(n)] + [[n + i, n + (i + 1) % n, 2 * n] for i in range(n)]; o = mesh("spike", vs, fs, "shard"); l = o.data.uv_layers.new(name="uv")
    for p in o.data.polygons:
        p.use_smooth = False; q = R.random(); row = 0 if q < .34 else 6 if q < .58 else 1 if q < .72 else 2 if q < .84 else 3
        for i in p.loop_indices: l.uv[i].vector = (.5, (row + .5) / ROWS)
    return o
def cluster(z, y, x, d, n, L, r, seed, spread=.55):
    """一簇晶体，从一点往外长，中间高四周矮。d 是 (z, y, x) 方向。"""
    R = random.Random(seed); d = B(*d).normalized(); u = d.orthogonal().normalized(); v = d.cross(u); out = []; n = max(2, n // 2) if kit.LITE else n
    for i in range(n): a, q = R.uniform(0, 6.28), (i / n) ** .7; w = u * math.cos(a) + v * math.sin(a); out.append(spike(B(z, y, x) + w * r * 2.1 * q, d + w * spread * q * R.uniform(.7, 1.3), L * (1 - .55 * q) * R.uniform(.8, 1.15), r * (1 - .35 * q) * R.uniform(.75, 1.15), R))
    return out
def sheet(secs, zone, name="sheet"):
    """不封口的一张壳：secs = [(z, [(x,y)…])…]。"""
    n = len(secs[0][1]); vs = [B(z, y, x) for z, r in secs for x, y in r]; o = mesh(name, vs, [[k * n + i, k * n + i + 1, (k + 1) * n + i + 1, (k + 1) * n + i] for k in range(len(secs) - 1) for i in range(n - 1)], zone); me = o.data
    c = B(sum(z for z, _ in secs) / len(secs), sum(q[1] for q in secs[0][1]) / n - .02, 0); s = sum((p.center - c).dot(p.normal) * p.area * (1 if abs(p.normal.x) < .5 else 0) for p in me.polygons)
    if s < 0: me.flip_normals()
    for p in me.polygons: p.use_smooth = True
    return o
def strap(z0, z1, path, th, zone="steel", b=.0007):
    """贴着壳面的一条箍，path 是截面折线，th 是厚度。"""
    n = len(path); c = sum(q[1] for q in path) / n; nr = []
    for i in range(n): a, d = Vector(path[max(0, i - 1)]), Vector(path[min(n - 1, i + 1)]); t = (d - a).normalized(); w = Vector((-t.y, t.x)); nr.append(w if w.dot(Vector(path[i]) - Vector((0, c - .02))) > 0 else -w)
    out = [(p[0] + w.x * th, p[1] + w.y * th) for p, w in zip(path, nr)]; inn = [(p[0] - w.x * .0012, p[1] - w.y * .0012) for p, w in zip(path, nr)]
    return bevel(sect([(z, inn + out[::-1]) for z in (z0, z1)], zone, "strap"), b, 1)
def dome(o, k=.16):
    """平板玻璃的法线向四周张开一点，高光才会滑动。"""
    me = o.data; b = [v.co for v in me.vertices]; c = sum(b, Vector()) / len(b); s = max((v - c).length for v in b); out = []
    for i, l in enumerate(me.loops):
        n = Vector(me.corner_normals[i].vector); d = (me.vertices[l.vertex_index].co - c) / s
        if abs(n.y) > .7: n = (n + Vector((d.x, 0, d.z)) * k).normalized()
        out.append(tuple(n))
    me.normals_split_custom_set(out); return o
# ---------- 机匣 ----------
WIN = {-1: (-.006, .160, .1000, .1665), 1: (-.006, .160, .1000, .1475)}      # 左右长窗的 z、y 范围
def chamf(z0, z1, y0, y1, c): return [(z0 + c, y0), (z1 - c, y0), (z1, y0 + c), (z1, y1 - c), (z1 - c, y1), (z0 + c, y1), (z0, y1 - c), (z0, y0 + c)]
def hollow(r):
    r = cut(r, box(-.028, .1675, .0895, .20, -.0385, .0385, "dark"))
    for sx, (z0, z1, y0, y1) in WIN.items(): r = cut(r, prof(chamf(z0, z1, y0, y1, .008), *sorted((sx * .03, sx * .06)), "steel"))
    return r
def receiver(A, bolt, hammer, recoil):
    for sx, (z0, z1, y0, y1) in WIN.items():
        # 玻璃：微微外鼓的一块，四周一圈亮边和金属压框
        n = 10; p = [(sx * (.0436 + .0020 * math.sin(math.pi * i / n) ** .6), y1 + (y0 - y1) * i / n) for i in range(n + 1)]; A(lens(sheet([(z0 + (z1 - z0) * i / 24, p) for i in range(25)], "glass", "recvglass"), .10))
        out, inn = chamf(z0 - .003, z1 + .003, y0 - .003, y1 + .003, .009), chamf(z0 + .0012, z1 - .0012, y0 + .0012, y1 - .0012, .0075)
        A(bevel(cut(prof(out, *sorted((sx * .0428, sx * .0466)), "steel"), prof(inn, *sorted((sx * .03, sx * .06)), "steel")), .0009, 1))
        for z in (z0 + .010, .077, z1 - .010):
            for y in (y0 - .0008, y1 + .0008): A(*D(*rivet(z, y, sx, .0464, .0013, "brass")))
        # 碎钻只长在四角和下沿，中间让给机件
        def S(a, b, sx=sx, z0=z0, y0=y0): return B(z0 + a, y0 + b, sx * .0432), Vector((0, -sx, 0))
        def hole(z, y, x, y1=y1, y0=y0): e = .010 + .006 * math.sin(z * 140) + .004 * math.sin(z * 310 + 1); return .030 + .008 * math.sin(y * 260) < z < .124 + .008 * math.sin(y * 210 + 2) and y > y0 + e + .004
        A(*layers(S, z1 - z0, y1 - y0, 71 + sx, (.0062, .0042, .0024), hole)); A(*cluster(.012, y0 + .004, sx * .030, (.55, .8, 0), 7, .034, .0048, 11 + sx), *cluster(.146, y0 + .003, sx * .030, (-.6, .8, 0), 7, .032, .0046, 31 + sx), *cluster(.076, y0 - .002, sx * .033, (.1, 1, 0), 5, .017, .0038, 51 + sx))
    # 底板和扳机组
    A(bevel(box(-.024, .166, .0890, .0935, -.0375, .0375, "steel"), .0010, 1))
    A(bevel(prof([(.066, .0935), (.112, .0935), (.112, .1015), (.100, .1085), (.082, .1085), (.074, .1200), (.068, .1210), (.066, .110)], -.0100, .0100, "steel"), .0012, 1), bevel(prof([(.086, .1085), (.108, .1015), (.116, .1040), (.112, .1100), (.094, .1175), (.086, .1260), (.081, .1225)], -.0038, .0038, "trim"), .0008, 1), bevel(prof([(.118, .1040), (.128, .0980), (.137, .1020), (.139, .1330), (.133, .1400), (.128, .1360), (.127, .1140)], -.0120, -.0070, "steel"), .0010, 1))
    for z, y, r in ((.052, .1165, .0036), (.092, .1035, .0036), (.127, .1080, .0030)): A(pin(z, y, -.0385, .0385, r, "brass", n=14)); A(*D(*[bevel(pin(z, y, sx * .026, sx * .0285, r * 1.7, "steel", n=14), .0004, 1) for sx in (1, -1)]))
    A(*[xcoil(.052, .1165, sx * .0115, sx * .0235, .0066, .0011, 5) for sx in (1, -1)], *D(tube([(.052, .1095, .0235), (.070, .1000, .0235), (.092, .0985, .0200)], .0011, "brass", n=5), tube([(.052, .1095, -.0235), (.070, .1000, -.0235), (.092, .0985, -.0200)], .0011, "brass", n=5), xcoil(.127, .1080, -.0060, .0060, .0050, .0009, 5, "trim")), ycoil(.150, .012, .0935, .112, .0052, .0010, 5))
    A(*D(tube([(-.020, .100, -.030), (.030, .0965, -.031), (.080, .0965, -.031), (.140, .097, -.030), (.164, .110, -.030)], .0013, "glow", n=6), tube([(-.020, .104, -.0275), (.030, .1005, -.0285), (.085, .1005, -.0285), (.150, .102, -.0275)], .0011, "trim", n=5)))
    # 击锤：平时压在后面，击发时往前翻
    hammer.add(bevel(prof([(.044, .1115), (.053, .1090), (.0605, .1130), (.0605, .1215), (.052, .1290), (.040, .1500), (.0335, .1560), (.0240, .1540), (.0225, .1465), (.0320, .1390), (.0415, .1210)], -.0072, .0072, "trim"), .0014, 1), pin(.052, .1165, -.0112, .0112, .0072, "brass", n=16), *D(*[pin(.0415, .1375, sx * .0070, sx * .0074, .0030, "dark", n=10) for sx in (1, -1)]))
    # 枪机框：上面圆下面方，后面套复进簧，前面连活塞杆
    bolt.add(bevel(lathe([(.086, .0130), (.089, .0160), (.150, .0160), (.152, .0148), (.158, .0148), (.160, .0160), (.226, .0160), (.232, .0135)], "steel", y=.1850, n=28), .0006, 1), bevel(prof([(.090, .1530), (.128, .1530), (.136, .1600), (.206, .1600), (.214, .1530), (.232, .1530), (.232, .1800), (.090, .1800)], -.0205, .0205, "steel"), .0016, 1))
    bolt.add(bevel(lathe([(.230, .0105), (.244, .0105), (.246, .0128), (.258, .0128), (.2605, .0105)], "brass", y=.1790, n=18), .0006, 1), lathe([(.226, .0070), (.262, .0070), (.264, .0052), (.488, .0052)], "trim", y=.1945, n=14), bevel(lathe([(.486, .0070), (.488, .0098), (.4925, .0098), (.4932, .0084), (.4950, .0084), (.4957, .0098), (.4995, .0098), (.5002, .0084), (.5020, .0084), (.5027, .0098), (.5060, .0098)], "steel", y=.1945, n=20), .0003, 1))
    for sx in (1, -1):
        bolt.add(*D(*[bevel(prof(chamf(z, z + .017, .1640, .1735, .0035), *sorted((sx * .0200, sx * .0208)), "dark"), .0003, 1) for z in (.142, .164, .186)]), *D(*text("SP-238", .100 if sx > 0 else .126, .1655, sx, .0207, .0062, "dark")))
        for i in range(6): bolt.add(*D(box(.212 + i * .0030, .2136 + i * .0030, .1640, .1780, *sorted((sx * .0204, sx * .0212)), "dark")))
    recoil.add(zcoil(-.0150, .0860, .1900, .0078, .0011, 15)); A(lathe([(-.022, .0036), (.092, .0036), (.094, .0022)], "brass", y=.1900, n=12), bevel(prof([(-.032, .1680), (-.0150, .1680), (-.0150, .2030), (-.0200, .2070), (-.032, .2070)], -.0150, .0150, "steel"), .0016, 1), *D(*screw(-.0235, .1900, -1, .0148, .0035)))
def cover(A):
    """透明防尘盖：右边让出抛壳口。"""
    c = arch(.0410, .1790, .2145, 24, shoulder=.35); A(lens(sheet([(-.004 + .166 * i / 16, c) for i in range(17)], "glassb", "cover"), .10)); h = [q for q in c if q[0] < .016]; A(sheet([(.1635 + .081 * i / 8, h) for i in range(9)], "glassb", "coverfront"))
    for z, w in ((-.0060, .0060), (.0505, .0034), (.1060, .0034), (.1595, .0050)): A(strap(z, z + w, c, .0016))
    A(strap(.2400, .2460, h, .0016), tube([(.1640, .2105, .0160), (.200, .2105, .0160), (.243, .2105, .0160)], .0014, "steel", n=6), bevel(box(-.006, .246, .1765, .1812, -.0440, -.0395, "steel"), .0010, 1), bevel(box(-.006, .163, .1765, .1812, .0395, .0440, "steel"), .0010, 1))
    A(bevel(sect([(z, arch(.0052, .2125, .2180, 8)) for z in (-.004, .240)], "steel", "spine"), .0007, 1), box(.004, .232, .2176, .2184, -.0011, .0011, "glow"))
    A(*D(*text("STORM PRISM", .150, .1990, -1, .0392, .0068, "rim"), *text("No. 00238", .150, .1910, -1, .0410, .0045, "rim")))
    # 盖子两侧下沿和前后两头长碎钻，中间留给枪机框和复进簧
    S, L = surf(c, -.002); A(*layers(S, .160, L, 211, (.0060, .0040, .0022), lambda z, y, x: y > .1880 + .003 * math.sin(z * 210) + (.012 if z > .148 or z < .010 else 0)))
    A(*cluster(-.001, .1790, -.022, (.8, .35, 0), 5, .022, .0036, 91), *cluster(-.001, .1790, .022, (.8, .35, 0), 5, .022, .0036, 93))
# ---------- 护木 ----------
def guard(A):
    Z0, Z1, ZM = .3525, .5065, .4035; up = crown(arch(.0470, .1685, .2255, 26, shoulder=.22), .160, .2255, .0022); A(lens(smooth(sect([(Z0 + (Z1 - Z0) * i / 14, up) for i in range(15)], "glass", "upglass")))); S, L = surf(up, Z0 + .002)
    wave = lambda z, y: .006 * math.sin(y * 230) + .004 * math.sin(z * 170)
    A(*layers(S, Z1 - Z0 - .004, L, 3, hole=lambda z, y, x: .402 + wave(z, y) < z < .462 + wave(z, y + .01) and .181 + wave(z, y) * .5 < y < .2105 + .003 * math.sin(z * 190)))
    lo = rrect(.0475, .0915, .1605, .015, bulge=.0024); A(lens(smooth(sect([(ZM + .002 + (Z1 - ZM - .002) * i / 24, lo) for i in range(25)], "glass", "loglass"))), lens(smooth(sect([(Z0 + (ZM - .002 - Z0) * i / 18, lo) for i in range(19)], "smoke", "window")))); S, L = surf(lo + lo[:1], ZM + .004)
    A(*layers(S, Z1 - ZM - .006, L, 5, hole=lambda z, y, x: .442 + wave(z, y) < z < .482 + wave(z, y + .02) and .117 + .004 * math.sin(z * 200) < y < .1535 and abs(x) > .02))
    for sx in (1, -1): A(*D(*marks(ZM + .012, .1000, sx, .0496, .085), boltmark(.4900, .1300, sx, .0497, 1.15), *marks(Z0 + .012, .1745, sx, .0490, .040), boltmark(Z0 + .080, .1735, sx, .0491, .75), *text("CAL 7.62", .4180 if sx > 0 else .4460, .1050, sx, .0498, .0050, "dark")))
    def hoop(p, cy, z):
        k = len(p); o = [(x * 1.012, cy + (y - cy) * 1.012) for x, y in p]; q = [(x * .975, cy + (y - cy) * .975) for x, y in p]; vs = [B(z + dz, y, x) for dz in (0, .0009) for r in (o, q) for x, y in r]; f = []
        for i in range(k): j = (i + 1) % k; f += [[i, j, k + j, k + i], [2 * k + j, 2 * k + i, 3 * k + i, 3 * k + j], [j, i, 2 * k + i, 2 * k + j], [k + i, k + j, 3 * k + j, 3 * k + i]]
        return mesh("hoop", vs, f, "rim")
    for z in (Z0 + .0016, Z1 - .0025): A(*D(hoop(up, .19, z), hoop(lo, .126, z)))
    for sx in (1, -1):
        for y in (.1694, .1590): A(box(Z0 + .002, Z1 - .002, y, y + .0007, *sorted((sx * .0470, sx * .0502)), "rim"))
    # 枪管、散热片、固定环
    A(lathe([(Z0 - .004, .0150), (Z1 + .004, .0150)], "steel", n=24)); A(*[bevel(lathe([(z, .0225), (z + .0022, .0225)], "trim" if i % 4 else "brass", n=24), .0004, 1) for i, z in enumerate([.409 + .0068 * i for i in range(14)][::3 if kit.LITE else 1])])
    A(zcoil(Z0 + .003, Z0 + .049, .1358, .0235, .0017, 9), bevel(lathe([(Z0 + .049, .0262), (Z0 + .054, .0262)], "steel", n=24), .0007, 1))
    # 导气管：中间剖开，露出活塞杆
    for a, b in ((Z0 - .004, .3900), (.4720, Z1 + .004)): A(bevel(lathe([(a, .0128), (b, .0128)], "steel", y=.1945, n=22), .0008, 1), bevel(lathe([((a if a > .4 else b) - .003, .0150), ((a if a > .4 else b) + .003, .0150)], "brass", y=.1945, n=22), .0006, 1))
    for z in (.411, .431, .451): A(*D(bevel(lathe([(z - .0016, .0128), (z + .0016, .0128)], "steel", y=.1945, n=22), .0005, 1)))
    for a in (45, 135, 225, 315): A(*D(lathe([(.388, .0011), (.474, .0011)], "trim", y=.1945 + .0113 * math.sin(math.radians(a)), x=.0113 * math.cos(math.radians(a)), n=6)))
    A(*D(*[tube([(Z0, y, sx * .031), (.40, y, sx * .031), (.45, y - .003, sx * .031), (Z1, y, sx * .031)], .0013, zn, n=6) for sx in (1, -1) for y, zn in ((.1040, "glow"), (.1080, "trim"))]))
    A(*cluster(.428, .1000, -.026, (.35, .9, 0), 5, .024, .004, 131), *cluster(.428, .1000, .026, (.35, .9, 0), 5, .024, .004, 133), *cluster(.396, .176, -.024, (.7, .6, 0), 5, .022, .0036, 135), *cluster(.396, .176, .024, (.7, .6, 0), 5, .022, .0036, 137))
    # 金属骨架
    for sx in (1, -1):
        A(bevel(box(Z0 - .004, Z1 + .003, .1600, .1692, *sorted((sx * .0440, sx * .0515)), "steel"), .0022)); A(bevel(prof([(ZM - .0045, .0905), (ZM + .0045, .0905), (ZM + .0245, .161), (ZM + .0135, .161)], *sorted((sx * .0462, sx * .0515)), "steel"), .0016))
        for z in (Z0 + .012, .43, .47, Z1 - .012): A(*screw(z, .1646, sx, .0513, .0033, .0014, "trim"))
        A(*D(*rivet(ZM + .0035, .1000, sx, .0513, .0017, "brass"), *rivet(ZM + .0150, .1500, sx, .0513, .0017, "brass"), *[box(Z0 + .022 + i * .006, Z0 + .0232 + i * .006, .1620, .1672, *sorted((sx * .0512, sx * .0517)), "dark") for i in range(6)]))
    A(bevel(sect([(z, arch(.0070, .219, .2300, 10)) for z in (Z0, Z1)], "steel", "spine"), .001), *D(*[box(.366 + i * .012, .3685 + i * .012, .2296, .2306, -.0038, .0038, "dark") for i in range(12)]))
    for z, d in ((Z0 - .004, .0055), (Z1 - .001, .0062)): A(bevel(sect([(q, arch(.0500, .1600, .2285, 20)) for q in (z, z + d)], "steel", "collar"), .0014), bevel(sect([(q, rrect(.0510, .0890, .1630, .016)) for q in (z, z + d)], "steel", "collar2"), .0014))
    A(bevel(sect([(z, rrect(.0500, .0895, .160, .016)) for z in (.278, .345)], "polymer", "palm"), .002))
    for sx in (1, -1): A(*D(*[bevel(box(.284 + i * .0095, .2885 + i * .0095, .100, .150, *sorted((sx * .0495, sx * .0518)), "polymer"), .0008, 1) for i in range(6)]))
# ---------- 弹匣 ----------
ROUNDS, STEP, TOP = 30, .0205, .085
def magazine(mag, rounds, follower, spring, msec, loft, C0, R0):
    T = lambda t: t * .97 - .06
    def fr(t): a = math.radians(184 + 43 * T(t)); o = Vector((math.cos(a), math.sin(a))); return C0 + o * R0, o
    def mround(t, w, d): c, o = fr(t); return [B(c.x + o.x * q, c.y + o.y * q, x) for x, q in rrect(w, -d, d, .010, bulge=.0024)]
    k = 6 if kit.LITE else 10; mag.add(smooth(loft([mround(i / 16 * .80, .0290, .040) for i in range(17)], "smoke", "magglass")))
    P_ = [(.0335, .0050), (.0322, .0060), (.0305, .0060), (.0296, .0052), (.0286, .0060), (-.0030, .0060), (-.0085, .0043), (-.0140, .0042), (-.0260, .0031), (-.0345, .0006)]; P_ = [P_[i] for i in (0, 5, 6, 9)] if kit.LITE else P_; cutat = 2 if kit.LITE else 7
    for i in range(ROUNDS):      # 从上往下排，少一发就少画最下面一发
        c, o = fr(TOP + i * STEP); sx = .0078 if i % 2 else -.0078; s = Vector((o.y, -o.x)); vs = [B(c.x + o.x * d + s.x * r * math.sin(6.2832 * j / k), c.y + o.y * d + s.y * r * math.sin(6.2832 * j / k), sx + r * math.cos(6.2832 * j / k)) for d, r in P_ for j in range(k)]; m = len(P_)
        b = mesh("round", vs, [list(range(k)), [j + k * (m - 1) for j in range(k)]] + [[q * k + j, q * k + (j + 1) % k, (q + 1) * k + (j + 1) % k, (q + 1) * k + j] for q in range(m - 1) for j in range(k)], "brass")
        for p in b.data.polygons:
            p.use_smooth = len(p.vertices) == 4
            if min(p.vertices) >= cutat * k: p.material_index = kit.ZONES.index("trim")
        rounds.add(b)
    # 托弹板和弹匣簧：按装满的位置建，代码里随余弹往上走
    F = TOP + ROUNDS * STEP; follower.add(bevel(loft([msec(T(F), .0225, -.033, .033, .005), msec(T(F + .020), .0225, -.033, .033, .005)], "polymer", "follower"), .0014, 1), bevel(loft([msec(T(F - .010), .0085, -.030, .010, .003), msec(T(F + .004), .0085, -.030, .010, .003)], "polymer", "hump"), .0010, 1))
    def Sp(t): c, o = fr(F + .022 + (.800 - F - .022) * t); return B(c.x, c.y, 0), B(o.x, o.y, 0) * .026, B(0, 0, .0145)
    spring.add(coil(Sp, 7, .0011, "trim", 16))
    def edge(d0, d1, x0, x1):
        def q(i): c, o = fr(i / 14); return [B(c.x + o.x * d, c.y + o.y * d, x) for d, x in ((d0, x0), (d1, x0), (d1, x1), (d0, x1))]
        return bevel(loft([q(i) for i in range(15)], "steel", "edge"), .0014)
    for d0, d1 in ((-.0440, -.0365), (.0365, .0440)):
        for x0, x1 in ((-.0322, -.0235), (.0235, .0322)): mag.add(edge(d0, d1, x0, x1))
    mag.add(bevel(loft([msec(T(.800), .0322, -.043, .043, .008), msec(T(.822), .0322, -.043, .043, .008)], "steel", "band"), .0014))
    for sx in (1, -1):       # 余弹刻度和数字
        for i in range(0, 31, 5):
            c, o = fr(TOP + i * STEP); q = c + o * .0335; mag.add(*D(box(q.x - .0024, q.x + .0024, q.y - .0004, q.y + .0004, *sorted((sx * .0296, sx * .0300)), "rim")))
            if i % 10 == 0 and i: mag.add(*D(*text(str(i), q.x - sx * .006 if sx > 0 else q.x + .0135, q.y - .0022, sx, .0303, .0060, "rim")))
        c, o = fr(.811); mag.add(*D(*rivet(c.x + o.x * .034, c.y + o.y * .034, sx, .0320, .0020, "brass"), *rivet(c.x - o.x * .034, c.y - o.y * .034, sx, .0320, .0020, "brass")))
    mag.add(smooth(loft([mround(.815 + .15 * i / 5, .0315, .0455) for i in range(6)], "glass", "toe")))
    for sx in (1, -1):
        def S(a, b, sx=sx): c, o = fr(.82 + a / .326 / .97); c = c + o * (b - .042); return B(c.x, c.y, sx * .0322), Vector((0, -sx, 0))
        def E(a, b, sx=sx): c, o = fr(.82 + a / .326 / .97); c = c + o * (sx * .0452); return B(c.x, c.y, -.0270 + b), Vector((o.x * sx, 0, o.y * sx))
        mag.add(*layers(S, .044, .084, 7 + sx), *layers(E, .044, .054, 57 + sx))
    mag.add(loft([msec(T(.825 + .13 * i / 4), .018, -.030, .030, .006) for i in range(5)], "dark", "toecore"), bevel(loft([msec(T(.965), .0335, -.0475, .0475), msec(T(1.0), .0335, -.0475, .0475)], "steel", "base"), .0024))
# ---------- 握把和枪托 ----------
def grip(A, G, gsec):
    def lerp(t): i = min(int(t * (len(G) - 1)), len(G) - 2); f = t * (len(G) - 1) - i; return [a + (b - a) * f for a, b in zip(G[i], G[i + 1])]
    def ring(t, s=1): z, y, a, w = lerp(t); return gsec(z, y, a * s, w * s)
    n = 20; loft = lambda ts, s, zone: mesh("grip", [v for t in ts for v in ring(t, s)], [list(range(n))[::-1], [i + n * (len(ts) - 1) for i in range(n)]] + [[k * n + i, k * n + (i + 1) % n, (k + 1) * n + (i + 1) % n, (k + 1) * n + i] for k in range(len(ts) - 1) for i in range(n)], zone)
    A(smooth(loft([.06 + .92 * i / 12 for i in range(13)], 1, "glassb")))
    def S(a, b):       # 握把下半截的碎钻，上沿参差
        t = .06 + a / .19 * .92; z, y, r, w = lerp(min(.98, t)); q = b / .175 * 6.2832; f = lambda q: gsec(z, y, r, w)[0] if False else B(z + r * math.copysign(abs(math.cos(q)) ** .7, math.cos(q)), y + r * .36 * math.cos(q), w * math.copysign(abs(math.sin(q)) ** .62, math.sin(q))); P = f(q); d = (f(q + .02) - f(q - .02)); up = B(.30, 1, 0); n = d.cross(up); n.normalize(); return P, n if n.dot(P - B(z, y, 0)) > 0 else -n
    A(*layers(S, .19, .175, 231, (.0080, .0054, .0030), lambda z, y, x: y > -.030 + .012 * math.sin(x * 160 + z * 90))); A(*[bevel(loft([t, t + w], 1.045, "steel"), .0010, 1) for t, w in ((0, .07), (.955, .045))]); A(bevel(loft([.50, .53], 1.03, "polymer"), .0008, 1))
    p = lambda t, d=0: (lerp(t)[0] + d, lerp(t)[1])
    A(tube([(*p(t), 0) for t in (.04, .35, .65, .97)], .0044, "brass", n=10), coil(lambda t: (B(*p(.10 + .36 * t), 0), B(.0098, .0030, 0), B(0, 0, .0098)), 7, .0012, "trim")); q = [p(t, -.017) for t in (.06, .35, .65, .97)] + [p(t, -.011) for t in (.97, .65, .35, .06)]
    A(bevel(prof(q, -.0060, .0060, "steel"), .0008, 1), *D(*[pin(*p(t, -.014), sx * .0058, sx * .0064, .0020, "dark", n=10) for t in (.2, .35, .65, .8) for sx in (1, -1)], tube([(*p(t, .016), -.010) for t in (.05, .35, .65, .97)], .0013, "glow", n=6), tube([(*p(t, .019), .008) for t in (.05, .35, .65, .97)], .0011, "trim", n=6)))
    for sx in (1, -1): z, y, a, w = lerp(.90); A(*cluster(z + .008, y, sx * .013, (.1, 1, 0), 7, .038, .0050, 151 + sx), *cluster(z - .018, y, sx * .012, (.2, 1, 0), 5, .028, .0044, 161 + sx)); A(*D(*text("LC", z + (-.006 if sx > 0 else .006), y + .040, sx, .0296, .0085, "rim")))
def stockparts(stock):
    s = stock.add; H = [(-.112, .1300), (-.272, .1300), (-.272, .042), (-.150, .092), (-.112, .101)]
    s(dome(smooth(prof(H, -.0200, .0200, "glassb")))); c = (-.200, .105)
    def inside(z, y): return all((b[0] - a[0]) * (y - a[1]) - (b[1] - a[1]) * (z - a[0]) > .0022 * math.dist(a, b) for a, b in zip(H, H[1:] + H[:1]))
    for sx in (1, -1):
        def S(a, b, sx=sx): return B(-.272 + a, .042 + b, sx * .0196), Vector((0, -sx, 0))
        s(*layers(S, .160, .088, 241 + sx, (.0062, .0042, .0024), lambda z, y, x: not inside(z, y) or y > .0880 + .006 * math.sin(z * 120) + .004 * math.sin(z * 310)))
    for sx in (1, -1): o = [(c[0] + (z - c[0]) * .985, c[1] + (y - c[1]) * .97) for z, y in H]; i = [(c[0] + (z - c[0]) * .955, c[1] + (y - c[1]) * .92) for z, y in H]; s(cut(prof(o, *sorted((sx * .0203, sx * .0218)), "rim"), prof(i, *sorted((sx * .015, sx * .03)), "rim")))
    # 缓冲簧、配重、导线
    s(lathe([(-.262, .0032), (-.113, .0032)], "trim", y=.1115, n=10), zcoil(-.196, -.118, .1115, .0086, .0013, 11), bevel(lathe([(-.258, .0125), (-.2555, .0145), (-.240, .0145), (-.2392, .0128), (-.2368, .0128), (-.236, .0145), (-.220, .0145), (-.2192, .0128), (-.2168, .0128), (-.216, .0145), (-.2015, .0145), (-.199, .0125)], "brass", y=.1115, n=26), .0005, 1), bevel(lathe([(-.199, .0100), (-.195, .0100)], "steel", y=.1115, n=20), .0005, 1))
    for sx in (1, -1): s(*cluster(-.262, .058, sx * .009, (.55, .8, 0), 8, .040, .0052, 171 + sx), *cluster(-.150, .0960, sx * .010, (-.5, .35, 0), 5, .022, .0036, 181 + sx), *cluster(-.268, .127, sx * .010, (.9, -.5, 0), 5, .022, .0038, 191 + sx)); s(*D(tube([(-.113, .1240, sx * .011), (-.170, .1262, sx * .012), (-.268, .1255, sx * .012)], .0013, "glow" if sx < 0 else "trim", n=6), *text("SP-238 / 00238", -.255 if sx > 0 else -.130, .1470, sx, .0271, .0052, "rim")))
    for z, y in ((-.100, .1130), (-.060, .1200)): [s(*screw(z, y, sx, .0243, .0044)) for sx in (1, -1)]
    s(*D(tube([(-.246, .1590, -.0070), (-.246, .1660, -.0070), (-.262, .1690, -.0070), (-.280, .1660, -.0070), (-.280, .1590, -.0070)], .0022, "steel", n=8)))
# ---------- 枪身外面的小件 ----------
def outside(A):
    if kit.LITE: return
    for sx in (1, -1):
        A(*screw(-.021, .100, sx, .0440, .0046), *screw(-.021, .135, sx, .0440, .0046), *screw(.262, .100, sx, .0440, .0046), *screw(.262, .150 if sx < 0 else .125, sx, .0440, .0040))      # 大：机匣四角
        for z in (.180, .200, .220, .240): A(*rivet(z, .0905, sx, .0440, .0022))                                                                                             # 中：弹匣井一排铆钉
        A(box(.1692, .1700, .086, .1500 if sx > 0 else .1760, *sorted((sx * .0438, sx * .0443)), "dark"), box(-.0100, .2700, .0868, .0873, *sorted((sx * .0438, sx * .0443)), "dark"))      # 分件缝
        A(*[pin(.575 + i * .009, .2010, sx * .0163, sx * .0167, .0022, "dark", n=10) for i in range(2)], *[pin(.5325, .1965 + dy, sx * .0126, sx * .0130, .0018, "dark", n=8) for dy in (0,)])      # 导气箍泄气孔
        A(*screw(.292, .1900, sx, .0363, .0044), *screw(.330, .2130, sx, .0363, .0030), *rivet(.300, .1650, sx, .0363, .0022), *rivet(.326, .1650, sx, .0363, .0022), *[box(.246 + i * .0045, .2470 + i * .0045, .1960, .2010 if i % 3 else .2035, *sorted((sx * .0364, sx * .0367)), "dark") for i in range(9)])
    A(*text("S", .0560, .1525, 1, .0442, .0052, "rim"), *text("LC-103  7.62x39", .2560, .1585, -1, .0442, .0062, "rim"), *text("MADE BY DUCK", .2560, .1500, -1, .0442, .0045, "rim"), *text("LC-103", .1840, .1300, 1, .0442, .0060, "rim"))
    A(tube([(.598, .1640, -.0165), (.598, .1640, -.0240), (.590, .1560, -.0275), (.582, .1640, -.0240), (.582, .1640, -.0165)], .0019, "steel", n=8))       # 前背带环
    for i in range(6): A(box(.1470 + i * .0001, .1625, .028 + i * .0045, .0296 + i * .0045, -.0110, .0110, "dark"))       # 弹匣卡榫防滑纹
