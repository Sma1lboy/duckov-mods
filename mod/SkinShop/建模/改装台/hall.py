"""展示用的背景和主题图案。blender -b -P hall.py -- 输出目录 [采样]
每款：背景一张（虚的）、外圈和里圈各两张：金属原色（带透明）、晶体灰度（游戏里按皮肤颜色上色，叠亮）。"""
import bpy, math, os, sys, random
from mathutils import Vector, Matrix
A = sys.argv[sys.argv.index('--') + 1:]; OUT = A[0]; SPP = int(A[1]) if len(A) > 1 else 64; ONLY = A[2] if len(A) > 2 else ''
def fresh():
    bpy.ops.wm.read_factory_settings(use_empty=True); global S, M; S = bpy.context.scene; M = {}
    p = bpy.context.preferences.addons['cycles'].preferences; p.compute_device_type = 'OPTIX'; p.get_devices(); [setattr(d, 'use', True) for d in p.devices]; S.render.engine = 'CYCLES'; S.cycles.device = 'GPU'; S.cycles.samples = SPP; S.cycles.use_denoising = True; S.cycles.max_bounces = 10; S.cycles.transmission_bounces = 8; S.view_settings.view_transform = 'Standard'; w = bpy.data.worlds.new('w'); S.world = w; w.use_nodes = True; w.node_tree.nodes['Background'].inputs[0].default_value = (0, 0, 0, 1)
def mat(n, col=(.5, .5, .5), rough=.3, metal=0, trans=0, emit=0, ior=1.5, noise=0, dens=None):
    if n in M: return M[n]
    m = bpy.data.materials.new(n); m.use_nodes = True; N, L = m.node_tree.nodes, m.node_tree.links; p = N['Principled BSDF']; p.inputs['Base Color'].default_value = (*col, 1); p.inputs['Roughness'].default_value = rough; p.inputs['Metallic'].default_value = metal; p.inputs['Transmission Weight'].default_value = trans; p.inputs['IOR'].default_value = ior
    if emit: p.inputs['Emission Color'].default_value = (*col, 1); p.inputs['Emission Strength'].default_value = emit
    if noise: t = N.new('ShaderNodeTexNoise'); t.inputs['Scale'].default_value = noise; t.inputs['Detail'].default_value = 6; r = N.new('ShaderNodeMapRange'); r.inputs[1].default_value, r.inputs[2].default_value, r.inputs[3].default_value, r.inputs[4].default_value = .35, .7, rough - .08, rough + .2; L.new(t.outputs[0], r.inputs[0]); L.new(r.outputs[0], p.inputs['Roughness']); b = N.new('ShaderNodeBump'); b.inputs['Strength'].default_value = .15; b.inputs['Distance'].default_value = .01; L.new(t.outputs[0], b.inputs['Height']); L.new(b.outputs[0], p.inputs['Normal'])
    M[n] = m; return m
def put(vs, fs, m, tag='', bev=0, smooth=False):
    me = bpy.data.meshes.new('m'); me.from_pydata(vs, [], fs); o = bpy.data.objects.new('m', me); S.collection.objects.link(o); me.materials.append(m); o['类'] = tag
    if bev: b = o.modifiers.new('b', 'BEVEL'); b.width = bev; b.segments = 2; b.limit_method = 'ANGLE'
    for p in me.polygons: p.use_smooth = smooth
    return o
def poly(P, z0, z1, m, tag='', bev=.006): n = len(P); a = sum(P[i][0] * P[(i + 1) % n][1] - P[(i + 1) % n][0] * P[i][1] for i in range(n)); P = P if a > 0 else P[::-1]; return put([(x, y, z0) for x, y in P] + [(x, y, z1) for x, y in P], [list(range(n))[::-1], [i + n for i in range(n)]] + [[i, (i + 1) % n, (i + 1) % n + n, i + n] for i in range(n)], m, tag, bev)
def ring(r0, r1, z0, z1, m, tag='', n=160, a0=0., a1=360., bev=.006):
    full = a1 - a0 >= 360; k = n if full else n + 1; vs = []; fs = []
    for i in range(k): a = math.radians(a0 + (a1 - a0) * i / n); c, s = math.cos(a), math.sin(a); vs += [(r0 * c, r0 * s, z0), (r1 * c, r1 * s, z0), (r1 * c, r1 * s, z1), (r0 * c, r0 * s, z1)]
    for i in range(n): j = (i + 1) % k; fs += [[i * 4 + e, i * 4 + (e + 1) % 4, j * 4 + (e + 1) % 4, j * 4 + e] for e in range(4)]
    if not full: fs += [[0, 3, 2, 1], [n * 4 + e for e in range(4)]]
    o = put(vs, fs, m, tag, 0); o.data.validate(); import bmesh; b = bmesh.new(); b.from_mesh(o.data); bmesh.ops.recalc_face_normals(b, faces=b.faces); b.to_mesh(o.data); b.free()
    if bev: q = o.modifiers.new('b', 'BEVEL'); q.width = bev; q.segments = 2; q.limit_method = 'ANGLE'; q.angle_limit = math.radians(40)
    return o
def disc(x, y, r, z0, z1, m, tag='', n=40, bev=.006): return poly([(x + r * math.cos(2 * math.pi * i / n), y + r * math.sin(2 * math.pi * i / n)) for i in range(n)], z0, z1, m, tag, bev)
def ball(x, y, z, r, m, tag=''): bpy.ops.mesh.primitive_uv_sphere_add(segments=32, ring_count=16, radius=r, location=(x, y, z)); o = bpy.context.object; o.data.materials.append(m); o['类'] = tag; bpy.ops.object.shade_smooth(); return o
def tube(P, r, m, tag='', radii=None, cyc=False):
    c = bpy.data.curves.new('c', 'CURVE'); c.dimensions = '3D'; c.bevel_depth = r; c.bevel_resolution = 4; c.resolution_u = 8; s = c.splines.new('NURBS'); s.points.add(len(P) - 1); s.use_endpoint_u = not cyc; s.use_cyclic_u = cyc; s.order_u = 4
    for i, q in enumerate(P): s.points[i].co = (*q, 1); s.points[i].radius = radii[i] if radii else 1
    c.materials.append(m); o = bpy.data.objects.new('c', c); S.collection.objects.link(o); o['类'] = tag; return o
def shard(base, d, L, r, m, tag='', n=6, rnd=None):
    """一根晶柱：底细、中粗、尖头歪一点。"""
    rnd = rnd or random; d = Vector(d).normalized(); u = d.orthogonal().normalized(); v = d.cross(u); vs = []; b = Vector(base); tip = b + d * L + u * (rnd.random() - .5) * r * .7
    for t, k in ((0, .72), (.72, 1.0)):
        for i in range(n): a = 2 * math.pi * i / n; q = r * k * (.86 + .28 * math.sin(i * 2.4 + 1)); vs.append(b + d * L * t + (u * math.cos(a) + v * math.sin(a)) * q)
    vs.append(tip); return put(vs, [list(range(n))[::-1]] + [[i, (i + 1) % n, (i + 1) % n + n, i + n] for i in range(n)] + [[i + n, (i + 1) % n + n, 2 * n] for i in range(n)], m, tag, r * .04)
def gear(r, th, n, z0, z1, m, tag='', x=0, y=0, hole=0, turn=0):
    P = []; w = 2 * math.pi / n
    for i in range(n): a = i * w + turn; P += [((r - th) * math.cos(a - w * .30), (r - th) * math.sin(a - w * .30)), (r * math.cos(a - w * .16), r * math.sin(a - w * .16)), (r * math.cos(a + w * .16), r * math.sin(a + w * .16)), ((r - th) * math.cos(a + w * .30), (r - th) * math.sin(a + w * .30))]
    P = [(x + a, y + b) for a, b in P]
    if not hole: return poly(P, z0, z1, m, tag, .004)
    k = len(P); I = [(x + hole * math.cos(math.atan2(b - y, a - x)), y + hole * math.sin(math.atan2(b - y, a - x))) for a, b in P]; vs = [(a, b, z0) for a, b in P] + [(a, b, z1) for a, b in P] + [(a, b, z0) for a, b in I] + [(a, b, z1) for a, b in I]; fs = []
    for i in range(k): j = (i + 1) % k; fs += [[i, j, j + k, i + k], [i + k, j + k, j + 3 * k, i + 3 * k], [j + 2 * k, i + 2 * k, i + 3 * k, j + 3 * k], [j, i, i + 2 * k, j + 2 * k]]
    return put(vs, fs, m, tag, .004)
def area(at, to, size, power, col=(1, 1, 1), sy=None):
    l = bpy.data.lights.new('l', 'AREA'); l.energy = power; l.color = col; l.size = size
    if sy: l.shape = 'RECTANGLE'; l.size_y = sy
    o = bpy.data.objects.new('l', l); S.collection.objects.link(o); o.location = at; o.rotation_euler = (Vector(to) - Vector(at)).to_track_quat('-Z', 'Y').to_euler(); o.visible_camera = False; return o
def cam(at, to, fov, focus=None, fstop=1.0, ortho=0):
    c = bpy.data.objects.new('c', bpy.data.cameras.new('c')); S.collection.objects.link(c); c.location = at; c.rotation_euler = (Vector(to) - Vector(at)).to_track_quat('-Z', 'Y').to_euler(); S.camera = c
    if ortho: c.data.type = 'ORTHO'; c.data.ortho_scale = ortho
    else: c.data.angle = math.radians(fov)
    if focus: c.data.dof.use_dof = True; c.data.dof.focus_distance = focus; c.data.dof.aperture_fstop = fstop; c.data.dof.aperture_blades = 6
def shoot(n, w, h, alpha=False): S.render.film_transparent = alpha; s = S.render.image_settings; s.file_format = 'OPEN_EXR'; s.color_depth = '16'; s.color_mode = 'RGBA'; S.render.resolution_x, S.render.resolution_y = w, h; S.render.filepath = os.path.join(OUT, n + '.exr'); bpy.ops.render.render(write_still=True); print('SHOT', n, flush=True)
def medal(name, build):
    """正面拍图案：外圈、里圈各拍两遍，一遍只要金属，一遍只要晶体。"""
    for part in ('外', '里'):
        fresh(); build(part); cam((0, 0, 6), (0, 0, 0), 0, ortho=2.36); area((-2.4, 2.2, 3), (0, 0, 0), 1.2, 210, (1, .97, .93)); area((2.6, -1.2, 1.6), (0, 0, 0), .4, 60, (.8, .9, 1), 3); area((0, 3, .7), (0, 0, 0), 3, 60, sy=.2); area((0, 0, -2), (0, 0, 0), 2.4, 60)
        for k in ('金', '晶'):
            for o in S.objects:
                if o.type in ('MESH', 'CURVE'): o.visible_camera = (o.get('类') == '晶') == (k == '晶'); o.is_holdout = False
            shoot(f'章_{name}_{part}_{k}', 1024, 1024, True)
def storm(part):
    rnd = random.Random(4); st = mat('st', (.55, .58, .62), .24, 1, noise=9); dk = mat('dk', (.06, .065, .075), .4, .9, noise=7); g = mat('g', (.92, .95, 1), .02, 0, 1, ior=1.75)
    if part == '外':
        ring(.70, .76, -.03, .05, st); ring(.80, .815, -.01, .03, dk); ring(.655, .668, .0, .04, dk)
        for i in range(30):
            a = 2 * math.pi * i / 30 + rnd.uniform(-.03, .03); L = (.30 if i % 5 == 0 else .20 if i % 5 in (1, 4) else .13) * rnd.uniform(.9, 1.12); d = (math.cos(a), math.sin(a), .10); shard((.76 * d[0], .76 * d[1], .02), d, L, .034 if i % 5 == 0 else .024, g, '晶', 6, rnd)
        for i in range(60): a = 2 * math.pi * i / 60; poly([(q * math.cos(a) - w * math.sin(a), q * math.sin(a) + w * math.cos(a)) for q, w in ((.775, -.004), (.795, -.004), (.795, .004), (.775, .004))], 0, .025, st, bev=.001)
    else:
        for i in range(6):
            a = math.pi / 3 * i; c, s = math.cos(a), math.sin(a); at = lambda x, y: (x * c - y * s, x * s + y * c); poly([at(.17, 0), at(.36, .085), at(.60, 0), at(.36, -.085)], 0, .07, g, '晶', .018); poly([at(.14, 0), at(.36, .108), at(.635, 0), at(.36, -.108)], -.05, -.005, st, '', .008)
            b = a + math.pi / 6; c2, s2 = math.cos(b), math.sin(b); a2 = lambda x, y: (x * c2 - y * s2, x * s2 + y * c2); poly([a2(.16, 0), a2(.27, .035), a2(.44, 0), a2(.27, -.035)], .0, .04, g, '晶', .01)
        disc(0, 0, .12, -.02, .06, dk, n=6); disc(0, 0, .085, .06, .12, g, '晶', 6, .02)
def amber(part):
    br = mat('br', (.72, .47, .19), .24, 1, noise=11); st = mat('st', (.42, .33, .24), .32, 1, noise=9); g = mat('g', (1, .97, .92), .03, 0, 1, ior=1.54)
    if part == '外':
        gear(1.10, .055, 72, -.03, .03, br, hole=.90); ring(.84, .872, .0, .055, st)
        for i in range(12): a = math.pi / 6 * i; x, y = .985 * math.cos(a), .985 * math.sin(a); disc(x, y, .052, .03, .045, st); ball(x, y, .055, .042, g, '晶')
        for i in range(12): a = math.pi / 6 * (i + .5); disc(.985 * math.cos(a), .985 * math.sin(a), .016, .03, .046, st, n=6, bev=.002)
    else:
        gear(.76, .15, 15, -.02, .02, br, hole=.54, turn=.1)      # 擒纵轮
        for i in range(4): a = math.pi / 2 * i + .4; c, s = math.cos(a), math.sin(a); poly([(x * c - y * s, x * s + y * c) for x, y in ((.08, -.04), (.56, -.024), (.56, .024), (.08, .04))], -.015, .016, br)
        P = [((.06 + .021 * t / 4) * math.cos(t * .42), (.06 + .021 * t / 4) * math.sin(t * .42), .055) for t in range(76)]; tube(P, .0055, st)      # 游丝
        disc(0, 0, .085, .016, .05, st); ball(0, 0, .075, .060, g, '晶'); gear(.30, .035, 22, .02, .045, st, x=.66, y=.30, hole=.17); ball(.66, .30, .04, .045, g, '晶')
def xray(part):
    st = mat('st', (.50, .53, .56), .28, 1, noise=9); dk = mat('dk', (.035, .038, .042), .42, .6, noise=7); g = mat('g', (1, 1, 1), .4, 0, 0, emit=1.0); g2 = mat('g2', (1, 1, 1), .4, 0, 0, emit=.32)
    if part == '外':
        ring(.86, 1.06, -.04, .02, dk); ring(1.06, 1.085, -.05, .05, st); ring(.84, .86, -.05, .05, st)
        for i in range(48): a0 = i * 7.5 + .8; (ring(.90, .985, .02, .035, g if i % 8 == 0 else g2, '晶', 4, a0, a0 + 5.9, .003) if i % 8 < 5 else ring(.90, .985, .02, .032, st, '', 4, a0, a0 + 5.9, .003))
        for i in range(144): a = math.radians(i * 2.5); q = .035 if i % 6 == 0 else .018; poly([(r * math.cos(a) - w * math.sin(a), r * math.sin(a) + w * math.cos(a)) for r, w in ((1.045 - q, -.002), (1.045, -.002), (1.045, .002), (1.045 - q, .002))], .02, .024, g, '晶', 0)
    else:      # X 光片里的鸭子骨架
        T = lambda P, r, rad=None, k=g2: tube([(x * 1.12, y * 1.12 - .02, z) for x, y, z in P], r, k, '晶', rad); ring(.775, .790, -.01, .01, st)
        T([(-.36, .40, 0), (-.29, .455, 0), (-.20, .44, 0), (-.165, .37, 0), (-.20, .31, 0), (-.29, .305, 0), (-.36, .34, 0), (-.37, .38, 0)], .014, k=g); disc(-.30 * 1.12, .385 * 1.12 - .02, .030, 0, .01, g, '晶'); T([(-.35, .395, 0), (-.46, .372, 0), (-.565, .345, 0), (-.60, .345, 0)], .016, [1.3, 1, .8, .7], g); T([(-.34, .325, 0), (-.45, .322, 0), (-.56, .325, 0)], .012, [1.2, 1, .8])
        neck = [(-.18, .33), (-.135, .26), (-.125, .18), (-.15, .10), (-.165, .02), (-.13, -.05), (-.05, -.075), (.05, -.06), (.15, -.045), (.25, -.03), (.34, .0), (.42, .045), (.47, .085)]
        for i in range(len(neck) - 1):
            for t in (0, .5): x = neck[i][0] + (neck[i + 1][0] - neck[i][0]) * t; y = neck[i][1] + (neck[i + 1][1] - neck[i][1]) * t; ball(x * 1.12, y * 1.12 - .02, 0, .0215 if i < 6 else .024, g if t == 0 else g2, '晶')
        for i in range(7): x = -.10 + i * .055; T([(x, -.07 + i * .006, 0), (x + .045, -.15, .02), (x + .035, -.245 + abs(i - 3) * .012, .02), (x - .015, -.305 + abs(i - 3) * .02, 0)], .0075)
        T([(-.15, -.15, 0), (-.13, -.30, 0), (0, -.365, 0), (.14, -.33, 0), (.24, -.25, 0)], .015, [.8, 1.2, 1.4, 1.2, .7], g); T([(-.10, -.06, .03), (.03, -.01, .03), (.13, .055, .03)], .015, k=g); T([(.13, .055, .03), (.03, .09, .03), (-.02, .115, .03)], .010); T([(-.02, .115, .03), (.12, .15, .03), (.30, .135, .03)], .008)
        for i in range(5): T([(.02 + i * .05, .125 + i * .004, .03), (.14 + i * .055, .085, .03), (.28 + i * .05, .055 + i * .012, .03)], .004)
        for s in (0, .13): T([(.16 + s, -.06, 0), (.11 + s, -.20, 0), (.14 + s, -.32, 0)], .012, k=g); T([(.14 + s, -.32, 0), (.17 + s, -.42, 0), (.135 + s, -.50, 0)], .010); [T([(.135 + s, -.50, 0), (.135 + s - .11 + e * .045, -.545 - .012 * e, 0)] * 2, .007) for e in range(3)]
def bg(name):
    fresh(); rnd = random.Random({'storm': 2, 'amber': 5, 'xray': 9}[name])
    if name == 'storm':
        g = mat('g', (.9, .94, 1), .05, 0, 1, ior=1.6); r = mat('r', (.035, .037, .042), .5, .2, noise=5); put([(-9, 4, -3), (9, 4, -3), (9, 4, 7), (-9, 4, 7)], [[0, 1, 2, 3]], r); put([(-9, -3, -1.5), (9, -3, -1.5), (9, 5, -1.5), (-9, 5, -1.5)], [[0, 1, 2, 3]], r)
        for i in range(60):
            x = rnd.uniform(-4.2, 4.2); y = rnd.uniform(1.2, 3.6); up = rnd.random() < .72; z = -1.5 if up else 2.6; d = (rnd.uniform(-.45, .45) - x * .05, rnd.uniform(-.3, .2), 1 if up else -1); shard((x, y, z), d, rnd.uniform(.5, 2.0) * (1 if abs(x) > 1.2 else .65), rnd.uniform(.07, .22), g, rnd=rnd)
        area((-3.5, 3.6, 1.2), (0, 1, 0), 1.0, 320); area((3.8, 3.4, 2.2), (0, 1, 0), .8, 180); area((0, 3.8, -1.2), (0, 0, 1), 5, 150, sy=.3); cam((0, -5, .35), (0, 2, .35), 42, 2.6, .34)
    elif name == 'amber':
        br = mat('br', (.6, .38, .15), .3, 1, noise=9); g = mat('g', (1, .72, .34), .06, 0, .92, ior=1.54, noise=4); w = mat('w', (.07, .038, .018), .55, 0, noise=6); [put([(-6, 1.0, z), (6, 1.0, z), (6, 3.4, z), (-6, 3.4, z), (-6, 1.0, z - .09), (6, 1.0, z - .09), (6, 3.4, z - .09), (-6, 3.4, z - .09)], [[0, 1, 2, 3], [7, 6, 5, 4], [0, 4, 5, 1]], w, '', .01) for z in (-1.0, .35, 1.7)]; put([(-9, 3.5, -4), (9, 3.5, -4), (9, 3.5, 6), (-9, 3.5, 6)], [[0, 1, 2, 3]], w)
        for z in (-1.0, .35, 1.7):
            for i in range(11):
                x = -4.4 + i * .86 + rnd.uniform(-.2, .2); y = rnd.uniform(1.5, 2.8); r = rnd.uniform(.16, .34)
                if rnd.random() < .6: o = ball(x, y, z + r * .8, r, g); o.scale = (1, .9, rnd.uniform(.75, 1.25))
                else: o = gear(r * 1.3, r * .18, rnd.randint(14, 26), -.04, .04, br, hole=r * .7); o.location = (x, y, z + r * 1.3); o.rotation_euler = (math.radians(90), 0, rnd.uniform(-.3, .3))
        area((-3, 3.2, 1.2), (0, 1, .4), .7, 210, (1, .72, .4)); area((3.2, 3.2, -.2), (0, 1, .4), .6, 170, (1, .7, .38)); area((0, -1, 3.8), (0, 2, 0), 2, 90, (1, .84, .62)); area((.6, 3.2, 1.35), (0, 0, .5), 4, 90, (1, .66, .3), .1); cam((0, -5, .4), (0, 2, .4), 40, 2.6, .36)
    else:
        dk = mat('dk', (.03, .033, .036), .45, .5, noise=6); f = mat('f', (.62, .76, .84), .5, emit=.55); f2 = mat('f2', (.62, .76, .84), .5, emit=.13); fr = mat('fr', (.35, .37, .4), .3, 1, noise=8); put([(-9, 3.4, -4), (9, 3.4, -4), (9, 3.4, 6), (-9, 3.4, 6)], [[0, 1, 2, 3]], dk); put([(-9, -3, -1.6), (9, -3, -1.6), (9, 5, -1.6), (-9, 5, -1.6)], [[0, 1, 2, 3]], mat('fl', (.05, .055, .06), .16, .3))
        for i in range(9):
            for j, z in enumerate((-.62, .72, 2.06)):
                x = -4.6 + i * 1.15; o = poly([(-.48, -.56), (.48, -.56), (.48, .56), (-.48, .56)], 0, .03, f if rnd.random() < .40 else f2, '', .01); o.location = (x, 3.2, z); o.rotation_euler = (math.radians(90), 0, 0); o = poly([(-.54, -.62), (.54, -.62), (.54, .62), (-.54, .62)], -.05, -.01, fr, '', .02); o.location = (x, 3.2, z); o.rotation_euler = (math.radians(90), 0, 0)
                for k in range(rnd.randint(2, 5)): r = rnd.uniform(.05, .16); o = gear(r, r * .2, 14, 0, .01, dk, hole=r * .55); o.location = (x + rnd.uniform(-.3, .3), 3.155, z + rnd.uniform(-.4, .4)); o.rotation_euler = (math.radians(90), 0, 0)
        for x in (-3.4, 3.1): ring(.8, 1.0, -.2, .2, fr).matrix_world = Matrix.Translation((x, 1.6, -.4)) @ Matrix.Rotation(math.radians(75), 4, 'X') @ Matrix.Rotation(math.radians(20), 4, 'Y')
        area((-3, 0, 3.6), (0, 2, 0), 1.2, 60, (.8, .92, 1)); area((3, -1, 2), (0, 2, 0), .8, 24, (.8, .92, 1)); cam((0, -5, .4), (0, 2, .4), 40, 2.6, .42)
    shoot('景_' + name, 1600, 900)
for n, b in (('storm', storm), ('amber', amber), ('xray', xray)):
    if ONLY and ONLY != n: continue
    medal(n, b); bg(n)
