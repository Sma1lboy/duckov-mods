"""宣传页和过场共用的布景，分层拍。blender -b --factory-startup -P 幕.py -- 输出目录 款 采样 倍数 [只拍哪层]
后：虚的后景，不透。前：清楚的前景，带透明，透过它看见的是真后景。粒：八颗飘着的碎晶，一张图 4×2。
每层两张：白（中性的光）和 彩（游戏里按配色上色的光），叠加起来就是成品。"""
import sys, os
A = sys.argv[sys.argv.index('--') + 1:]; OUT, WHO, SPP, K = A[0], A[1], int(A[2]), float(A[3]); LAY = A[4] if len(A) > 4 else ''
src = open(os.path.join(os.path.dirname(os.path.abspath(__file__)), 'hall.py'), encoding='utf-8').read().split("\nfor n, b in (('storm'")[0]; sys.argv = ['x', '--', OUT, str(SPP)]; exec(src)

def grow(o, n=6):      # 每根晶柱从根到尖 0 到 1，材质按它从乳白变清
    a = o.data.attributes.new('t', 'FLOAT', 'POINT'); a.data.foreach_set('value', [0.] * n + [.72] * n + [1.]); return o
def gem():
    m = mat('gem', (.96, .98, 1), .02, 0, 1, ior=1.56); N, L = m.node_tree.nodes, m.node_tree.links; p = N['Principled BSDF']
    if 'done' in m: return m
    m['done'] = 1; at = N.new('ShaderNodeAttribute'); at.attribute_name = 't'; r = N.new('ShaderNodeMapRange'); r.inputs[1].default_value, r.inputs[2].default_value, r.inputs[3].default_value, r.inputs[4].default_value = 0, .55, .42, .015; L.new(at.outputs['Fac'], r.inputs[0]); L.new(r.outputs[0], p.inputs['Roughness'])
    n = N.new('ShaderNodeTexNoise'); n.inputs['Scale'].default_value = 7; n.inputs['Detail'].default_value = 5; b = N.new('ShaderNodeBump'); b.inputs['Strength'].default_value = .10; b.inputs['Distance'].default_value = .03; L.new(n.outputs[0], b.inputs['Height']); L.new(b.outputs[0], p.inputs['Normal'])
    t = N.new('ShaderNodeBsdfTranslucent'); t.inputs[0].default_value = (.8, .84, .9, 1); mix = N.new('ShaderNodeMixShader'); f = N.new('ShaderNodeMapRange'); f.inputs[1].default_value, f.inputs[2].default_value, f.inputs[3].default_value, f.inputs[4].default_value = 0, .6, .40, .02; L.new(at.outputs['Fac'], f.inputs[0]); L.new(f.outputs[0], mix.inputs[0]); L.new(p.outputs[0], mix.inputs[1]); L.new(t.outputs[0], mix.inputs[2]); L.new(mix.outputs[0], N['Material Output'].inputs[0]); return m
def rock(x, y, z, r, tag, rnd, flat=.6):
    bpy.ops.mesh.primitive_ico_sphere_add(subdivisions=5, radius=r, location=(x, y, z)); o = bpy.context.object; o.scale = (1.25, 1, flat); o.rotation_euler = (rnd.random(), rnd.random(), rnd.random() * 6); o['类'] = tag; o.data.materials.append(mat('rock', (.045, .047, .055), .62, .1, noise=6))
    for s, k in ((.55, .5), (.16, .17), (.05, .05)): t = bpy.data.textures.new('t', 'VORONOI' if s > .1 else 'CLOUDS'); t.noise_scale = r * s * 1.6; d = o.modifiers.new('d', 'DISPLACE'); d.texture = t; d.strength = r * k; d.mid_level = .5; d.texture_coords = 'GLOBAL'
    return o
def bunch(c, up, n, L, r, tag, rnd, wide=.8):      # 一簇：中间高、四周矮，往外散
    up = Vector(up).normalized(); u = up.orthogonal().normalized(); v = up.cross(u)
    for i in range(n): q = math.sqrt((i + .3) / n); a = i * 2.399 + rnd.uniform(-.3, .3); s = (u * math.cos(a) + v * math.sin(a)); k = 1 - .62 * q; grow(shard(Vector(c) + s * (q * r * 3.4), up + s * (q * wide) + Vector((rnd.uniform(-.1, .1), rnd.uniform(-.1, .1), 0)), L * k * rnd.uniform(.75, 1.15), r * (1 - .45 * q) * rnd.uniform(.75, 1.15), gem(), tag, rnd=rnd))

def storm_far():      # 走进晶洞：一圈圈晶簇长在洞壁上往里指，洞底透光
    rnd = random.Random(12); put([(-16, 9, -9), (16, 9, -9), (16, 9, 11), (-16, 9, 11)], [[0, 1, 2, 3]], mat('wall', (.32, .33, .36), .9))
    for y, k, n, size in ((1.0, 1.16, 9, 1.0), (3.2, 1.08, 11, 1.0), (6.2, 1.0, 13, 1.0)):
        hw = (y + 5) * .384 * k; hh = hw * (.60 + .04 * (y > 3))
        for i in range(n):
            a = 2 * math.pi * (i + rnd.uniform(-.25, .25)) / n; c, s = math.cos(a), math.sin(a); x, z = hw * c * 1.04, .35 + hh * s * 1.10; rock(x * 1.10, y + .30, .35 + (z - .35) * 1.16, size * rnd.uniform(.34, .5) * (y + 5) / 7, '后', rnd, .8)
            big = rnd.uniform(.55, 1) * (1.15 if s < 0 else .72) * (y + 5) / 7; bunch((x, y, z), (-c * .8 + rnd.uniform(-.3, .3), -.25, -s + rnd.uniform(-.2, .2)), rnd.randint(8, 13), 2.1 * big, .19 * big, '后', rnd, .62)
def storm_near():
    rnd = random.Random(31)
    for x, y, z, r in ((1.08, -1.95, -.47, .24), (.72, -1.9, -.50, .17), (-1.16, -1.9, -.50, .20)): rock(x, y, z, r, '前', rnd)
    bunch((1.04, -1.98, -.38), (-.34, -.05, 1), 15, .92, .070, '前', rnd, .7); bunch((.66, -2.05, -.42), (-.25, -.1, 1), 9, .34, .032, '前', rnd, .9); bunch((-1.13, -1.95, -.42), (.30, -.05, 1), 10, .66, .050, '前', rnd, .7); bunch((1.20, -1.9, 1.12), (-.7, -.1, -1), 8, .40, .042, '前', rnd, .7)
WHITE = [((-3.0, -3.4, 2.6), (0, 0, 0), 1.0, 70, None), ((.5, -3.6, .6), (1, -2, -.3), .3, 9, None), ((-1.6, 5.0, 2.0), (0, 2, 0), .8, 50, None)]
TONE = [((.8, 7.2, .7), (.8, 9, .7), 2.4, 60, None), ((1.6, 8.0, 1.5), (.6, 1, -.4), 1.6, 1500, None), ((-3.4, 7.6, .2), (-1, 1, .3), 1.2, 700, None), ((3.6, 4.8, .2), (1.6, 0, 0), .8, 260, None), ((-3.2, 4.6, 1.2), (-1.6, 0, .2), .8, 200, None), ((1.9, -1.0, .1), (1, -2, -.3), .35, 60, None), ((.7, -1.0, -.5), (1, -2, -.3), .25, 14, None), ((-1.6, -.8, .1), (-1.1, -2, -.3), .3, 9, None)]
# ---- 琥珀：钟表匠的柜子深处，一只大擒纵轮立在光前面，四周堆着透光的琥珀 ----
def honey(k='h', deep=1.):
    m = mat('honey' + k, (1, .62 / deep, .20 / deep ** 2), .05, 0, 1, ior=1.54); N, L = m.node_tree.nodes, m.node_tree.links; p = N['Principled BSDF']
    if 'done' in m: return m
    m['done'] = 1; n = N.new('ShaderNodeTexNoise'); n.inputs['Scale'].default_value = 1.6; n.inputs['Detail'].default_value = 2; n.inputs['Distortion'].default_value = 1.2; r = N.new('ShaderNodeValToRGB'); r.color_ramp.elements[0].position = .35; r.color_ramp.elements[0].color = (1, .90, .62, 1); r.color_ramp.elements[1].position = .72; r.color_ramp.elements[1].color = (1, .60, .20, 1); L.new(n.outputs[0], r.inputs[0]); L.new(r.outputs[0], p.inputs['Base Color']); b = N.new('ShaderNodeBump'); b.inputs['Strength'].default_value = .05; b.inputs['Distance'].default_value = .02; L.new(n.outputs[0], b.inputs['Height']); L.new(b.outputs[0], p.inputs['Normal'])
    t = N.new('ShaderNodeBsdfTranslucent'); L.new(r.outputs[0], t.inputs[0]); x = N.new('ShaderNodeMixShader'); x.inputs[0].default_value = .42; L.new(p.outputs[0], x.inputs[1]); L.new(t.outputs[0], x.inputs[2]); L.new(x.outputs[0], N['Material Output'].inputs[0]); return m
def lump(x, y, z, r, tag, rnd, inner=True):
    bpy.ops.mesh.primitive_ico_sphere_add(subdivisions=5, radius=r, location=(x, y, z)); o = bpy.context.object; o.scale = (rnd.uniform(.9, 1.25), 1, rnd.uniform(.72, 1.05)); o.rotation_euler = (rnd.random() * 3, rnd.random() * 3, rnd.random() * 6); o['类'] = tag; o.data.materials.append(honey()); t = bpy.data.textures.new('t', 'CLOUDS'); t.noise_scale = r * 1.5; t.noise_depth = 1; d = o.modifiers.new('d', 'DISPLACE'); d.texture = t; d.strength = r * .28; d.texture_coords = 'GLOBAL'; bpy.ops.object.shade_smooth()
    if inner:      # 里面封着东西：小齿轮、气泡
        w = gear(r * .42, r * .08, 12, -r * .03, r * .03, mat('br', (.74, .47, .18), .26, 1, noise=11), tag, hole=r * .22); w.location = (x + rnd.uniform(-.1, .1) * r, y - r * .1, z + rnd.uniform(-.1, .1) * r); w.rotation_euler = (math.radians(90) + rnd.uniform(-.6, .6), rnd.uniform(-.6, .6), rnd.random() * 3)
        for i in range(5): q = ball(x + rnd.uniform(-.55, .55) * r, y + rnd.uniform(-.5, .1) * r, z + rnd.uniform(-.45, .5) * r, r * rnd.uniform(.02, .06), mat('air', (1, 1, 1), 0, 0, 1, ior=.66), tag)
    return o
def wheel(x, y, z, r, tag, teeth, spin=0, tilt=0, name='br'):
    br = mat('br', (.74, .47, .18), .26, 1, noise=11) if tag == '前' else mat('old', (.42, .27, .12), .62, 1, noise=7); o = [gear(r, r * .12, teeth, -r * .05, r * .05, br, tag, hole=r * .74, turn=spin), ring(r * .10, r * .20, -r * .08, r * .08, br, tag, 48)]
    for i in range(5): a = 2 * math.pi * i / 5 + spin; c, s = math.cos(a), math.sin(a); o.append(poly([(u * c - v * s, u * s + v * c) for u, v in ((r * .15, -r * .055), (r * .78, -r * .032), (r * .78, r * .032), (r * .15, r * .055))], -r * .04, r * .04, br, tag))
    m = Matrix.Translation((x, y, z)) @ Matrix.Rotation(tilt, 4, 'Z') @ Matrix.Rotation(math.radians(90), 4, 'X')
    for q in o: q.matrix_world = m @ q.matrix_world
def amber_far():
    rnd = random.Random(7); w = mat('wall', (.34, .30, .26), .9); put([(-16, 9, -9), (16, 9, -9), (16, 9, 11), (-16, 9, 11)], [[0, 1, 2, 3]], w); wheel(1.0, 6.2, .75, 2.45, '后', 30, .2); wheel(-3.0, 5.4, 1.75, 1.15, '后', 22, .5, .2); wheel(4.0, 4.6, 2.0, .8, '后', 18, .1, -.3); wheel(-2.5, 4.2, -.65, .75, '后', 16, .3, .4)
    for x, y, z, r in ((-3.6, 3.4, -1.35, .75), (-2.5, 2.6, -1.35, .48), (-1.5, 3.8, -1.55, .60), (-.4, 3.0, -1.55, .42), (.7, 3.6, -1.6, .55), (1.8, 2.8, -1.45, .50), (2.9, 3.2, -1.30, .72), (4.0, 3.8, -1.0, .80), (-4.4, 4.4, -.4, .8), (3.3, 2.4, -.55, .30), (-3.2, 2.2, -.55, .32), (4.4, 3.6, .55, .5), (-4.1, 3.4, .75, .42)): lump(x, y, z, r, '后', rnd, r > .45)
    for i in range(9):      # 上面垂下来的蜜滴
        x = -3.9 + i * .98 + rnd.uniform(-.2, .2); y = rnd.uniform(2.6, 4.4); L = rnd.uniform(.35, 1.1) * (1.3 if abs(x) > 2 else .6); r = rnd.uniform(.05, .10); top = .35 + (y + 5) * .216 + .9; L += .75; tube([(x, y, top), (x + .02, y, top - L * .5), (x, y, top - L * .85), (x, y, top - L)], r, honey(), '后', [1.0, .62, .55, .95]); ball(x, y, top - L - r * .4, r * 1.75, honey(), '后')
def amber_near():
    rnd = random.Random(5)
    for x, y, z, r in ((1.02, -1.95, -.19, .21), (.74, -2.1, -.30, .13), (1.24, -2.0, .10, .10), (.52, -2.15, -.31, .07), (-1.10, -1.9, -.27, .16), (-.90, -2.05, -.33, .08)): lump(x, y, z, r, '前', rnd, r > .11)
    wheel(.80, -1.55, -.02, .20, '前', 18, .2, .5)
# ---- 透视：片房。一墙看片灯箱，挂着枪零件的片子，前面是几块亚克力 ----
def film(x, y, z, w, h, lit, tag, rnd, kind):
    fr = mat('fr', (.30, .32, .35), .3, 1, noise=8); o = [poly([(-w / 2 - .05, -h / 2 - .05), (w / 2 + .05, -h / 2 - .05), (w / 2 + .05, h / 2 + .05), (-w / 2 - .05, h / 2 + .05)], -.08, -.01, fr, tag, .02), poly([(-w / 2, -h / 2), (w / 2, -h / 2), (w / 2, h / 2), (-w / 2, h / 2)], 0, .01, mat('f%d' % lit, (.03, .045, .06), .35, emit=(.05, .20, .42)[lit]), tag, 0)]; dk = mat('mid2%d' % lit, (.6, .8, 1), .5, emit=(.5, 2.4, 5.0)[lit]); md = mat('mid1%d' % lit, (.4, .6, .8), .5, emit=(.2, 1.1, 2.4)[lit])      # 真的片子：底是暗的，越密的地方越亮
    P = lambda pts, m, z0=.012: o.append(poly([(a * w, b * h) for a, b in pts], z0, z0 + .004, m, tag, 0))
    if kind == 0:      # 枪的侧影，里面看得见机件
        P([(-.42, .06), (.10, .06), (.10, .12), (.24, .12), (.24, .05), (.44, .03), (.44, -.03), (.12, -.05), (.10, -.24), (.02, -.24), (.02, -.05), (-.10, -.06), (-.16, -.22), (-.24, -.22), (-.20, -.06), (-.42, -.12)], md); [P([(-.12 + i * .045, -.03), (-.10 + i * .045, -.03), (-.10 + i * .045, .045), (-.12 + i * .045, .045)], dk, .018) for i in range(6)]; P([(.10, -.005), (.43, -.005), (.43, .012), (.10, .012)], dk, .018)
    elif kind == 1:      # 齿轮
        for a, b, r in ((-.12, .08, .24), (.18, -.12, .17)): g = gear(r * w, r * w * .18, 16, .012, .016, md, tag, a * w, b * h, hole=r * w * .5); o.append(g); o.append(ring(r * w * .15, r * w * .30, .012, .018, dk, tag, 32)); o[-1].location = (a * w, b * h, 0)
    else:      # 弹簧和子弹
        for i in range(9): P([(-.36, .30 - i * .07), (-.10, .27 - i * .07), (-.10, .245 - i * .07), (-.36, .275 - i * .07)], dk)
        for i in range(4): P([(.08, .26 - i * .15), (.28, .26 - i * .15), (.38, .225 - i * .15), (.28, .19 - i * .15), (.08, .19 - i * .15)], md)
    m = Matrix.Translation((x, y, z)) @ Matrix.Rotation(math.radians(90), 4, 'X')
    for q in o: q.matrix_world = m @ q.matrix_world
def xray_far():
    rnd = random.Random(21); dk = mat('dk', (.035, .04, .046), .42, .5, noise=6); put([(-16, 6.6, -9), (16, 6.6, -9), (16, 6.6, 11), (-16, 6.6, 11)], [[0, 1, 2, 3]], dk); put([(-12, -3, -1.75), (12, -3, -1.75), (12, 7, -1.75), (-12, 7, -1.75)], [[0, 1, 2, 3]], mat('fl', (.045, .05, .056), .13, .4)); k = 0
    for j, z in enumerate((-.62, 1.0, 2.62)):
        for i in range(7): x = -4.95 + i * 1.65 + (.0 if j % 2 else .0); lit = (1, 2, 0, 2, 1, 0, 2, 2, 0, 1, 1, 0, 2, 1, 0, 1, 2, 0, 2, 1, 0)[k]; film(x, 6.4, z, 1.36, 1.36, lit, '后', rnd, k % 3); k += 1
    st = mat('fr', (.30, .32, .35), .3, 1, noise=8)      # 一台 X 光机的大环
    for r0, r1, a, b in ((1.95, 2.35, -.35, .35), (1.86, 1.95, -.28, .28), (2.35, 2.42, -.20, .20)): q = ring(r0, r1, a, b, st if r0 != 1.95 else mat('shell', (.10, .11, .12), .30, .2), '后', 128, bev=.03); q.matrix_world = Matrix.Translation((2.1, 4.6, .35)) @ Matrix.Rotation(math.radians(62), 4, 'Z') @ Matrix.Rotation(math.radians(90), 4, 'X') @ q.matrix_world
    for i in range(24): a = 2 * math.pi * i / 24; q = poly([(-.10, -.03), (.10, -.03), (.10, .03), (-.10, .03)], .352, .358, mat('f1', (.62, .80, .92), .5, emit=.45), '后', 0); q.matrix_world = Matrix.Translation((2.1, 4.6, .35)) @ Matrix.Rotation(math.radians(62), 4, 'Z') @ Matrix.Rotation(math.radians(90), 4, 'X') @ Matrix.Rotation(a, 4, 'Z') @ Matrix.Translation((2.15, 0, 0)) @ Matrix.Rotation(math.radians(90), 4, 'Z') @ q.matrix_world
def acrylic(x, y, z, w, h, t, rot, tag, inside, rnd):
    g = mat('acry', (.97, .99, 1), .012, 0, 1, ior=1.49); m = Matrix.Translation((x, y, z)) @ Matrix.Rotation(rot, 4, 'Z') @ Matrix.Rotation(math.radians(90), 4, 'X'); o = [poly([(-w / 2, -h / 2), (w / 2, -h / 2), (w / 2, h / 2), (-w / 2, h / 2)], -t / 2, t / 2, g, tag, .006)]; st = mat('fr', (.30, .32, .35), .3, 1, noise=8)
    for a, b in ((-1, -1), (1, -1), (-1, 1), (1, 1)): o += [poly([(a * w / 2 - .0022, -h / 2), (a * w / 2 + .0022, -h / 2), (a * w / 2 + .0022, h / 2), (a * w / 2 - .0022, h / 2)], b * t / 2 - .0022, b * t / 2 + .0022, mat('mid9', (.8, .92, 1), .4, emit=1.3), tag, 0), poly([(-w / 2, a * h / 2 - .0022), (w / 2, a * h / 2 - .0022), (w / 2, a * h / 2 + .0022), (-w / 2, a * h / 2 + .0022)], b * t / 2 - .0022, b * t / 2 + .0022, mat('mid9', (.8, .92, 1), .4, emit=1.3), tag, 0)]      # 侧面打光的亚克力，棱是亮的
    if inside == 1: o += [gear(w * .30, w * .06, 16, -.012, .012, st, tag, 0, h * .14, hole=w * .15), gear(w * .18, w * .04, 11, -.012, .012, mat('gold', (.86, .64, .28), .24, 1), tag, w * .16, -h * .20, hole=w * .08)]
    if inside == 2: o += [tube([(w * .16 * math.cos(u * .55), -h * .36 + h * .72 * u / 90, w * .16 * math.sin(u * .55)) for u in range(91)], w * .022, st, tag)]
    for q in o: q.matrix_world = m @ q.matrix_world
def xray_near():
    rnd = random.Random(2); acrylic(1.02, -1.95, -.10, .34, .52, .16, .5, '前', 1, rnd); acrylic(.74, -2.12, -.24, .17, .24, .10, -.3, '前', 2, rnd); acrylic(1.24, -1.75, .10, .20, .80, .14, .2, '前', 2, rnd); acrylic(-1.12, -1.9, -.15, .24, .42, .14, -.5, '前', 1, rnd); acrylic(-.90, -2.1, -.30, .12, .14, .08, .3, '前', 0, rnd)
SET = {
 'storm': (storm_far, storm_near, WHITE, TONE, None),
 'amber': (amber_far, amber_near, [((-3.0, -3.4, 2.6), (0, 0, 0), 1.0, 60, None), ((.5, -3.6, .6), (1, -2, -.3), .3, 7, None), ((-2.4, 4.6, 3.4), (0, 4, 0), .8, 90, None)],
   [((1.0, 7.4, .75), (1.0, 9, .75), 2.6, 150, None), ((1.0, 8.4, .8), (.6, 0, .2), 3.4, 760, None), ((-3.8, 6.6, .4), (-2, 1, -.5), 1.0, 480, None), ((3.9, 5.6, -.4), (2.4, 1, -.8), .8, 320, None), ((0, 4.8, -1.75), (0, 2, -.6), 6, 260, .3), ((1.25, -1.35, .25), (1, -2, -.25), .5, 70, None), ((.75, -1.45, -.5), (.9, -2.1, -.2), .35, 34, None), ((-1.3, -1.3, .1), (-1.05, -1.9, -.28), .4, 40, None)], 'amber'),
 'xray': (xray_far, xray_near, [((-3.0, -3.0, 3.4), (0, 2, 0), 1.0, 90, None), ((.4, -3.8, .8), (1, -2, -.2), .3, 8, None), ((-1.8, -1.2, .9), (.8, -2, -.2), .15, 10, 1.0), ((4.2, 2.0, 3.4), (2, 5, 0), .8, 60, None)],
   [((0, 6.0, .4), (0, 0, -1.8), 9, 120, 1.0), ((-4.2, 3.0, 1.2), (-1, 6, .5), 1.0, 30, None), ((2.0, 6.0, .4), (2.1, 3, .3), 1.6, 130, None), ((1.8, -1.0, .2), (1, -2, -.15), .15, 40, 1.0), ((-1.8, -1.1, .1), (-1.1, -1.9, -.2), .12, 14, .8)], 'xray')}
def scene():
    fresh(); S.cycles.max_bounces = 16; S.cycles.transmission_bounces = 14; far, near, W1, T1, _ = SET[WHO]; far(); near(); L = {}
    for k, l in (('白', W1), ('彩', T1)): L[k] = [area(a, b, s, e, sy=y) for a, b, s, e, y in l]
    if WHO == 'xray':
        S.cycles.film_transparent_glass = True; S.cycles.film_transparent_roughness = .1
        for q in L.values():
            for o in q: o.visible_transmission = False; o.visible_glossy = o.location.y > 0
    return L
def two(name, w, h, alpha, L):
    for k in L:
        for q in L: [setattr(o, 'hide_render', q != k) for o in L[q]]
        for m in bpy.data.materials:
            if m.name.startswith(('f0', 'f1', 'f2', 'mid')): i = m.node_tree.nodes['Principled BSDF'].inputs['Emission Strength']; m['e'] = m.get('e', i.default_value); i.default_value = m['e'] if k == '彩' else 0
        shoot(f'幕_{WHO}_{name}_{k}', int(w * K), int(h * K), alpha)
L = scene()
for lay in ('后', '前'):
    if LAY and LAY != lay: continue
    for o in S.objects:
        if o.type == 'MESH': o.visible_camera = (o.get('类') == '前') == (lay == '前')
    cam((0, -5, .35), (0, 2, .35), 42, 3.05, 1.2 if lay == '后' else 6); two(lay, 1600, 900, lay == '前', L)
if LAY in ('', '粒'):
    fresh(); S.cycles.max_bounces = 16; S.cycles.transmission_bounces = 14; rnd = random.Random(3)
    if WHO == 'amber':
        for i in range(8):
            x, y = i % 4 - 1.5, .5 - i // 4
            if i % 4 == 3: q = gear(.30, .05, 14, -.03, .03, mat('br', (.74, .47, .18), .26, 1, noise=11), '粒', hole=.15); q.location = (x, y, 0); q.rotation_euler = (rnd.uniform(.3, .9), rnd.uniform(-.7, .7), 0)
            else: lump(x, y, 0, rnd.uniform(.20, .30), '粒', rnd, False); ball(x + .06, y + .05, .05, .03, mat('air', (1, 1, 1), 0, 0, 1, ior=.66), '粒')
    elif WHO == 'xray':
        for i in range(8):
            x, y = i % 4 - 1.5, .5 - i // 4; h = rnd.uniform(.14, .20); m = Matrix.Translation((x, y, 0)) @ Matrix.Rotation(rnd.uniform(.4, 1.1), 4, 'X') @ Matrix.Rotation(rnd.uniform(.3, 1.2), 4, 'Y')
            q = [disc(0, 0, h * .9, -.05, .05, mat('fr', (.30, .32, .35), .3, 1, noise=8), '粒', 6, .012), disc(0, 0, h * .45, .05, .34, mat('fr', (.30, .32, .35), .3, 1, noise=8), '粒', 24, .01)] if i % 4 == 2 else [poly([(-h, -h), (h, -h), (h, h), (-h, h)], -h, h, mat('acry', (.97, .99, 1), .012, 0, 1, ior=1.49), '粒', .02)]
            for o in q: o.matrix_world = m @ o.matrix_world
    else:
        for i in range(8):
            x, y = i % 4 - 1.5, .5 - i // 4; d = Vector((rnd.uniform(-1, 1), rnd.uniform(-1, 1), rnd.uniform(-.6, .6))).normalized(); l = rnd.uniform(.48, .74); r = l * rnd.uniform(.14, .24); u = d.orthogonal().normalized(); v = d.cross(u); n = 5 + i % 2; vs = [Vector((x, y, 0)) - d * l / 2]
            for t in (-.18, .2): vs += [Vector((x, y, 0)) + d * l * (t + rnd.uniform(-.05, .05)) + (u * math.cos(2 * math.pi * j / n) + v * math.sin(2 * math.pi * j / n)) * r * rnd.uniform(.8, 1.15) for j in range(n)]
            vs.append(Vector((x, y, 0)) + d * l / 2); put([tuple(q) for q in vs], [[0, (j + 1) % n + 1, j + 1] for j in range(n)] + [[j + 1, (j + 1) % n + 1, (j + 1) % n + 1 + n, j + 1 + n] for j in range(n)] + [[j + 1 + n, (j + 1) % n + 1 + n, 2 * n + 1] for j in range(n)], mat('bit', (.97, .98, 1), .01, 0, 1, ior=1.7), '粒', r * .05)
    w = put([(-5, -4, -3), (5, -4, -3), (5, 4, -3), (-5, 4, -3)], [[0, 1, 2, 3]], mat('dk', (.02, .022, .028), .4, .2, noise=2)); w.visible_camera = False
    cam((0, 0, 6), (0, 0, 0), 0, ortho=4); two('粒', 1024, 512, True, {'白': [area((-2.5, 2, 3), (0, 0, 0), .8, 90), area((3, -2, 2), (0, 0, 0), .3, 30)], '彩': [area((1, 1, -2.6), (0, 0, 0), 2.4, 160), area((-3, -2, -1), (0, 0, 0), .8, 90)]})
