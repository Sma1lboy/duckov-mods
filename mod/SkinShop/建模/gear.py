"""雷暴棱镜的角色件：头盔和背包，和枪同一套分区、同一套材质。坐标以游戏里头盔、背包的插槽为原点：z 朝前，y 朝上，x 朝右。
blender -b -P gear.py -- 输出目录 helmet|pack [view] [lod]"""
import sys, os, math; sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bpy, kit; ARGS = sys.argv[sys.argv.index("--") + 1:]; OUT, WHICH = ARGS[0], ARGS[1]; LOD = "lod" in ARGS; kit.LITE = LOD; kit.EDGE = not LOD
from kit import *; from mathutils import Vector
kit.reset(); import crystal, inner, export
crystal.zones(); K = 2.7
def layers(S, W, H, seed, deep, hole=None): return crystal.layers(lambda u, v: S(u * K, v * K), W / K, H / K, seed, deep, hole)      # 头盔和背包比枪大，碎钻也按比例切大，俯视才看得出一片一片
D = inner.D; R = math.radians
def orient(o, c):
    """单层的壳：法线朝外，平滑。"""
    me = o.data; c = B(*c)
    if sum((p.center - c).dot(p.normal) * p.area for p in me.polygons) < 0: me.flip_normals()
    for p in me.polygons: p.use_smooth = True
    return o
A = Part(WHICH); add = A.add

def helmet():
    RX, RY, RZ = .300, .302, .308
    def P(th, ph, r=1.0, d=0):
        """th 前后，ph 从头顶往右，角度制；d 是往外多少米。"""
        a, b = R(th), R(ph); n = Vector((math.sin(a) / RZ, math.cos(a) * math.cos(b) / RY, math.cos(a) * math.sin(b) / RX)).normalized(); return (RZ * math.sin(a) * r + n.x * d, RY * math.cos(a) * math.cos(b) * r + n.y * d, RX * math.cos(a) * math.sin(b) * r + n.z * d), n
    def slab(t0, t1, p0, p1, d0, d1, zone, w=.004, nt=None, np=None):
        """贴着球面的一块板。t0、t1、p0、p1 可以是数，也可以是随另一方向变化的函数。"""
        k = 9 if LOD else 5; f = lambda v, u: v(u) if callable(v) else v; span = abs(f(t1, .5) - f(t0, .5)); wide = abs(f(p1, .5) - f(p0, .5)); nt = nt or max(1, round(span / k)); np = np or max(1, round(wide / k)); vs, fs = [], []
        for d in (d0, d1):
            for i in range(nt + 1):
                for j in range(np + 1):
                    u, v = i / nt, j / np; th = f(t0, v) + (f(t1, v) - f(t0, v)) * u; ph = f(p0, u) + (f(p1, u) - f(p0, u)) * v; vs.append(B(*P(th, ph, 1, d)[0]))
        m = (nt + 1) * (np + 1); at = lambda s, i, j: s * m + i * (np + 1) + j
        for s in (0, 1): fs += [[at(s, i, j), at(s, i, j + 1), at(s, i + 1, j + 1), at(s, i + 1, j)] for i in range(nt) for j in range(np)]
        fs += [[at(0, i, j), at(0, i + 1, j), at(1, i + 1, j), at(1, i, j)] for i in range(nt) for j in (0, np)] + [[at(0, i, j), at(0, i, j + 1), at(1, i, j + 1), at(1, i, j)] for j in range(np) for i in (0, nt)]
        return bevel(mesh("slab", vs, fs, zone), w, 2, 40)
    def skin(t0, t1, p0, p1, d, zone):
        nt, np = max(2, round((t1 - t0) / 5)), max(2, round(abs(p1 - p0) / 5)); vs = [B(*P(t0 + (t1 - t0) * i / nt, p0 + (p1 - p0) * j / np, 1, d)[0]) for i in range(nt + 1) for j in range(np + 1)]
        return orient(mesh("skin", vs, [[i * (np + 1) + j, i * (np + 1) + j + 1, (i + 1) * (np + 1) + j + 1, (i + 1) * (np + 1) + j] for i in range(nt) for j in range(np)], zone), (0, 0, 0))
    # 内胆：把头罩住，前面让开眼睛
    add(slab(-88, 71, -66, 66, -.036, -.028, "polymer", .003), *[slab(-80, 18, *sorted((s * 64, s * 104)), -.036, -.028, "polymer", .003) for s in (1, -1)])
    # 头顶一条脊：俯视角里最亮眼的一条
    add(slab(-74, 70, lambda u: -6.5 - 2.5 * math.sin(u * 3.14), lambda u: 6.5 + 2.5 * math.sin(u * 3.14), -.014, .010, "paint", .005), slab(-52, 52, -3.6, 3.6, .008, .017, "steel", .0025))
    for i in range(9 if not LOD else 0): t = -44 + i * 11; add(slab(t - 2.6, t + 2.6, -4.6, 4.6, .012, .0215, "steel", .0018))
    for s in (1, -1): add(slab(-66, 63, *sorted((s * 9.6, s * 10.6)), -.004, .0055, "rim", 0))
    # 四块玻璃，下面三层碎钻
    for s in (1, -1):
        for q, (t0, t1) in enumerate(((-62, -4), (4, 58))):
            a, b = 11.5, 59; add(skin(t0, t1, s * a, s * b, .003, "glass"))
            def S(u, v, s=s, t0=t0, a=a): p, n = P(t0 + math.degrees(u / RZ), s * (a + math.degrees(v / RX)), 1, .001); return B(*p), B(*n)
            add(*layers(S, RZ * R(t1 - t0), RX * R(b - a), 401 + q * 7 + s, (.0125, .0080, .0042)))
        add(slab(-5, 5, *sorted((s * 8, s * 61)), -.012, .009, "paint", .004), slab(-1, 1, *sorted((s * 16, s * 54)), .006, .0115, "glow", 0))
        # 侧面护板：后面压低护住耳后，前面抬高让开眼睛
        low = lambda u, s=s: s * (103 - 33 * max(0, min(1, (u - .52) / .24))); add(slab(-72, 62, s * 59, low, -.014, .009, "paint", .005, 22 if not LOD else 12, 5 if not LOD else 3))
        add(slab(-58, -30, *sorted((s * 68, s * 86)), .006, .014, "polymer", .003))
        for i in range(4 if not LOD else 0): add(slab(-54 + i * 6, -51.5 + i * 6, *sorted((s * 71, s * 83)), .011, .0165, "trim", .001))
        # 耳罩：钢圈套玻璃，里面是线圈和一簇钻
        ez, ey, ex = -.030, -.012, .292; ring = lambda x0, x1, r, r2, zone, w=.003, n=36: bevel(cut(pin(ez, ey, s * x0, s * x1, r, zone, n=14 if LOD else n), pin(ez, ey, s * (x0 - .02), s * (x1 + .02), r2, zone, n=14 if LOD else n)), w)
        add(pin(ez, ey, s * (ex - .030), s * (ex + .006), .074, "polymer", n=16 if LOD else 36), ring(ex, ex + .032, .078, .060, "paint", .004), ring(ex + .026, ex + .038, .064, .054, "brass", .0018))
        add(*D(*[pin(ez + .069 * math.cos(k * 1.0472 + .5), ey + .069 * math.sin(k * 1.0472 + .5), s * (ex + .031), s * (ex + .0345), .0042, "steel", n=6) for k in range(6)], inner.xcoil(ez, ey, s * (ex + .007), s * (ex + .024), .024, .0028, 4)))
        def E(u, v, s=s): return B(ez - .056 + u, ey - .056 + v, s * (ex + .026)), B(0, 0, s)
        add(*layers(E, .112, .112, 431 + s, (.0120, .0080, .0040), lambda z, y, x: math.hypot(z - ez, y - ey) > .055 or math.hypot(z - ez, y - ey) < .030))
        n = 12 if LOD else 28; g = [B(ez, ey, s * (ex + .037))] + [B(ez + .055 * math.cos(6.2832 * k / n), ey + .055 * math.sin(6.2832 * k / n), s * (ex + .029)) for k in range(n)]; add(orient(mesh("lens", g, [[0, 1 + k, 1 + (k + 1) % n] for k in range(n)], "glass"), (ez, ey, 0)))
    # 前额：一条发光的眉线，后脑：收口和一块小铭牌
    add(slab(57, 71, -58, 58, -.014, .011, "paint", .005), slab(62, 65.5, -44, 44, .008, .0135, "glow", 0), slab(68, 72.5, -52, 52, -.004, .017, "steel", .003)); add(slab(-89.5, -70, -112, 112, -.012, .006, "paint", .003), slab(-78, -61, -60, 60, -.014, .010, "paint", .005), slab(-73, -66, -18, 18, .007, .014, "brass", .002))

def pack():
    O = [(-.120, -.300), (-.400, -.310), (-.455, -.262), (-.462, -.090), (-.408, .080), (-.400, .215), (-.300, .325), (-.140, .338)]      # 侧面外轮廓：从腰到肩
    X = .200; c = (-.27, .0); inset = lambda k: [(c[0] + (z - c[0]) * k, c[1] + (y - c[1]) * k) for z, y in O]
    # 背板、内胆
    add(bevel(prof([(-.090, -.290), (-.095, .310), (-.150, .335), (-.150, -.300)], -.185, .185, "polymer"), .008), bevel(prof([(-.145, -.27), (-.300, -.27), (-.330, -.10), (-.280, .10), (-.270, .24), (-.145, .30)], -.168, .168, "polymer"), .008))
    add(*D(*[bevel(box(-.092, -.080, y - .03, y + .03, -.14, .14, "polymer"), .006) for y in (-.20, -.08, .04, .16)]))
    # 两侧的框：一整圈，中间掏空镶玻璃
    for s in (1, -1):
        f = cut(prof(O, *sorted((s * .158, s * X)), "paint"), prof(inset(.80), *sorted((s * .14, s * .22)), "paint")); add(bevel(f, .006)); q = inset(.79)
        add(orient(mesh("side", [B(z, y, s * (X - .010)) for z, y in q], [list(range(len(q)))], "glass"), (c[0], 0, 0)))
        def inside(z, y, q=q): return all((b[0] - a[0]) * (y - a[1]) - (b[1] - a[1]) * (z - a[0]) < 0 for a, b in zip(q, q[1:] + q[:1]))
        def S(u, v, s=s): return B(-.46 + u, -.29 + v, s * (X - .012)), B(0, 0, s)
        add(*layers(S, .34, .60, 511 + s, (.0125, .0080, .0042), lambda z, y, x: not inside(z, y)))
        add(*D(*[pin(z, y, s * (X - .002), s * (X + .004), .0065, "steel", n=6) for z, y in inset(.905)]))
        # 背带扣和侧面气瓶
        add(bevel(box(-.30, -.25, -.21, .02, *sorted((s * (X + .001), s * (X + .012))), "steel"), .003)); add(tube([(-.275, -.215, s * (X + .030)), (-.275, -.10, s * (X + .032)), (-.275, .025, s * (X + .030))], .028, "trim", 8 if LOD else 18, flat=1)); add(*D(*[tube([(-.275, y, s * (X + .030)), (-.275, y + .012, s * (X + .030))], .0305, "brass", 18) for y in (-.19, -.02)]))
    # 横梁把两个框连起来
    for (z, y), r in zip(O[1:], (.014, .016, .013, .013, .016, .018, .012)): add(pin(z * .985, y * .985, -.165, .165, r, "steel", n=8 if LOD else 18))
    add(*[bevel(box(z - .010, z + .010, y - .012, y + .012, -.162, .162, "paint"), .003) for z, y in ((-.455, -.176),)])
    # 正中的能量柱：玻璃筒、线圈、发光芯，从背后和头顶都看得到
    def rod(r, y0, y1, zone, n=24, cap=True): n = 10 if LOD else n; ring = lambda y: [B(-.372 + r * math.cos(6.2832 * k / n), y, r * math.sin(6.2832 * k / n)) for k in range(n)]; o = prism("rod", ring(y0), ring(y1), zone); [setattr(p, "use_smooth", len(p.vertices) == 4) for p in o.data.polygons]; return o
    add(rod(.017, -.235, .125, "glow"), *D(inner.ycoil(-.372, 0, -.215, .105, .031, .0040, 15, "brass")), *[bevel(rod(.058, a, b, "steel"), .003) for a, b in ((-.262, -.228), (.112, .150))], *[bevel(rod(.052, a, b, "paint"), .002) for a, b in ((-.080, -.058),)])
    # 背面和顶上的玻璃，沿轮廓折过去，碎钻长在里面，中间让出能量柱
    path = O[1:]; L = [0]
    for a, b in zip(path, path[1:]): L.append(L[-1] + math.dist(a, b))
    def at(v): v = min(max(v, 0), L[-1] - 1e-6); i = max(k for k in range(len(path) - 1) if L[k] <= v); a, b = path[i], path[i + 1]; t = (v - L[i]) / (L[i + 1] - L[i]); n = Vector((-(b[1] - a[1]), b[0] - a[0])).normalized(); n = n if n.x * -1 + n.y * (1 if a[1] > .1 else -1 if b[1] < -.25 else 0) > 0 else -n; return a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t, n
    pts = []
    for i in range(len(path) - 1): pts += [L[i] + (L[i + 1] - L[i]) * k / 4 for k in range(4)]
    pts.append(L[-1]); g = [B(at(v)[0], at(v)[1], x) for v in pts for x in (-.157, 0, .157)]; add(orient(mesh("back", g, [[k * 3 + i, k * 3 + i + 1, k * 3 + i + 4, k * 3 + i + 3] for k in range(len(pts) - 1) for i in (0, 1)], "glass"), (-.25, 0, 0)))
    def S(u, v): z, y, n = at(v); return B(z - n.x * .003, y - n.y * .003, -.155 + u), B(n.x, n.y, 0)
    wave = lambda y: .012 * math.sin(y * 60) + .007 * math.sin(y * 131); add(*layers(S, .310, L[-1], 541, (.0125, .0080, .0042), lambda z, y, x: abs(x) < .072 + wave(y) and -.25 < y < .16))
    # 顶上提手、下面两个卡扣
    add(pin(-.215, .374, -.066, .066, .011, "polymer", n=8 if LOD else 18), *[bevel(box(-.227, -.203, .318, .385, *sorted((q * .060, q * .078)), "steel"), .005) for q in (1, -1)], *[bevel(box(-.30, -.22, -.330, -.300, *sorted((s * .06, s * .12)), "steel"), .004) for s in (1, -1)])
    for s in (1, -1): add(tube([(z * 1.012, y * 1.012, s * .1785) for z, y in O[2:7]], .0042, "glow", 5 if LOD else 8))

(helmet if WHICH == "helmet" else pack)()
o = export.join(A); me = o.data; me.calc_loop_triangles(); print("TOTAL", WHICH, len(me.loop_triangles)); export.COL.update(shard=(.9, .93, 1, 1), flake=(1, .8, 1, 1), brass=(.8, .6, .25, 1), rim=(.3, .95, 1, 1), edge=(.8, .6, .4, 1), polyedge=(.3, .3, .35, 1), glassb=(.6, .8, 1, 1), smoke=(.2, .25, .3, 1))
for n in kit.ZONES: bpy.data.materials[n].diffuse_color = export.COL.get(n, (.5, .5, .5, 1))
if "view" in ARGS:
    bm = bmesh.new(); bm.from_mesh(me); bmesh.ops.delete(bm, geom=[f for f in bm.faces if kit.ZONES[f.material_index] in ("glass", "smoke", "glassb")], context='FACES'); bm.to_mesh(me); bm.free()
    s = bpy.context.scene; s.render.engine = 'BLENDER_WORKBENCH'; sh = s.display.shading; sh.light = 'STUDIO'; sh.color_type = 'MATERIAL'; sh.show_cavity = True; sh.cavity_type = 'BOTH'; s.render.resolution_x, s.render.resolution_y = 960, 720; w = bpy.data.worlds.new("w"); s.world = w; w.color = (.10, .11, .12); cam = bpy.data.objects.new('c', bpy.data.cameras.new('c')); bpy.context.collection.objects.link(cam); s.camera = cam; cam.data.type = 'ORTHO'
    C = Vector((0, 0, .08)) if WHICH == "helmet" else Vector((-.27, 0, 0)); cam.data.ortho_scale = .95 if WHICH == "helmet" else 1.05
    for n, d in (("top", (-.25, 0, 1)), ("back", (-1, .55, .7)), ("side", (.15, 1, .15)), ("front", (1, .5, .35))): d = Vector(d).normalized(); cam.location = C + d * 3; cam.rotation_euler = (-d).to_track_quat('-Z', 'Y').to_euler(); s.render.filepath = os.path.join(OUT, f"{WHICH}_{n}.png"); bpy.ops.render.render(write_still=True)
else:
    if not me.uv_layers: me.uv_layers.new(name="uv")
    export.write([A], [o], OUT, WHICH + ("c_lod" if LOD else "c"))
