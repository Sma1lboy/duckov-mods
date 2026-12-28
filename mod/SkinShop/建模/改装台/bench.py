"""改装台：鸭棚工坊用旧铣床台面改的转台。全部脚本建模，没有用别的游戏的模型、图案、文字。
blender -b --factory-startup -P bench.py -- 输出目录 样张|烘 [宽] [采样]
世界：X 右，Y 往里，Z 上，单位米。台面在 Z=0。
"""
import bpy, bmesh, math, os, sys, random
from mathutils import Vector, Matrix
A = sys.argv[sys.argv.index('--') + 1:]; OUT, MODE = A[0], A[1]; W = int(A[2]) if len(A) > 2 else 1280; SPP = int(A[3]) if len(A) > 3 else 64
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE); FONT = os.path.join(os.environ.get('FONTS', HERE), 'NotoBlack.ttf')
R = 0.70; random.seed(3)
bpy.ops.wm.read_factory_settings(use_empty=True); S = bpy.context.scene

# ---------- 材质 ----------
def mat(name, col, rough=.4, metal=1.0, wear=0.0, bare=(.55, .56, .57), grime=.5, scale=9.0, brushed=0, emit=None, bump=.12):
    """带磨损的材质：棱上露底、凹处积灰、表面有拉丝和细划痕。"""
    m = bpy.data.materials.new(name); m.use_nodes = True; N, L = m.node_tree.nodes, m.node_tree.links; N.clear(); out = N.new('ShaderNodeOutputMaterial'); p = N.new('ShaderNodeBsdfPrincipled'); L.new(p.outputs[0], out.inputs[0])
    if emit: p.inputs['Base Color'].default_value = (0, 0, 0, 1); p.inputs['Emission Color'].default_value = (*emit[0], 1); p.inputs['Emission Strength'].default_value = emit[1]; return m
    co = N.new('ShaderNodeNewGeometry'); mp = N.new('ShaderNodeMapping'); L.new(co.outputs['Position'], mp.inputs[0]); mp.inputs['Scale'].default_value = (1, 1, 1) if not brushed else (1, 26, 26) if brushed == 1 else (26, 1, 26)
    def noise(s, d=6, src=mp): n = N.new('ShaderNodeTexNoise'); n.inputs['Scale'].default_value = s; n.inputs['Detail'].default_value = d; n.inputs['Roughness'].default_value = .62; L.new(src.outputs[0], n.inputs['Vector']); return n.outputs[0]
    def ramp(x, a, b, lo=0., hi=1.): r = N.new('ShaderNodeMapRange'); r.inputs[1].default_value, r.inputs[2].default_value, r.inputs[3].default_value, r.inputs[4].default_value = a, b, lo, hi; r.interpolation_type = 'SMOOTHSTEP'; L.new(x, r.inputs[0]); return r.outputs[0]
    def mul(a, b, op='MULTIPLY'):
        k = N.new('ShaderNodeMath'); k.operation = op; k.use_clamp = True
        for i, x in enumerate((a, b)): (setattr(k.inputs[i], 'default_value', x) if isinstance(x, (int, float)) else L.new(x, k.inputs[i]))
        return k.outputs[0]
    def mix(f, a, b):
        k = N.new('ShaderNodeMix'); k.data_type = 'RGBA'
        (setattr(k.inputs[0], 'default_value', f) if isinstance(f, (int, float)) else L.new(f, k.inputs[0]))
        for i, x in ((6, a), (7, b)): (setattr(k.inputs[i], 'default_value', (*x, 1)) if isinstance(x, tuple) else L.new(x, k.inputs[i]))
        return k.outputs[2]
    big = noise(scale); fine = noise(scale * 48, 2); dark = tuple(c * .35 for c in col); base = mix(ramp(big, .35, .75), col, tuple(min(1, c * 1.10 + .002) for c in col))
    ao = N.new('ShaderNodeAmbientOcclusion'); ao.samples = 8; ao.inputs['Distance'].default_value = .018; ed = N.new('ShaderNodeAmbientOcclusion'); ed.samples = 8; ed.inside = True; ed.only_local = True; ed.inputs['Distance'].default_value = .0045
    dirt = mul(ramp(ao.outputs['AO'], .95, .45), mul(ramp(big, .3, .7, .8, 1), grime * .7)); base = mix(dirt, base, (.012, .011, .010)); e = mul(ramp(ed.outputs['AO'], .97, .72), ramp(noise(scale * 14, 3), .46, .66)); e = mul(e, wear); sm = N.new('ShaderNodeMapping'); L.new(co.outputs['Position'], sm.inputs[0]); sm.inputs['Rotation'].default_value = (0, 0, .5); sm.inputs['Scale'].default_value = (4, 150, 60); s2 = N.new('ShaderNodeMapping'); L.new(co.outputs['Position'], s2.inputs[0]); s2.inputs['Rotation'].default_value = (0, 0, -.9); s2.inputs['Scale'].default_value = (3, 190, 60)
    scr = mul(mul(ramp(noise(2.2, 1, sm), .70, .76), ramp(noise(1.7, 1, s2), .71, .77), 'ADD'), mul(ramp(big, .45, .7), wear * .5)); e = mul(e, scr, 'ADD'); base = mix(e, base, bare)
    L.new(base, p.inputs['Base Color']); mm = N.new('ShaderNodeMath'); mm.operation = 'MAXIMUM'; mm.inputs[0].default_value = metal; L.new(e, mm.inputs[1]); L.new(mm.outputs[0], p.inputs['Metallic'])
    ro = N.new('ShaderNodeMath'); ro.operation = 'ADD'; ro.use_clamp = True; L.new(ramp(fine, .3, .7, rough - .035, rough + .045), ro.inputs[0]); L.new(mul(dirt, .3), ro.inputs[1]); L.new(ro.outputs[0], p.inputs['Roughness'])
    bv = N.new('ShaderNodeBevel'); bv.samples = 4; bv.inputs['Radius'].default_value = .0012; bp = N.new('ShaderNodeBump'); bp.inputs['Strength'].default_value = bump; bp.inputs['Distance'].default_value = .002; L.new(fine, bp.inputs['Height']); L.new(bv.outputs[0], bp.inputs['Normal']); L.new(bp.outputs[0], p.inputs['Normal']); return m
M = dict(
    plate=mat('plate', (.105, .112, .120), .36, 1, .55, grime=.55, brushed=1),            # 发蓝的铣台钢
    panel=mat('panel', (.050, .054, .058), .42, .95, .45, grime=.35, brushed=1, bump=.05),
    chrome=mat('chrome', (.50, .51, .52), .17, 1, .05, grime=.15, scale=5, bump=.012),
    iron=mat('iron', (.030, .031, .033), .55, .85, .55, bare=(.30, .30, .31), grime=.6, bump=.3),
    olive=mat('olive', (.052, .066, .036), .42, .0, .95, bare=(.36, .36, .35), grime=.8, bump=.2),   # 军绿漆，棱上露铁
    rubber=mat('rubber', (.012, .012, .013), .62, 0, .0, grime=.2, bump=.5, scale=40),
    brass=mat('brass', (.62, .40, .16), .28, 1, .5, bare=(.95, .72, .38), grime=.6, bump=.03),
    cream=mat('cream', (.74, .66, .48), .55, 0, 0, grime=.12, bump=0), ink=mat('ink', (.42, .43, .42), .6, 0, 0, grime=.5), inkO=mat('inkO', (.62, .20, .035), .6, 0, 0, grime=.5),
    glass=mat('glass', (.02, .03, .035), .08, 0, 0, grime=0, bump=0), hole=mat('hole', (.002, .002, .002), .9, 0, 0, grime=0, bump=0),
    tube=mat('tube', (1, 1, 1), emit=((1, 1, 1), 0)), led=mat('led', (1, 1, 1), emit=((.25, .85, 1), 0)), ledR=mat('ledR', (1, 1, 1), emit=((1, .12, .04), 0)), dial=mat('dial', (1, 1, 1), emit=((1, .72, .34), 0)), bulb=mat('bulb', (1, 1, 1), emit=((1, .80, .52), 0)), strip=mat('strip', (1, 1, 1), emit=((1, 1, 1), 0)), bar=mat('bar', (1, 1, 1), emit=((1, .97, .92), 0)))

# ---------- 小工具 ----------
def put(me, name, m, group='台'):
    o = bpy.data.objects.new(name, me); S.collection.objects.link(o); me.materials.append(M[m] if isinstance(m, str) else m); o['组'] = group; return o
def bev(o, w=.002, seg=2):
    if w: b = o.modifiers.new('b', 'BEVEL'); b.width = w; b.segments = seg; b.limit_method = 'ANGLE'; b.angle_limit = math.radians(40); b.harden_normals = False
    for p in o.data.polygons: p.use_smooth = False
    return o
def poly(pts, z0, z1, m, w=.002, name='poly', group='台'):
    """俯视轮廓拉出厚度。"""
    me = bpy.data.meshes.new(name); n = len(pts); a = sum(pts[i][0] * pts[(i + 1) % n][1] - pts[(i + 1) % n][0] * pts[i][1] for i in range(n)); pts = pts if a > 0 else pts[::-1]
    me.from_pydata([(x, y, z0) for x, y in pts] + [(x, y, z1) for x, y in pts], [], [list(range(n))[::-1], [i + n for i in range(n)]] + [[i, (i + 1) % n, (i + 1) % n + n, i + n] for i in range(n)]); return bev(put(me, name, m, group), w)
def rect(x, y, w, h, z0, z1, m, r=.01, bw=.002, rot=0, seg=4, **k):
    p = []; r = min(r, w / 2 - 1e-4, h / 2 - 1e-4)
    for cx, cy, a0 in ((w / 2 - r, h / 2 - r, 0), (-w / 2 + r, h / 2 - r, 90), (-w / 2 + r, -h / 2 + r, 180), (w / 2 - r, -h / 2 + r, 270)):
        for i in range(seg + 1): a = math.radians(a0 + 90 * i / seg); p.append((cx + r * math.cos(a), cy + r * math.sin(a)))
    c, s = math.cos(rot), math.sin(rot); return poly([(x + c * a - s * b, y + s * a + c * b) for a, b in p], z0, z1, m, bw, **k)
def cyl(x, y, r, z0, z1, m, n=24, bw=.0015, **k): return poly([(x + r * math.cos(2 * math.pi * i / n), y + r * math.sin(2 * math.pi * i / n)) for i in range(n)], z0, z1, m, bw, **k)
def lathe(prof, m, n=160, a0=0., a1=360., name='lathe', group='沿'):
    """绕中心转一圈：prof=[(半径,高)…]，从里到外。"""
    full = a1 - a0 >= 360; k = n if full else n + 1; vs = []; fs = []; q = len(prof)
    for i in range(k): a = math.radians(a0 + (a1 - a0) * i / n); vs += [(r * math.cos(a), r * math.sin(a), z) for r, z in prof]
    for i in range(n):
        j = (i + 1) % k
        for e in range(q - 1): fs.append([i * q + e, j * q + e, j * q + e + 1, i * q + e + 1][::-1])
    me = bpy.data.meshes.new(name); me.from_pydata(vs, [], fs); o = put(me, name, m, group)
    for p in me.polygons: p.use_smooth = True
    me.set_sharp_from_angle(angle=math.radians(28)); return o
def screw(x, y, z, r=.0085, m='chrome', hexa=True):
    cyl(x, y, r * 1.35, z - .002, z + .0012, 'panel', 24, .0006); cyl(x, y, r, z, z + r * .62, m, 28, r * .14)
    a = random.random() * 3; h = [(x + r * .52 * math.cos(a + math.pi / 3 * i), y + r * .52 * math.sin(a + math.pi / 3 * i)) for i in range(6)]; poly(h, z + r * .60, z + r * .63, 'hole', 0)
def text(s, x, y, z, size, m='ink', rot=0, align='LEFT', depth=.0003, spacing=1.0, group='台', thin=0):
    c = bpy.data.curves.new('t', 'FONT'); c.body = s; c.size = size; c.align_x = align; c.extrude = depth; c.space_character = spacing; c.offset = -thin
    try: c.font = bpy.data.fonts.load(FONT, check_existing=True)
    except RuntimeError: pass
    o = bpy.data.objects.new('t', c); S.collection.objects.link(o); o.location = (x, y, z); o.rotation_euler = (0, 0, rot); bpy.context.view_layer.update(); me = bpy.data.meshes.new_from_object(o.evaluated_get(bpy.context.evaluated_depsgraph_get())); me.materials.clear(); mw = o.matrix_world.copy(); bpy.data.objects.remove(o); q = put(me, 'text', m, group); q.matrix_world = mw; return q
def line(x0, y0, x1, y1, w, z, m='ink'):
    d = Vector((x1 - x0, y1 - y0)); L = d.length; return rect((x0 + x1) / 2, (y0 + y1) / 2, L, w, z - .0002, z + .0003, m, r=w * .1, bw=0, rot=math.atan2(d.y, d.x), seg=1)
def carve(o, cutters):
    for c in cutters: b = o.modifiers.new('c', 'BOOLEAN'); b.object = c; b.operation = 'DIFFERENCE'; b.solver = 'EXACT'; c.hide_render = True; c.hide_viewport = False; c['切'] = 1
    o.modifiers.move(0, len(o.modifiers) - 1); return o

# ---------- 台面 ----------
def floor():
    top = cyl(0, 0, R, -.05, 0, 'plate', 192, .003); cut = []
    for y in (.395,):      # T 形槽，铣床台面的样子
        L = math.sqrt(max(0, .655 ** 2 - y * y)) * 2; cut.append(rect(0, y, L, .020, -.030, .01, 'hole', .0095, 0)); rect(0, y, L - .02, .034, -.034, -.029, 'hole', .008, 0)
    cut.append(rect(.02, -.045, 1.10, .46, -.007, .01, 'hole', .03, 0))       # 胶垫的浅坑
    cut.append(cyl(.405, .420, .058, -.012, .01, 'hole', 48, 0)); cut.append(rect(-.105, -.415, .70, .170, -.006, .01, 'hole', .016, 0)); [cut.append(rect(0, y, math.sqrt(.62 ** 2 - y * y) * 2, .016, -.024, .01, 'hole', .0075, 0)) for y in (-.545,)]
    carve(top, cut)
    # 胶垫：压在枪底下，印着尺子和格子
    rect(.02, -.045, 1.088, .448, -.0065, .0015, 'rubber', .026, .0022); z = .0018
    for i in range(0, 53): x = -.50 + i * .02; h = .016 if i % 5 == 0 else .008; line(x, -.258, x, -.258 + h, .0009, z)
    for i in range(0): text(str(i * 10), -.497 + i * .1, -.240, z, .012)
    for x in (-.33, -.03, .27, .47): line(x, -.17, x, .155, .0006, z)
    for y in (-.155, .0, .15): line(-.49, y, .53, y, .0006, z)
    for x, y, a in ((-.505, .162, 0), (.545, .162, -90), (.545, -.252, 180), (-.505, -.21, 90)): pass
    # 固定块：两只 V 形托，枪搁在上面
    for x in (-.235, .30): rect(x, -.02, .036, .10, 0, .016, 'iron', .006, .003); rect(x, -.02, .022, .10, .016, .024, 'rubber', .006, .004); screw(x, -.082, .001, .007); screw(x, .043, .001, .007)
    # 读数槽：一块压低的黑铁板，磨损数字就印在这上面
    rect(-.105, -.415, .688, .158, -.04, -.0025, 'panel', .012, .002); [screw(-.105 + a * .327, -.415 + b * .062, -.0025, .0065) for a in (-1, 1) for b in (-1, 1)]
    for i in range(29): line(-.42 + i * .0225, -.488, -.42 + i * .0225, -.488 + (.010 if i % 4 else .017), .0011, -.0022)
    # 枪后面正中：一整块深色牌子，成品等级刻在这里
    rect(0, .440, .600, .320, -.03, .0045, 'chrome', .018, .0022); rect(0, .440, .584, .304, -.03, .0060, 'panel', .014, .0016); [screw(a * .277, .440 + b * .137, .006, .0062) for a in (-1, 1) for b in (-1, 1)]
    # 鸭掌铸牌
    PX, PY = .425, -.415
    rect(PX, PY, .235, .150, -.03, .006, 'panel', .012, .002); rect(PX, PY, .222, .137, -.02, .0085, 'iron', .010, .0016)
    def paw(cx, cy, s, rot):
        c, q = math.cos(rot), math.sin(rot); at = lambda a, b: (cx + s * (c * a - q * b), cy + s * (q * a + c * b)); P = []; T = ((136, .98), (91, 1.10), (46, .98)); O = -.34
        for k, (a, L) in enumerate(T):
            for d, l in ((7, .90), (4.5, .975), (0, 1), (-4.5, .975), (-7, .90)): P.append((L * l * math.cos(math.radians(a + d)), L * l * math.sin(math.radians(a + d)) + O))
            if k < 2:
                for u in range(1, 8): t = math.radians(a - 7 - 31 * u / 8); l = .90 - .11 * math.sin(math.pi * u / 8); P.append((l * math.cos(t), l * math.sin(t) + O))
        P += [(.20, .02 + O), (.11, -.10 + O), (.07, -.20 + O), (.0, -.235 + O), (-.07, -.20 + O), (-.11, -.10 + O), (-.20, .02 + O)]; poly([at(a, b) for a, b in P], .0083, .0112, 'brass', .0014)
        for a, L in T: x, y = at(0, O - .06); u, v = at(L * .55 * math.cos(math.radians(a)), L * .55 * math.sin(math.radians(a)) + O); m, n = at(L * .90 * math.cos(math.radians(a)), L * .90 * math.sin(math.radians(a)) + O); wire([(x, y, .0112), ((x + u) / 2, (y + v) / 2, .0118), (u, v, .0112), (m, n, .0098)], s * .062, 'brass', '台')
    paw(PX - .069, PY + .004, .052, .05); text('鸭棚', PX - .030, PY - .029, .0088, .142, 'cream', depth=.0004, spacing=1.03, thin=.0010); [screw(PX + a * .101, PY + b * .058, .0086, .0045) for a in (-1, 1) for b in (-1, 1)]
    # 表头
    gx, gy = .405, .420; cyl(gx, gy, .054, -.010, .010, 'chrome', 64, .004); cyl(gx, gy, .046, .010, .0108, 'dial', 48, 0); text('BAR', gx, gy - .0215, .0111, .010, 'hole', align='CENTER')
    for i in range(11): a = math.radians(220 - i * 26); line(gx + .036 * math.cos(a), gy + .036 * math.sin(a), gx + .043 * math.cos(a), gy + .043 * math.sin(a), .0016, .0112, 'hole')
    a = math.radians(118); line(gx - .010 * math.cos(a), gy - .010 * math.sin(a), gx + .037 * math.cos(a), gy + .037 * math.sin(a), .0026, .0118, 'inkO'); cyl(gx, gy, .005, .0108, .015, 'iron', 20, .001)
    # 面板、盖板：有高有低
    for x, y, w, h, t, m in ((-.425, .285, .20, .115, .005, 'panel'), (.468, .265, .175, .150, .004, 'panel'), (-.395, .420, .115, .115, .008, 'plate'), (-.02, -.602, .36, .052, .005, 'plate')):
        rect(x, y, w, h, -.03, t, m, .008, .0022); [screw(x + a * (w / 2 - .014), y + b * (h / 2 - .014), t, .0055) for a in (-1, 1) for b in (-1, 1)]
    for i in range(10): rect(-.4925 + i * .0150, .285, .0075, .075, .005, .014, 'iron', .003, .0012)
    rect(-.395, .425, .044, .064, .008, .014, 'iron', .006, .002); rect(-.395, .437, .026, .026, .014, .022, 'inkO', .005, .003)
    for i in range(4): cyl(.415 + i * .030, .312, .0048, .004, .0072, 'led' if i != 2 else 'ledR', 16, .001)
    for i in range(3): rect(.43 + i * .034, .252, .022, .040, .004, .012, 'iron', .004, .002); cyl(.43 + i * .034, .260, .006, .012, .019, 'chrome', 20, .0015)
    # 走线：从表头绕到台边
    def cable(P, r, m):
        c = bpy.data.curves.new('w', 'CURVE'); c.dimensions = '3D'; c.bevel_depth = r; c.bevel_resolution = 3; s = c.splines.new('NURBS'); s.points.add(len(P) - 1); s.use_endpoint_u = True; s.order_u = 4
        for i, q in enumerate(P): s.points[i].co = (*q, 1)
        o = bpy.data.objects.new('w', c); S.collection.objects.link(o); bpy.context.view_layer.update(); me = bpy.data.meshes.new_from_object(o.evaluated_get(bpy.context.evaluated_depsgraph_get())); bpy.data.objects.remove(o); me.materials.clear(); q = put(me, 'wire', m)
        for p in me.polygons: p.use_smooth = True
    cable([(.452, .425, .004), (.485, .415, .008), (.515, .385, .007), (.56, .375, .007), (.63, .40, .02)], .0055, 'rubber'); cable([(.452, .437, .004), (.495, .43, .008), (.525, .400, .007), (.56, .392, .007), (.62, .42, .02)], .0042, 'inkO')
    for a in range(0, 360, 15):       # 台面外圈的螺栓
        if not (60 < a < 0): screw(.672 * math.cos(math.radians(a + 7.5)), .672 * math.sin(math.radians(a + 7.5)), 0, .0078)
    for i in range(240): a = math.radians(i * 1.5); q = .640 if i % 10 == 0 else .648; line(q * math.cos(a), q * math.sin(a), .655 * math.cos(a), .655 * math.sin(a), .0011, .0002)
    for i in range(0): a = math.radians(i * 15); text(str(i * 15), .632 * math.cos(a), .632 * math.sin(a), .0003, .0125, rot=a - math.pi / 2, align='CENTER')

# ---------- 台沿 ----------
SEG = 40
def rim():
    lathe([(R - .002, -.02), (R, .004), (R + .006, .014), (R + .018, .018), (R + .026, .012), (R + .028, -.004)], 'chrome', 240)            # 镀铬内圈
    lathe([(R + .026, -.012), (R + .115, -.012)], 'hole', 160); T = 150
    for i in range(T):        # 大齿圈：转台自己的蜗轮
        a = 2 * math.pi * i / T; c, s = math.cos(a), math.sin(a); w = .0088; r0, r1 = R + .030, R + .088; P = [(r0, -w / 2), (r1, -w * .72), (r1, w * .72), (r0, w / 2)]; poly([(r * c - t * s, r * s + t * c) for r, t in P], -.012, .010, 'iron', .0016, group='沿')
    lathe([(R + .088, -.01), (R + .090, .016), (R + .096, .022), (R + .108, .022), (R + .112, .016)], 'brass', 240)
    for i in range(180): a = math.radians(i * 2); q = R + .098 if i % 5 else R + .0965; line(q * math.cos(a), q * math.sin(a), (R + .106) * math.cos(a), (R + .106) * math.sin(a), .0011, .0223, 'hole')
    # 前半圈矮的外壳，军绿漆；后半圈抬成一堵矮墙，灯管嵌在里面
    front = [(R + .112, .0), (R + .116, .028), (R + .130, .040), (R + .215, .052), (R + .235, .044), (R + .30, -.02), (R + .32, -.16)]
    for k, (a0, a1) in enumerate(((186, 214), (215.5, 244), (245.5, 294.5), (296, 325), (326.5, 354))): lathe(front, 'olive', 40, a0, a1)
    lathe([(R + .110, -.02), (R + .32, -.02)], 'hole', 160)
    for a in (214.75, 244.75, 295.25, 325.75): b = math.radians(a); rect((R + .17) * math.cos(b), (R + .17) * math.sin(b), .13, .016, .02, .060, 'iron', .003, .003, rot=b, group='沿')
    for a, kind in ((200, 0), (229, 1), (258, 2), (282, 3), (311, 1), (340, 0)):
        b = math.radians(a); x, y = (R + .172) * math.cos(b), (R + .172) * math.sin(b); r = b + math.pi / 2; c, s = math.cos(r), math.sin(r); z = .046; at = lambda u, v: (x + c * u - s * v, y + s * u + c * v)
        rect(x, y, .135, .060, z - .02, z + .008, 'iron', .010, .003, rot=r, group='沿'); z += .008
        if kind == 0:
            for i in range(4): p = at(-.045 + i * .030, 0); cyl(*p, .0105, z, z + .004, 'chrome', 24, .001, group='沿'); q = at(-.045 + i * .030, .004); cyl(*q, .0042, z + .004, z + .020, 'chrome', 16, .0015, group='沿')
        elif kind == 1:
            p = at(-.030, 0); cyl(*p, .024, z, z + .006, 'brass', 40, .002, group='沿'); cyl(*p, .020, z + .006, z + .0066, 'dial', 32, 0, group='沿'); q = at(-.030 + .012, .008); line(*p, *q, .0022, z + .0072, 'hole'); p = at(.028, 0); cyl(*p, .022, z, z + .016, 'iron', 14, .003, group='沿'); q = at(.028, .012); line(*p, *q, .003, z + .0165, 'ink')
        else:
            for i in range(5): p = at(-.046 + i * .023, .010); rect(*p, .016, .020, z, z + .006, 'olive' if i != 2 else 'inkO', .003, .0016, rot=r, group='沿'); p = at(-.046 + i * .023, -.015); cyl(*p, .0034, z, z + .003, 'led' if (i + kind) % 3 else 'ledR', 12, .0008, group='沿')
    wall = [(R + .112, .0), (R + .114, .034), (R + .122, .040)]; lathe(wall, 'iron', 90, -5, 185); lathe([(R + .140, .036), (R + .148, .120), (R + .150, .128)], 'hole', 90, -5, 185); lathe([(R + .122, .040), (R + .142, .040)], 'iron', 90, -5, 185); lathe([(R + .118, .134), (R + .120, .150), (R + .132, .160), (R + .215, .160), (R + .235, .150), (R + .27, .05), (R + .30, -.16)], 'olive', 90, -5, 185); lathe([(R + .150, .134), (R + .118, .134)], 'iron', 90, -5, 185)
    for i in range(SEG):       # 灯管：一段一段，能一段段亮
        a0 = -3 + 186 * i / SEG; a1 = -3 + 186 * (i + 1) / SEG - .75; rr = R + .134; q = [(rr + .010 * math.cos(t), .087 + .040 * math.sin(t)) for t in [math.radians(270 - 180 * j / 8) for j in range(9)]]; o = lathe(q, 'tube', 4, a0, a1, group='灯'); o['段'] = i
        b = math.radians(a1 + .38); rect((R + .124) * math.cos(b), (R + .124) * math.sin(b), .010, .007, .040, .134, 'iron', .002, .001, rot=b, group='沿')
    for h in (.066, .108): lathe([(R + .117, h - .004), (R + .115, h), (R + .117, h + .004), (R + .121, h)], 'chrome', 90, -4, 184)       # 护栏
    for i in range(9): b = math.radians(10 + i * 20); rect((R + .172) * math.cos(b), (R + .172) * math.sin(b), .062, .070, .155, .170, 'iron', .006, .003, rot=b, group='沿'); [screw((R + .172 + u) * math.cos(b), (R + .172 + u) * math.sin(b), .170, .007) for u in (-.02, .02)]

# ---------- 鹅颈工作灯 ----------
LAMP = (.232, .560, .455)
def wire(P, r, m, group, res=5, order=4):
    c = bpy.data.curves.new('w', 'CURVE'); c.dimensions = '3D'; c.bevel_depth = r; c.bevel_resolution = res; c.resolution_u = 10; k = c.splines.new('NURBS'); k.points.add(len(P) - 1); k.use_endpoint_u = True; k.order_u = order
    for i, q in enumerate(P): k.points[i].co = (*q, 1)
    o = bpy.data.objects.new('w', c); S.collection.objects.link(o); bpy.context.view_layer.update(); me = bpy.data.meshes.new_from_object(o.evaluated_get(bpy.context.evaluated_depsgraph_get())); bpy.data.objects.remove(o); me.materials.clear(); q = put(me, 'wire', m, group)
    for p in me.polygons: p.use_smooth = True
    return q
def lamp():
    cyl(.60, .665, .050, .155, .185, 'iron', 32, .004, group='沿'); cyl(.60, .665, .030, .185, .21, 'chrome', 32, .003, group='沿'); wire([(.60, .665, .20), (.61, .68, .42), (.56, .68, .66), (.38, .63, .72), (.262, .575, .60), (.246, .567, .52)], .0125, 'chrome', '沿')
    P = [(.60, .665, .20), (.61, .68, .42), (.56, .68, .66), (.38, .63, .72), (.262, .575, .60), (.246, .567, .52)]; h = [(.012, .100), (.030, .098), (.046, .078), (.092, .012), (.098, .0), (.094, .001), (.086, .012), (.040, .072), (.001, .078)]; o = lathe(h, 'olive', 48, group='沿', name='shade'); o.location = (LAMP[0], LAMP[1], LAMP[2] - .012); o.rotation_euler = (math.radians(10), math.radians(6), 0); b = cyl(0, 0, .030, 0, .030, 'bulb', 24, .012, group='沿'); b.location = (LAMP[0], LAMP[1], LAMP[2] + .012)

# ---------- 机械臂：原点在枪身中线、台面高度，整只左右走 ----------
def boxz(cx, cy, z0, z1, w, d, m, r=.012, bw=.004, g='臂A', **k): return rect(cx, cy, w, d, z0, z1, m, r, bw, group=g, **k)
def armA():
    """读数臂：吊下来的粗臂，头是一张扁扁的鸭嘴，中间夹着一条亮灯。"""
    g = '臂A'; Y = .055
    boxz(0, Y + .02, .50, 2.2, .230, .190, 'olive', .020, .006); boxz(0, Y + .02, .47, .53, .262, .222, 'iron', .014, .005); boxz(0, Y - .078, .62, 1.05, .120, .012, 'panel', .010, .003); [boxz(0, Y - .086, .66 + i * .045, .682 + i * .045, .084, .006, 'hole', .004, .001) for i in range(8)]
    for x in (-.098, .098): [cyl(x, Y - .066, .0105, z, z + .006, 'chrome', 6, .001, group=g) for z in (.531,)]; boxz(x * 1.24, Y + .02, .58, 1.9, .016, .120, 'panel', .004, .003)
    for x in (-.074, .074): cyl(x, Y - .012, .021, .28, .50, 'chrome', 32, .002, group=g); cyl(x, Y - .012, .031, .40, .50, 'iron', 32, .004, group=g); cyl(x, Y - .012, .028, .265, .295, 'brass', 32, .003, group=g)
    boxz(0, Y + .035, .26, .50, .090, .090, 'iron', .010, .004); boxz(0, Y - .004, .175, .285, .205, .120, 'olive', .018, .006); boxz(0, Y - .066, .19, .27, .130, .016, 'iron', .008, .003)
    for k, (x, z, r, n) in enumerate(((-.030, .232, .025, 14), (.013, .243, .019, 11), (.040, .222, .013, 8))):      # 露在外面的小齿轮
        a = [((r if i % 2 else r * .82) * math.cos(math.pi * i / n + (.12 if (i // 1) % 2 else 0)), (r if i % 2 else r * .82) * math.sin(math.pi * i / n)) for i in range(2 * n)]; o = poly(a, 0, .008, 'brass', .001, group=g); o.location = (x, Y - .074, z); o.rotation_euler = (math.radians(90), 0, 0); o = cyl(0, 0, r * .3, 0, .013, 'chrome', 16, .001, group=g); o.location = (x, Y - .074, z); o.rotation_euler = (math.radians(90), 0, 0)
    for x in (-.105, .105): o = cyl(0, 0, .036, -.010, .010, 'iron', 32, .003, group=g); o.location = (x, Y, .225); o.rotation_euler = (0, math.radians(90), 0); o = cyl(0, 0, .018, -.017, .017, 'chrome', 6, .002, group=g); o.location = (x, Y, .225); o.rotation_euler = (0, math.radians(90), 0)
    # 鸭嘴：上下两片，前端圆而扁，往枪上探
    def bill(z0, z1, k, m, y0): 
        P = [(-.066 * k, y0 + .10), (-.072 * k, y0 + .02), (-.064 * k, y0 - .05), (-.074 * k, y0 - .115), (-.078 * k, y0 - .150), (-.066 * k, y0 - .180), (-.038 * k, y0 - .198), (0, y0 - .203)]; P += [(-x, y) for x, y in P[-2::-1]]; return poly(P, z0, z1, m, .006, group=g)
    bill(.150, .180, 1.0, 'olive', Y); bill(.118, .136, .93, 'iron', Y + .004); bill(.136, .150, .84, 'panel', Y + .006); bill(.1375, .1475, .875, 'bar', Y + .005)
    for x in (-.020, .020): cyl(x, Y - .172, .0045, .178, .1815, 'hole', 16, .001, group=g)
    cyl(0, Y - .105, .020, .092, .120, 'chrome', 32, .003, group=g); cyl(0, Y - .105, .014, .088, .094, 'bar', 24, 0, group=g); boxz(0, Y + .055, .12, .19, .110, .060, 'iron', .010, .004)
    for q, m, r in ((.0, 'rubber', .0125), (.032, 'rubber', .0095), (.058, 'inkO', .006)): wire([(-.05 + q, Y + .10, .20), (-.07 + q, Y + .16, .28), (-.05 + q, Y + .165, .45), (-.03 + q, Y + .125, .62), (-.03 + q, Y + .118, 1.2)], r, m, g)
    o = text('读', -.082, 0, 0, .070, 'ink', group=g); o.matrix_world = Matrix.Translation((-.046, Y - .0765, .555)) @ Matrix.Rotation(math.radians(90), 4, 'X')
def armB():
    """揭膜门架：一座小龙门横跨在枪上，横梁底下一条亮缝。走过的地方才露出皮肤。"""
    g = '臂B'; y0, y1 = -.315, .182; C = (y0 + y1) / 2
    for y in (y0, y1): boxz(0, y, .004, .038, .118, .034, 'iron', .008, .004, g); [cyl(x, y, .0085, .038, .046, 'chrome', 6, .0015, group=g) for x in (-.044, .044)]; boxz(0, y, .036, .215, .052, .026, 'olive', .007, .004, g); [cyl(x, y, .007, .03, .21, 'chrome', 20, .001, group=g) for x in (-.036, .036)]
    boxz(0, C, .185, .238, .070, y1 - y0 + .050, 'olive', .012, .006, g); boxz(0, C, .176, .187, .046, y1 - y0 - .06, 'iron', .004, .002, g); boxz(0, C, .1735, .1765, .012, y1 - y0 - .08, 'bar', .002, 0, g)
    beam = [o for o in S.objects if o.get('组') == g and o.name.startswith('poly')]; beam = max((o for o in beam if o.data.materials[0].name == 'olive'), key=lambda o: max(v.co.y for v in o.data.vertices) - min(v.co.y for v in o.data.vertices)); cut = []
    for i in range(11): y = y0 + .055 + i * .0385; cut.append(boxz(0, y, .222, .26, .046, .0185, 'hole', .005, 0, g)); boxz(0, y, .2225, .2245, .042, .0145, 'strip', .003, 0, g)      # 横梁上一格格的槽，灯条在槽底
    carve(beam, cut); q = y0 - .013
    for x in (-.0155, .0155): boxz(x, q - .003, .046, .208, .011, .012, 'iron', .003, .002, g)      # 立柱正面：两道护边夹着一条槽
    boxz(0, q - .0005, .048, .206, .0175, .003, 'strip', .002, 0, g); [boxz(0, q - .004, z, z + .006, .026, .010, 'iron', .002, .001, g) for z in (.046, .086, .126, .166, .204)]
    for y in (y0 + .012, y1 - .012): cyl(0, y, .020, .238, .250, 'chrome', 32, .003, group=g)
    boxz(0, y1 - .01, .238, .34, .070, .064, 'iron', .010, .004, g); cyl(0, y1 - .01, .024, .34, .60, 'chrome', 32, .002, group=g); boxz(0, y1 + .005, .56, 2.2, .130, .120, 'olive', .014, .006, g); boxz(0, y1 + .005, .54, .585, .150, .140, 'iron', .010, .004, g); wire([(.03, y1 + .03, .25), (.075, y1 + .07, .36), (.06, y1 + .08, .52), (.05, y1 + .07, .70)], .0085, 'rubber', g); wire([(-.02, y1 + .035, .25), (.045, y1 + .10, .34), (.02, y1 + .10, .54), (.02, y1 + .07, .72)], .006, 'inkO', g)
def shift(group, x, z=0):
    for o in S.objects:
        if o.get('组') == group: o.matrix_world = Matrix.Translation((x, 0, z)) @ o.matrix_world

# ---------- 四周：看不清的机器轮廓 ----------
def around():
    rect(0, 0, 9, 9, -.42, -.40, 'iron', .1, 0, group='远')
    for x, y, w, d, h in ((-1.25, 1.15, .34, .3, 2.0), (1.35, 1.2, .40, .34, 1.7), (.15, 1.75, .9, .3, .9), (-.62, 1.65, .24, .24, 1.5), (2.0, .2, .3, .5, 1.1), (-1.95, .1, .34, .6, 1.0)):
        rect(x, y, w, d, -.4, h, 'iron', .03, .012, group='远'); rect(x, y - d / 2 - .01, w * .6, .02, h * .2, h * .55, 'olive', .01, .006, group='远')
    for x, y, z, k in ((-1.13, .985, .55, 'led'), (1.22, 1.02, .42, 'ledR'), (.4, 1.58, .3, 'dial'), (-.3, 1.58, .44, 'led'), (1.3, 1.02, .42, 'dial')): rect(x, y, .05, .012, z, z + .012, k, .004, .001, group='远')

# ---------- 枪：只为看比例和影子 ----------
def gun(path, body=(.02, .021, .023)):
    import struct, numpy as np
    f = open(path, 'rb'); assert f.read(8) == b'DUCKMSH1'; n, = struct.unpack('<i', f.read(4)); vs, fs = [], []
    for _ in range(n):
        k, = struct.unpack('<i', f.read(4)); name = f.read(k).decode(); f.read(12); v, t = struct.unpack('<2i', f.read(8)); P = np.frombuffer(f.read(v * 12), np.float32).reshape(-1, 3); f.read(v * 20 + v); T = np.frombuffer(f.read(t * 4), np.int32).reshape(-1, 3)
        if name.startswith('ShowIf'): continue
        b = len(vs); vs += P.tolist(); fs += (T + b).tolist()
    P = np.array(vs); g = GUNS[os.path.basename(path)[:-6]]; me = bpy.data.meshes.new('gun'); k = g['k']; me.from_pydata([(-(z - g['zc']) * k, (y - g['yc']) * k, -x * k) for x, y, z in vs], [], fs); print('GUN', os.path.basename(path), P.min(0), P.max(0)); o = put(me, 'gun', mat('gunm', body, .38, .6, .0, grime=0, bump=.05), '枪'); o.location = (g['x'], g['y'], .024 + .034 * k); o.rotation_euler = (0, 0, math.radians(g['turn'])); return o
# 每把枪在台上怎么摆：k 放大几倍，zc、yc 枪身上哪一点对着 x、y
GUNS = dict(ak103c=dict(k=1.14, zc=.205, yc=.075, x=.02, y=.005, turn=-5), m7c=dict(k=1.08, zc=.20, yc=.075, x=.02, y=.005, turn=-5), m14c=dict(k=.90, zc=.352, yc=.09, x=.02, y=.0, turn=-5), stg77c=dict(k=1.14, zc=.005, yc=.075, x=.02, y=.005, turn=-5))

# ---------- 灯组 ----------
def area(name, at, to, size, power, col=(1, 1, 1), size_y=None, spread=180):
    l = bpy.data.lights.new(name, 'AREA'); l.energy = power; l.color = col; l.size = size; l.spread = math.radians(spread)
    if size_y: l.shape = 'RECTANGLE'; l.size_y = size_y
    o = bpy.data.objects.new(name, l); S.collection.objects.link(o); o.location = at; o.rotation_euler = (Vector(to) - Vector(at)).to_track_quat('-Z', 'Y').to_euler(); return o
def spot(name, at, to, power, deg, blend, col=(1, 1, 1), r=.02): l = bpy.data.lights.new(name, 'SPOT'); l.energy = power; l.spot_size = math.radians(deg); l.spot_blend = blend; l.color = col; l.shadow_soft_size = r; o = bpy.data.objects.new(name, l); S.collection.objects.link(o); o.location = at; o.rotation_euler = (Vector(to) - Vector(at)).to_track_quat('-Z', 'Y').to_euler(); return o
def glow(m, s): M[m].node_tree.nodes['Principled BSDF'].inputs['Emission Strength'].default_value = s
def tubes(s):
    """照亮别处的强度和自己看上去的亮度分开，不然一片死白。"""
    m = M['tube']; N, L = m.node_tree.nodes, m.node_tree.links; p = N['Principled BSDF']
    if 'lp' not in N:
        lp = N.new('ShaderNodeLightPath'); lp.name = 'lp'; g = N.new('ShaderNodeNewGeometry'); x = N.new('ShaderNodeSeparateXYZ'); L.new(g.outputs['Position'], x.inputs[0]); d = N.new('ShaderNodeMapRange'); d.inputs[1].default_value, d.inputs[2].default_value, d.inputs[3].default_value, d.inputs[4].default_value = .0, .042, 1, .10; a = N.new('ShaderNodeMath'); a.operation = 'SUBTRACT'; a.inputs[1].default_value = .087; L.new(x.outputs[2], a.inputs[0]); b = N.new('ShaderNodeMath'); b.operation = 'ABSOLUTE'; L.new(a.outputs[0], b.inputs[0]); L.new(b.outputs[0], d.inputs[0]); q = N.new('ShaderNodeMath'); q.operation = 'POWER'; q.inputs[1].default_value = 1.7; L.new(d.outputs[0], q.inputs[0])
        v = N.new('ShaderNodeMix'); v.name = 'v'; v.data_type = 'FLOAT'; L.new(lp.outputs['Is Camera Ray'], v.inputs[0]); k = N.new('ShaderNodeMath'); k.name = 'k'; k.operation = 'MULTIPLY'; L.new(q.outputs[0], k.inputs[0]); L.new(k.outputs[0], v.inputs[3]); L.new(v.outputs[0], p.inputs['Emission Strength'])
    N['k'].inputs[1].default_value = 2.6 if s else 0; N['v'].inputs[2].default_value = s
def lights(which):
    """冷：开场就有的几处冷光。灯圈：台边一圈。顶灯：上面吊下来的一盏。平：均匀的亮度，给会动的光用。"""
    for o in [o for o in S.objects if o.type == 'LIGHT']: bpy.data.objects.remove(o)
    tubes(0)
    for k in ('led', 'ledR', 'dial', 'bulb', 'bar', 'strip'): glow(k, 0)
    w = bpy.data.worlds.get('w') or bpy.data.worlds.new('w'); S.world = w; w.use_nodes = True; w.node_tree.nodes['Background'].inputs[0].default_value = (.35, .45, .6, 1); w.node_tree.nodes['Background'].inputs[1].default_value = .0
    if which == '冷':
        w.node_tree.nodes['Background'].inputs[1].default_value = .018; area('a', (-1.5, 1.3, 1.5), (-.1, .1, 0), .7, 15, (.62, .80, 1), .25); area('b', (1.6, .9, .9), (.3, -.1, 0), .3, 5, (.70, .84, 1), 1.0); area('c', (.1, -1.6, .75), (0, -.3, 0), 1.4, 4.0, (.75, .86, 1), .12); area('d', (0, 1.9, 1.3), (0, .3, .1), 2.2, 9, (.6, .78, 1), .10); glow('led', 9); glow('ledR', 9); glow('dial', 1.1); glow('bar', 14)
    elif which == '灯圈': tubes(6)
    elif which == '顶灯': glow('bulb', 26); spot('t', LAMP, (.02, .06, 0), 30, 118, .9, (1, .83, .60), .035); spot('t2', LAMP, (.0, .42, 0), 26, 62, .95, (1, .87, .68), .03); spot('t3', (.30, .56, .60), (.0, .44, 0), 4, 46, 1, (1, .86, .64), .03)
    elif which == '灯条': glow('strip', 9); glow('bar', 9)
    elif which == '平': area('f', (0, .05, 1.6), (0, 0, 0), 1.6, 40)

# ---------- 镜头 ----------
EL, D, VF, AIM = 43, 1.80, 32.0, Vector((.0, -.015, .0))
def camera(over=1.0):
    c = bpy.data.objects.new('cam', bpy.data.cameras.new('cam')); S.collection.objects.link(c); e = math.radians(EL); d = Vector((0, -math.cos(e), math.sin(e))); c.location = AIM + d * D; c.rotation_euler = (-d).to_track_quat('-Z', 'Y').to_euler(); c.data.sensor_fit = 'VERTICAL'; c.data.angle_y = 2 * math.atan(math.tan(math.radians(VF) / 2) * over); S.camera = c; return c
def engine(w, h, spp):
    S.render.engine = 'CYCLES'; p = bpy.context.preferences.addons['cycles'].preferences; p.compute_device_type = 'OPTIX'; p.get_devices()
    for d in p.devices: d.use = True
    S.cycles.device = 'GPU'; S.cycles.samples = spp; S.cycles.use_denoising = True; S.cycles.denoiser = 'OPENIMAGEDENOISE'; S.cycles.max_bounces = 6; S.render.resolution_x, S.render.resolution_y = w, h; S.render.resolution_percentage = 100; S.view_settings.view_transform = 'Standard'; S.render.use_persistent_data = True
def shoot(path, exr=False):
    s = S.render.image_settings; s.file_format = 'OPEN_EXR' if exr else 'PNG'
    if exr: s.color_depth = '16'
    S.render.filepath = path; bpy.ops.render.render(write_still=True); print('SHOT', path, flush=True)

def only(*groups):
    for o in S.objects:
        if o.type == 'MESH' and not o.get('切'): o.hide_render = o.get('组') not in groups
def cam_only(groups, hold=False):
    """groups 之外的东西照样挡光、投影，只是镜头看不见。"""
    for o in S.objects:
        if o.type == 'MESH' and not o.get('切'): o.visible_camera = o.get('组') in groups
OVER, OVERA = 1.22, 1.75
floor(); rim(); lamp(); around(); ARM = A[5] if len(A) > 5 else ''
for o in S.objects:
    if o.get('切'): o.hide_render = True
if MODE == '样张':
    gun(os.path.join(HERE, '..', '..', '模型', (A[4] if len(A) > 4 else 'ak103c') + '.bytes')); camera(); engine(W, W * 9 // 16, SPP)
    if "A" in ARM:
        armA(); shift("臂A", -.16)
        for o in S.objects:
            if o.get("组") == "臂A": o.matrix_world = Matrix.Translation((0, .095, 0)) @ o.matrix_world
    if 'B' in ARM: armB(); shift('臂B', .30)
    if len(A) > 6: x0, x1, y0, y1 = map(float, A[6].split(',')); r = S.render; r.use_border = r.use_crop_to_border = True; r.border_min_x, r.border_max_x, r.border_min_y, r.border_max_y = x0, x1, y0, y1
    for k in ('冷', '灯圈', '顶灯'): lights(k); shoot(os.path.join(OUT, 's_' + k + '.exr'), True)
def depth(path):
    """每个像素离镜头多远（沿镜头方向），还原成浮雕用。"""
    m = bpy.data.materials.get('深') or bpy.data.materials.new('深'); m.use_nodes = True; N, L = m.node_tree.nodes, m.node_tree.links; N.clear(); c = N.new('ShaderNodeCameraData'); e = N.new('ShaderNodeEmission'); u = N.new('ShaderNodeOutputMaterial'); L.new(c.outputs['View Z Depth'], e.inputs['Color']); L.new(e.outputs[0], u.inputs[0])
    vl = S.view_layers[0]; vl.material_override = m; q = S.cycles; old = q.samples, q.use_denoising, q.pixel_filter_type; q.samples = 1; q.use_denoising = False; q.pixel_filter_type = 'BOX'; q.filter_width = .01; s = S.render.image_settings; s.file_format = 'OPEN_EXR'; s.color_depth = '32'; S.render.filepath = path; bpy.ops.render.render(write_still=True); q.samples, q.use_denoising, q.pixel_filter_type = old; q.filter_width = 1.5; vl.material_override = None
if MODE == '烘台':
    camera(OVER); engine(W, W * 9 // 16, SPP); depth(os.path.join(OUT, '台_深.exr'))
    for k in ('冷', '灯圈', '顶灯', '平'): lights(k); shoot(os.path.join(OUT, '台_' + k + '.exr'), True)
if MODE == '补牌':      # 只重烘鸭掌铸牌那一小块，回头贴进整张里
    from bpy_extras.object_utils import world_to_camera_view as wv; c = camera(OVER); bpy.context.view_layer.update(); engine(W, W * 9 // 16, SPP); r = S.render; r.use_border = True; q = [wv(S, c, Vector((.425 + a * .14, -.415 + b * .10, .006))) for a in (-1, 1) for b in (-1, 1)]; r.border_min_x, r.border_max_x, r.border_min_y, r.border_max_y = min(v.x for v in q), max(v.x for v in q), min(v.y for v in q), max(v.y for v in q)
    for k in ('冷', '灯圈', '顶灯', '平'): lights(k); shoot(os.path.join(OUT, '台_' + k + '.exr'), True)
if MODE == '烘影':
    camera(OVER); engine(W, W * 9 // 16, SPP)
    for k in ('冷', '灯圈', '顶灯'): lights(k); shoot(os.path.join(OUT, '影_无_' + k + '.exr'), True)
    for n in GUNS:
        o = gun(os.path.join(HERE, '..', '..', '模型', n + '.bytes')); o.visible_camera = False
        for k in ('冷', '灯圈', '顶灯'): lights(k); shoot(os.path.join(OUT, f'影_{n}_{k}.exr'), True)
        bpy.data.objects.remove(o)
CROP = dict(臂A=(.430, .570, .45, 1.0), 臂B=(.460, .545, .32, 1.0))
if MODE == '烘臂':
    camera(OVERA); S.render.film_transparent = True; engine(W, W * 9 // 16, SPP); r = S.render
    for g, make in (('臂A', armA), ('臂B', armB)):
        if ARM and ARM not in g: continue
        make(); cam_only((g,)); r.use_border = r.use_crop_to_border = True; r.border_min_x, r.border_max_x, r.border_min_y, r.border_max_y = CROP[g]; depth(os.path.join(OUT, g + '_深.exr'))
        for k in ('冷', '灯圈', '顶灯') + (('灯条',) if g == '臂B' else ()):
            lights(k)
            if k == '冷' and g == '臂B': glow('bar', 0)      # 门架脚上的灯只跟灯条走，别混进白光
            if k == '冷': area('f', (-1.3, -1.1, 1.5), (0, .1, .35), .5, 26, (.70, .84, 1), 1.0); area('g', (1.4, -.5, 1.2), (0, .1, .4), .15, 9, (.62, .78, 1), 1.4)
            if k == '顶灯': area('f', (.9, -.6, .9), (0, .1, .3), .5, 7, (1, .80, .55), .5)
            shoot(os.path.join(OUT, g + '_' + k + '.exr'), True)
        for o in [o for o in S.objects if o.get('组') == g]: bpy.data.objects.remove(o)
