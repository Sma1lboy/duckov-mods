"""M7（游戏里叫 MCX Spear，型号 788）。从零建模：外形照公有领域的美国陆军照片描点，尺寸和挂点对齐游戏原枪。
blender -b -P m7.py -- 输出目录 [preview|save|bake] [lod]
分件：body 骨架；core 枪管、活塞、复进簧；bolt、charge、mag、trigger 会动；shell_* 是以后能换成透明壳的块。"""
import sys, os; sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from gunkit import *
import kit; AX = .1628
SHELL = {}                                                  # 每个透明壳的轮廓，写进 json 给皮肤铺碎钻

# ---- 照片描点换算：三段各自从像素换到游戏尺寸 ----
G = lambda x, y: (.73 - (x - 45) * .0002208, .2427 - (y - 155) * .000365)            # 护木
U = lambda x, y: (.3275 - (x - 168) * .000249, .2427 - (y - 112) * .0003326)          # 上机匣
S = lambda x, y: (-.089 - (x - 240) * .0003502, .2266 - (y - 108) * .0003367)         # 枪托

fguard, fmag, fgrip, fstock = Part("frame_guard"), Part("frame_mag", (.2216, .02, 0)), Part("frame_grip"), Part("frame_stock")      # 只有透明皮肤才显示的骨架
follow, mspring, recoil, hammer, slower = Part("follower", (.2216, .02, 0)), Part("magspring", (.2216, .02, 0)), Part("recoil", (-.0200, .1900, 0)), Part("hammer", (.0480, .0720, 0)), Part("shell_lower"); rounds, sear = Part("rounds", (.2216, .02, 0)), Part("sear")
body, core, bolt, charge, trig = Part("body"), Part("core"), Part("bolt"), Part("charge"), Part("trigger", (.092, .060, 0)); mag, smag = Part("mag", (.2216, .02, 0)), Part("shell_mag", (.2216, .02, 0))
sguard, srecv, sgrip, sstock, stock = Part("shell_guard"), Part("shell_recv"), Part("shell_grip"), Part("shell_stock"), Part("stock"); muzz, sights, tec = Part("muzzle"), Part("sights"), Part("ShowIf_Tec")
A = body.add

# ======== 护木（shell_guard）：整圈铝壳，M-LOK 长槽和斜孔都是真的穿透 ========
hg = [(.1040, .0245), (.1085, .0330), (.1215, .0535), (.1255, .0552), (.1600, .0552), (.1660, .0545), (.2130, .0405), (.2180, .0385), (.2427, .0290)]
hi = [(.1080, .0225), (.1120, .0310), (.1235, .0488), (.1270, .0510), (.1590, .0510), (.1645, .0503), (.2110, .0365), (.2160, .0345), (.2400, .0250)]
ZA, ZB = .3310, .7265
def decal(polys, tab, e=.0006):
    """简化版的孔：按截面各折面切开，贴着外表面放一片黑面，两侧各一份。"""
    vs, fs = [], []
    for poly in polys:
        for (y0, w0), (y1, w1) in zip(tab, tab[1:]):
            q = [tuple(p) for p in poly]
            for lim, sg in ((y0, 1), (y1, -1)):
                o = []
                for i, a in enumerate(q):
                    b = q[(i + 1) % len(q)]; da, db = (a[1] - lim) * sg, (b[1] - lim) * sg
                    if da >= 0: o.append(a)
                    if da * db < 0: t = da / (da - db); o.append((a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t))
                q = o
            q = [a for i, a in enumerate(q) if math.dist(a, q[i - 1]) > 1e-6]
            if len(q) < 3: continue
            for sx in (1, -1):
                f = [B(z, y, sx * (w0 + (w1 - w0) * (y - y0) / (y1 - y0) + e)) for z, y in q]; n = sum(((f[i] - f[0]).cross(f[i + 1] - f[0]) for i in range(1, len(f) - 1)), Vector()); f = f if n.y * -sx > 0 else f[::-1]; fs.append(list(range(len(vs), len(vs) + len(f)))); vs += f
    me = bpy.data.meshes.new("decal"); me.from_pydata([tuple(v) for v in vs], [], fs)
    for n in kit.ZONES: me.materials.append(bpy.data.materials[n])
    for p in me.polygons: p.material_index = kit.ZONES.index("dark")
    o = bpy.data.objects.new("decal", me); bpy.context.collection.objects.link(o); return o
h = sect([(ZA, half(hg)), (ZB, half(hg))], "paint", "guard") if LOD else cut(sect([(ZA, half(hg)), (ZB, half(hg))], "paint", "guard"), sect([(ZA - .02, half(hi)), (ZB + .02, half(hi))], "paint"))
h = dig(h, [at(G, (905, 100), (905, 172), (960, 226), (2100, 226), (2100, 100))], "paint")                                    # 后半截上沿让给机匣前伸的导轨座
rows = [rnd(at(G, (112, 158), (165, 158), (198, 192), (198, 338), (82, 338), (82, 176)), .004)]
rows += [rnd(at(G, (x - 48, 153), (x + 38, 153), (x + 54, 172), (x + 50, 188), (x - 30, 188), (x - 52, 168)), .003) for x in (277, 412, 547, 682, 820)]
rows += [slot(*sorted((G(a, 0)[0], G(b, 0)[0])), G(0, y)[1], .0152) for y, r in ((232, ((232, 438), (490, 697), (745, 880))), (301, ((228, 437), (485, 698), (742, 890)))) for a, b in r]
rows += [slot(*sorted((G(a, 0)[0], G(a + 206, 0)[0])), G(0, 398)[1], .0168) for a in (75, 332, 590, 848, 1107, 1367)]
rows += [slot(*sorted((G(a, 0)[0], G(b, 0)[0])), G(0, 486)[1], .0075) for a, b in ((85, 290), (340, 545))] + [rnd(at(G, (x, 520), (x + 100, 520), (x + 178, 464), (x + 78, 464)), .0022) for x in [600 + 138 * i for i in range(6)]] + [rnd(at(G, (x, 252), (x + 38, 252), (x + 82, 345), (x + 70, 352), (x + 14, 352), (x, 335)), .003) for x in [1072 + 101 * i for i in range(7)]]
if LOD: sguard.add(decal(rows, hg))
else: h = dig(h, rows[:-15], "paint"); h = dig(h, rows[-15:], "paint")
def inside(tab, e=.0006): return lambda x, y, z: tab[0][0] < y and abs(x) < next((a[1] + (b[1] - a[1]) * (y - a[0]) / (b[0] - a[0]) for a, b in zip(tab, tab[1:]) if a[0] <= y <= b[0]), 0) + e
sguard.add(bevel(h, .0010, 1, 40, inside(hi)))
hs = half(hg); cut_ = lambda pts, y: [p for p in pts if p[1] < y] and ([p for p in pts[:len(pts) // 2] if p[1] < y] + [(-.0390, y), (.0390, y)] + [p for p in pts[len(pts) // 2:] if p[1] < y])
SHELL["shell_guard"] = {"往里可用": .0165, "段": [{"z": [.5400, ZB], "轮廓": [crown(hs)]}, {"z": [ZA, .5400], "轮廓": [crown(cut_(hs, .2160))]}]}
# 后下方的喇叭口：两侧各三道斜槽
f = sect([(z, half(p)) for z, p in ((.4130, [(.1030, .0240), (.1060, .0300), (.1160, .0440)]), (.3960, [(.0830, .0310), (.0870, .0360), (.1160, .0440)]), (.3310, [(.0815, .0320), (.0860, .0372), (.1160, .0440)]))], "paint", "flare")
fr_ = [rnd(at(G, (x, 468), (x + 44, 468), (x + 88, 566), (x + 40, 566)), .003) for x in (1566, 1656, 1746)]
if LOD: sguard.add(bevel(f), decal(fr_, [(.0860, .0372), (.1160, .0440)], .0010))
else: f = cut(f, sect([(z, half(p)) for z, p in ((.42, [(.09, .020), (.13, .034)]), (.32, [(.0880, .0300), (.13, .034)]))], "paint")); f = dig(f, [rnd(at(G, (x, 468), (x + 44, 468), (x + 88, 566), (x + 40, 566)), .003) for x in (1566, 1656, 1746)], "paint"); sguard.add(bevel(f, .0011, 1, 40))
# 骨架：前箍、后箍、QD 背带座、护木螺丝
for z0, z1 in ((.7225, .7300), (.3275, .3345)):
    c = cut(sect([(z, half([(y, w + .0012) for y, w in hg])) for z in (z0, z1)], "paint", "hoop"), sect([(z, half([(y, w - .0015) for y, w in hi])) for z in (z0 - .01, z1 + .01)], "paint")); A(bevel(c if z0 > .5 else dig(c, [at(G, (900, 100), (900, 226), (2100, 226), (2100, 100))], "paint"), .0012, 1, 40))
qz, qy = G(1008, 280)
for sx in (1, -1):
    o = pin(qz, qy, sx * .0400, sx * .0520, .0125, "steel", n=22); A(bevel(cut(o, pin(qz, qy, sx * .044, sx * .06, .0078, "steel", n=16)), .0012, 1))
    z, y = G(1838, 250); screw(body, z, y, sx * .0470)
    fine(lambda: screw(body, *G(1620, 398), sx * .0580, .0040, "trim"))
    o = cut(prof(rnd(at(G, (1478, 372), (1500, 350), (1690, 352), (1780, 338), (1780, 456), (1500, 456), (1478, 440)), .004), *sorted((sx * .0535, sx * .0585)), "polymer"), prof(rnd(at(G, (1580, 372), (1690, 372), (1765, 404), (1690, 436), (1580, 436)), .003), *sorted((sx * .0578, sx * .07)), "polymer")); A(bevel(o, .001, 1))          # 护木后端的快拆片
# 下导轨：配件握把装在这里
A(*[bevel(o, .0008, 1) for o in move(rail(.432, .641, "paint", n=11, w=.0250, h=.0215), y=.1046, roll=180)])

# ======== 上导轨 ========
A(*[bevel(o, .0008, 1) for o in move(rail(-.0480, .7290, "paint", n=39, w=.0300, h=.0189), y=.2427)])
# ======== 上机匣：前面的导轨座一直伸到护木中段 ========
ext = dig(sect([(z, half([(.2145, .0339), (.2432, .0291)])) for z in (.3270, G(1010, 0)[0])], "paint", "ext"), ([] if LOD else [slot(*sorted((G(a, 0)[0], G(a + 94, 0)[0])), G(0, 186)[1], .0085) for a in [1045 + 121 * i for i in range(5)]]) + [at(G, (1000, 150), (1000, 230), (1052, 230), (1010, 175))], "paint"); A(bevel(ext, .0011, 1, 40))
if LOD: A(decal([slot(*sorted((G(a, 0)[0], G(a + 94, 0)[0])), G(0, 186)[1], .0085) for a in [1045 + 121 * i for i in range(5)]], [(.2145, .0339), (.2432, .0291)]))
A(bevel(box(.32, .72, .2355, .2435, -.0225, .0225, "paint"), .001, 1))
cs = lambda k=0: half([(.1120, .0400 - k), (.1165, .0450 - k), (.1500, .0455 - k), (.1920, .0455 - k), (.2020, .0400 - k), (.2110, .0345 - k * .6), (.2432, .0290 - k * .4)])
full = lambda k: sect([(.3280, cs(k)), (-.0470, cs(k)), (-.0660, half([(.1150, .0290), (.1200, .0335), (.1500, .0345), (.1920, .0340), (.2020, .0310), (.2110, .0290), (.2300, .0250)])), (-.0890, half([(.1150, .0240), (.1200, .0270), (.1500, .0275), (.1920, .0275), (.2020, .0275), (.2110, .0270), (.2280, .0230)]))], "paint", "upper")
seam = [(.35, .11), (.0050, .11), (-.0050, .1125), (-.0190, .1225), (-.0310, .1390), (-.0390, .1580), (-.0420, .1750), (-.0420, .25), (.35, .25)]
up = inter(full(0), prof(seam, -.1, .1, "paint"))
up = cut(up, box(-.0200, .3000, .1360, .1975, -.0350, .0350, "dark"))
up = dig(up, [rect(.1520, .2740, .1440, .1920, .004)], "dark", .02, .1)                                                             # 右侧抛壳口
PAN = rnd([(-.0130, .1770), (.1040, .1770), (.1040, .1990), (.0960, .2055), (-.0060, .2055), (-.0130, .1990)], .004); up = dig(up, [PAN], "dark", -.1, -.02)      # 左侧机匣窗
z0, y0 = U(1230, 385); z1, y1 = U(430, 333); up = dig(up, [slot(z0, z1, (y0 + y1) / 2, y1 - y0)], "dark", -.1, -.0405)
a, b = U(805, 308), U(345, 238); up = dig(up, [slot(a[0] - .0012, b[0] + .0012, (a[1] + b[1]) / 2, b[1] - a[1] + .0024)], "dark", -.1, -.0385)
A(bevel(up, .0013, 1, 30, lambda x, y, z: abs(x) < .0355 and .1355 < y < .1980))
seam2 = [(-.2, 0), (.0056, 0), (.0056, .1093), (-.0056, .1118), (-.0199, .1219), (-.0320, .1386), (-.0399, .1578), (-.0429, .1749), (-.0429, .3), (-.2, .3)]
rear = inter(full(0), prof(seam2, -.1, .1, "paint")); rear = dig(rear, [rnd(at(U, (1672, 214), (1740, 210), (1790, 248), (1788, 268), (1690, 272), (1668, 256)), .003)], "paint"); A(bevel(rear, .0013, 1 if LOD else 2, 30))
# 左侧长条盖板、拉机柄滑槽上下的凸棱
o = prof(slot(a[0], b[0], (a[1] + b[1]) / 2, b[1] - a[1]), -.0440, -.0385, "steel"); o = dig(o, [slot(a[0] + .018, b[0] - .018, (a[1] + b[1]) / 2, .0115)], "steel", -.1, -.0420); A(bevel(o, .0008, 1))
for z in (a[0] + .0085, b[0] - .0085): screw(body, z, (a[1] + b[1]) / 2, -.0425, .0055)
for sx in (-1, 1):
    for y, t in ((.1735, .0034), (.1465, .0034), (.1235, .0042)):
        q0 = -.0360 if y > .13 else .012; q1 = z0 + .19 if sx < 0 else .1300; A(bevel(prof([(q0, y - t), (q1, y - t), (q1 - .003, y + t), (q0 + .005, y + t)], *sorted((sx * .0440, sx * .0478)), "paint", name="rib"), .0011, 1))
A(bevel(prof(slot(z0 + .002, U(800, 0)[0], (y0 + y1) / 2, .0135), -.0428, -.0400, "polymer"), .0006, 1))
# 机匣侧窗盖
o = prof([(z * .984 + .0007, y * .966 + .0065) for z, y in PAN], -.0452, -.0330, "paint", name="panel"); inner = lambda k: rnd([(-.0050, .1822), (.0960, .1822), (.0960, .1935), (.0900, .1975), (.0010, .1975), (-.0050, .1935)], .003)
o = inter(o, sect([(z, half([(.1120, .0400), (.1165, .0449), (.1500, .0454), (.1920, .0454), (.2020, .0399), (.2110, .0344), (.2432, .0290)])) for z in (-.05, .3)], "paint")); srecv.add(bevel(dig(o, [inner(0)], "paint", -.1, -.0438), .0008, 1))
# 右侧：防尘盖（打开挂在下面）、抛壳挡块
o = prof(rect(.1560, .2700, .1180, .1440, .003), .0470, .0512, "steel"); A(bevel(dig(o, [rect(.1660, .2020, .1225, .1385, .003), rect(.2180, .2600, .1225, .1385, .003)], "steel", .0502, .1), .0009, 1)); A(bevel(lathe([(.1540, .0036), (.2720, .0036)], "steel", y=.1445, x=.0480, n=6 if LOD else 12), .0006, 1))
A(bevel(mesh("deflector", [B(z, y, x) for z, y, x in ((.1500, .1560, .044), (.1500, .1560, .0635), (.1480, .1960, .0600), (.1480, .1990, .038), (.1080, .1560, .044), (.1300, .1560, .0610), (.1300, .1940, .0575), (.1080, .1980, .038))], [[0, 1, 2, 3], [4, 5, 6, 7], [0, 1, 5, 4], [1, 2, 6, 5], [2, 3, 7, 6], [3, 0, 4, 7]], "paint"), .0022))

# ======== 下机匣 ========
low = prof([(.3100, .1080), (.3085, .0950), (.3010, .0880), (.3000, .0430), (.3040, .0340), (.3040, .0225), (.1490, -.0040), (.1465, .0520), (.0600, .0520), (.0450, .0590), (.0100, .0740), (-.0240, .0900), (-.0380, .0800), (-.0540, .0800), (-.0700, .0890), (-.0890, .1040), (-.0890, .1300), (-.0350, .1300), (-.0199, .1212), (-.0056, .1111), (.0056, .1111), (.3040, .1111)], -.0350, .0350, "paint", name="lower")
low = cut(low, *[box(-.12, .1400, -.02, .1040, *sorted((sx * .0275, sx * .1)), "paint") for sx in (1, -1)])
low = cut(low, box(.1535, .2935, -.05, .0950, -.0318, .0318, "dark")); low = cut(low, pin(-.0510, .1035, -.1, .1, .0075, "paint", n=8 if LOD else 18)); low = cut(low, box(.0240, .1385, .0590, .0960, -.0235, .0235, "dark")); LW = rnd([(.1400, .0610), (.0560, .0610), (.0220, .0770), (.0220, .0970), (.1400, .0970)], .006); low = dig(low, [LW], "dark"); A(bevel(low, .0016, 1, 30, lambda x, y, z: abs(x) < .0240 or (.1530 < z < .2940 and abs(x) < .0322)))
lip = sect([(z, [(-w, y), (-w, y + .0105), (-w + .0050, y + .0155), (w - .0050, y + .0155), (w, y + .0105), (w, y)]) for z, y, w in ((.3052, .0205, .0405), (.1485, -.0055, .0405))], "paint", "lip"); A(bevel(cut(lip, box(.1535, .2935, -.05, .0950, -.0318, .0318, "dark")), .0016))
both(body, bevel(cut(pin(-.0510, .1035, .0200, .0305, .0195, "paint", n=10 if LOD else 28), pin(-.0510, .1035, .01, .05, .0088, "paint", n=8 if LOD else 18)), .0018, 1)); both(body, bevel(cut(pin(-.0510, .1035, .0200, .0325, .0135, "steel", n=10 if LOD else 24), pin(-.0510, .1035, .01, .05, .0088, "steel", n=8 if LOD else 18)), .0012, 1))
for sx in (1, -1):      # 弹匣井两侧的浅凸台、保险片周围的凸台
    A(bevel(prof(rnd([(.2900, .0460), (.2900, .0900), (.2100, .0900), (.1900, .0780), (.1900, .0300)], .005), *sorted((sx * .0340, sx * .0362)), "paint", .03), .0012, 1)); slower.add(bevel(prof([(.081 + (z - .081) * .988, .079 + (y - .079) * .972) for z, y in LW], *sorted((sx * .0240, sx * .0290)), "paint"), .0010, 1))
    for z, y, r in ((.3020, .1000, .0068), (.0095, .0965, .0062)): A(bevel(pin(z, y, sx * .0250, sx * (.0385 if z > .1 else .0318), r + .0045, "paint", n=8 if LOD else 20), .0014, 1), bevel(pin(z, y, sx * .03, sx * (.0402 if z > .1 else .0335), r, "steel", n=8 if LOD else 18, dome=.12), .0007, 1))
    fine(lambda: [A(bevel(pin(z, y, sx * .02, sx * .0300, r, "steel", n=12, dome=.15), .0004, 1)) for z, y, r in ((.0980, .0690, .0036), (.1330, .0830, .0032), (.0480, .1050, .0028))])
    # 保险拨杆
    z, y = .0500, .0795; A(bevel(pin(z, y, sx * .028, sx * .0335, .0092, "steel", n=10 if LOD else 22), .0008, 1), bevel(prof(rnd([(z + .0125, y), (z + .003, y + .0068), (z - .020, y + .0045), (z - .031, y + .0055), (z - .031, y - .0055), (z - .020, y - .0045), (z + .003, y - .0068)], .002), *sorted((sx * .0330, sx * .0385)), "steel"), .0012, 1))
    # 空仓挂机和弹匣卡榫，左右都有
    A(bevel(prof(rnd([(.1700, .0930), (.1410, .0930), (.1410, .1180), (.1360, .1260), (.1410, .1350), (.1520, .1350), (.1560, .1260), (.1500, .1160), (.1500, .1010), (.1700, .1010)], .0022), *sorted((sx * .0270, sx * .0474)), "steel"), .0011, 1), bevel(pin(.1460, .1290, sx * .036, sx * .0495, .0084, "steel", n=8 if LOD else 18, dome=.1), .0012, 1))
    A(bevel(prof(slot(.1560, .1960, .0800, .0100), *sorted((sx * .0345, sx * .0392)), "steel"), .001, 1), bevel(prof(rnd([(.1610, .0905), (.1340, .0905), (.1310, .0850), (.1330, .0700), (.1420, .0680), (.1610, .0745)], .0025), *sorted((sx * .0330, sx * .0440)), "steel", .05), .0015, 1))
    fine(lambda: [A(bevel(box(.1350 + i * .0045, .1370 + i * .0045, .0720, .0880, *sorted((sx * .0425, sx * .0452)), "steel"), .0004, 1)) for i in range(5)])
# 扳机护圈
g = prof(rnd([(.1500, -.0060), (.1050, -.0110), (.0520, -.0050), (.0520, .0560), (.1500, .0560)], .004), -.0150, .0150, "paint", name="guardring"); g = dig(g, [rnd([(.1430, .0040), (.1360, -.0010), (.1050, -.0045), (.0720, .0000), (.0640, .0060), (.0640, .0530), (.1430, .0530)], .006, 4)], "paint"); A(bevel(g, .0022))
T = [(.0985, .0580, .0060), (.0965, .0460, .0052), (.0915, .0330, .0046), (.0865, .0200, .0040), (.0855, .0110, .0032)]; arcz = [(.0985, .0600), (.0962, .0530), (.0930, .0460), (.0895, .0385), (.0868, .0310), (.0855, .0235), (.0862, .0165), (.0890, .0100)]
trig.add(bevel(prof([(z + .0062 - i * .0005, y) for i, (z, y) in enumerate(arcz)] + [(z - .0030 + i * .0002, y) for i, (z, y) in reversed(list(enumerate(arcz)))], -.0048, .0048, "steel"), .0015))
# 后面的 T 形拉机柄
charge2 = [bevel(prof(rnd([(.0000, .2330), (-.0520, .2330), (-.0520, .2432), (.0000, .2432)], .002), -.0130, .0130, "steel"), .0012, 1), bevel(sect([(-.0480, half([(.2315, .0340), (.2440, .0340)])), (-.0600, half([(.2300, .0370), (.2450, .0370)])), (-.0640, half([(.2320, .0330), (.2430, .0330)]))], "steel", "tee"), .0020)]; A(*charge2)
for sx in (1, -1): A(bevel(prof(rnd([(-.0350, .2310), (-.0560, .2290), (-.0660, .2320), (-.0660, .2430), (-.0560, .2460), (-.0350, .2440)], .003), *sorted((sx * .0330, sx * .0415)), "steel"), .0016, 1))
fine(lambda: [A(bevel(box(-.0655, -.0635, .2325 + i * .0035, .2343 + i * .0035, -.03, .03, "steel"), .0004, 1)) for i in range(3)])

SHELL["shell_recv"] = {"往里可用": .0165, "侧轮廓": [[round(z, 4), round(y, 4)] for z, y in PAN], "外面x": .0452, "两侧": False}
SHELL["shell_lower"] = {"往里可用": .0050, "侧轮廓": [[round(z, 4), round(y, 4)] for z, y in LW], "外面x": .0290, "两侧": True}
# ======== 击发组：击锤、阻铁、单发阻铁、弹簧和轴，平时被下机匣盖住 ========
hammer.add(bevel(prof(rnd([(.0480, .0640), (.0580, .0690), (.0590, .0800), (.0560, .0930), (.0480, .0985), (.0350, .0990), (.0340, .0930), (.0450, .0890), (.0440, .0790), (.0400, .0700)], .0020), -.0055, .0055, "steel", name="hammer"), .0011, 1), bevel(pin(.0480, .0720, -.0088, .0088, .0066, "steel", n=16), .0008, 1))
C0_ = sear.add
C0_(bevel(prof(rnd([(.1220, .0660), (.0860, .0640), (.0700, .0660), (.0680, .0730), (.0760, .0740), (.0860, .0700), (.1080, .0730), (.1220, .0730)], .0015), -.0062, .0062, "trim", name="sear"), .0009, 1), bevel(prof(rnd([(.1050, .0745), (.0800, .0750), (.0660, .0830), (.0620, .0920), (.0670, .0925), (.0730, .0850), (.0850, .0810), (.1050, .0800)], .0015), -.0030, .0030, "steel", name="disconnector"), .0008, 1), bevel(prof(rnd([(.1300, .0790), (.1160, .0780), (.1080, .0900), (.1120, .0945), (.1210, .0850), (.1300, .0850)], .0015), .0060, .0120, "steel", name="autosear"), .0008, 1))
for z, y, rr in ((.0480, .0720, .0036), (.0980, .0690, .0036), (.1240, .0820, .0028), (.0330, .0840, .0040)): C0_(bevel(pin(z, y, -.0232, .0232, rr, "trim", n=12), .0004, 1))
for sx in (1, -1): C0_(wire([B(.0480 + .0088 * math.sin(6.2832 * i / 9), .0720 + .0088 * math.cos(6.2832 * i / 9), sx * (.0092 + .0100 * i / 36)) for i in range(37)] + [B(.0700, .0640, sx * .0192), B(.0930, .0635, sx * .0192)], .0011, "trim", 5)) if not LOD else 0
C0_(wire([B(.1080, .0660 + .0100 * i / 32, 0) + Vector((.0032 * math.sin(6.2832 * i / 8), .0032 * math.cos(6.2832 * i / 8), 0)) for i in range(33)], .0008, "trim", 4)) if not LOD else 0

# ======== 左侧折叠拉机柄（charge）：可以沿滑槽后拉 ========
yc = (y0 + y1) / 2; c = prof(rnd([(.3230, yc - .0125), (.3230, yc + .0140), (.3000, yc + .0140), (.2960, yc + .0270), (.2790, yc + .0270), (.2750, yc + .0160), (.2470, yc + .0130), (.2470, yc - .0160), (.2750, yc - .0160)], .0028), -.0600, -.0495, "trim", name="handle")
c = dig(c, [rnd([(.3150, yc - .007), (.3150, yc + .008), (.3030, yc + .008), (.3030, yc - .007)], .003)], "trim", -.1, -.0555); c = dig(c, [slot(.2580, .2730, yc, .0085)], "trim"); c = cut(c, pin(.2880, yc, -.1, 0, .0034, "trim", n=12)); charge.add(bevel(c, .0014))
charge.add(bevel(box(.2380, .2600, yc - .0078, yc + .0078, -.0560, -.0415, "steel"), .0012, 1), bevel(pin(.2660, yc, -.0590, -.0450, .0040, "steel", n=12), .0006, 1), bevel(vlathe([(yc - .0145, .0038), (yc + .0125, .0038)], "steel", .2485, -.0545, 14), .0006, 1)); charge.add(bevel(prof([(.3230, yc - .0125), (.3300, yc - .0100), (.3300, yc + .0110), (.3230, yc + .0140)], -.0690, -.0500, "trim"), .0018))
fine(lambda: [charge.add(bevel(box(.3245 + i * .0022, .3256 + i * .0022, yc - .009, yc + .010, -.0702, -.0680, "trim"), .0003, 1)) for i in range(2)])

# ======== 内部机件（core、bolt） ========
C = core.add
C(L([(.2900, .0235), (.3500, .0235), (.3540, .0205), (.4200, .0205), (.4240, .0178), (.6100, .0170), (.7300, .0165)], w=.0010), L([(.7280, .0185), (.7360, .0200), (.7420, .0200), (.7440, .0182), (.7650, .0182)], hollow=(.0070, .03)))
C(bevel(prof(rnd([(.6060, .1440), (.6400, .1440), (.6400, .2220), (.6060, .2220)], .004), -.0190, .0190, "steel", name="gas"), .0022), L([(.5980, .0235), (.6020, .0245), (.6440, .0245), (.6480, .0235)]), L([(.6380, .0105), (.7280, .0105), (.7300, .0125), (.7420, .0125), (.7450, .0100)], y=.2105, n=18), L([(.3300, .0062), (.4200, .0062), (.4220, .0088), (.6100, .0088)], y=.2105, n=16))
C(coil(.3420, .4180, .2105, 0, .0098, .0016, 11), L([(.4180, .0120), (.4240, .0120)], y=.2105, n=16)); fine(lambda: [C(L([(z - .0020, .0205), (z + .0020, .0205)], n=22, w=.0005)) for z in (.4450, .4560, .4670, .4780, .4890)])
for x in (-.0195, .0): recoil.add(coil(-.0180, .1500, .1900, x, .0068, .0013, 15 if x < 0 else 13), lathe([(-.0200, .0040), (.1500, .0040)], "steel", y=.1900, x=x, n=8))
b = [L([(.0300, .0165), (.0340, .0195), (.2280, .0195), (.2300, .0168), (.2430, .0168), (.2450, .0195), (.2560, .0195)], y=AX, n=24), bevel(box(.0400, .2300, .1400, .1820, -.0250, .0250, "steel"), .0030), bevel(box(.0600, .2050, .1500, .1760, .0235, .0290, "steel"), .0012, 1), L([(.2550, .0125), (.2590, .0150), (.2720, .0150), (.2740, .0135)], "trim", n=16)]
bolt.add(*b); fine(lambda: [bolt.add(bevel(box(.1700 + i * .0070, .1732 + i * .0070, .1530, .1730, .0280, .0312, "trim"), .0006, 1)) for i in range(5)])

# ======== 弹匣：骨架是四角立柱、底板、托弹板、弹簧和两列子弹；外壳是 shell_mag ========
MZ0, MZ1, MB = .1545, .2915, -.1450; ztop = lambda z: .0215 + (z - .3052) * .166 + .024
n = 8          # 16 发，一直排到底板上面，露在井外的半截也是满的
for i in range(n * 2):
    y = .0290 - (i // 2) * .0166 - (i % 2) * .0083; x = .0118 if i % 2 else -.0118; k = 6 if LOD else 12
    if LOD and i > 1: break
    r = lathe([(.1660, .0060), (.1690, .0075), (.1700, .0062), (.1720, .0062), (.1735, .0078), (.2380, .0074), (.2460, .0050), (.2540, .0049), (.2720, .0032), (.2840, .0008)], "brass", y=y, x=x, n=k)
    for p in r.data.polygons:
        p.use_smooth = True
        if min(r.data.vertices[v].co.x for v in p.vertices) > .2535: p.material_index = kit.ZONES.index("trim")
    rounds.add(r)
loop = rnd([(.1680, -.0165), (.2780, -.0165), (.2780, .0165), (.1680, .0165)], .010, 2); TN = 3      # 方形弹簧，满匣时压紧
if not LOD: mspring.add(wire([B(z, -.1220 - .0065 * i / (TN * len(loop)), x) for i in range(TN * len(loop) + 1) for z, x in (loop[i % len(loop)],)], .0015, "trim", 5)); 
follow.add(bevel(box(.1600, .2860, -.1180, -.1100, -.0195, .0195, "polymer"), .0016, 1), bevel(box(.1700, .2500, -.1110, -.1028, -.0190, .0000, "polymer"), .0022, 1), bevel(box(.1640, .1720, -.1300, -.1180, -.0150, .0150, "polymer"), .0014, 1), bevel(box(.2740, .2820, -.1300, -.1180, -.0150, .0150, "polymer"), .0014, 1))
mag.add(bevel(prof(rnd([(MZ0 - .0055, MB), (MZ1 + .0045, MB - .0005), (MZ1 + .0045, MB + .0185), (MZ0 - .0055, MB + .0230)], .004), -.0345, .0345, "polymer", name="base"), .0030)); fine(lambda: both(mag, bevel(prof(rnd([(.1700, MB + .0060), (.2780, MB + .0060), (.2780, MB + .0135), (.1700, MB + .0160)], .002), .0340, .0357, "polymer"), .0008, 1)))
m = prof([(MZ0, MB + .015), (MZ1, MB + .015), (MZ1, ztop(MZ1)), (MZ0, ztop(MZ0))], -.0290, .0290, "polymer", name="magshell"); m = cut(m, box(MZ0 + .003, MZ1 - .003, MB + .01, .08, -.0262, .0262, "dark")); smag.add(bevel(m, .0040, 1 if LOD else 3))
ln = lambda y: (lambda z: y + (z - .2216) * .09)
for sx in (1, -1):      # 竖筋、斜横带、四块凸面板
    X = lambda a, b: sorted((sx * a, sx * b))
    for za, zb in ((.1585, .1880), (.1910, .2185), (.2215, .2460), (.2580, .2875)):
        for ya, yb in ((-.1210, -.0820), (-.0730, -.0140)): lo_, hi_ = ln(ya), ln(yb); smag.add(bevel(prof(rnd([(za, lo_(za)), (zb, lo_(zb)), (zb, hi_(zb)), (za, hi_(za))], .003), *X(.0282, .0308), "polymer", name="pad"), .0010, 1))
    fine(lambda: [smag.add(bevel(prof(rnd([(.1585, ln(y)(.1585)), (.2875, ln(y)(.2875)), (.2875, ln(y)(.2875) + .0055), (.1585, ln(y)(.1585) + .0055)], .0015), *X(.0282, .0318), "polymer"), .0008, 1)) for y in (-.0805, -.0100)])

MT = [.0215, -.0300, -.0800, MB + .0200]
SHELL["shell_mag"] = {"往里可用": .0110, "站点": [{"中心": [.2230, y], "朝向": [0, -1], "截面": [[round(x, 4), round(z, 4)] for x, z in crown([(-.0290, -.0600), (-.0210, -.0680), (.0210, -.0680), (.0290, -.0600), (.0290, .0600), (.0210, .0680), (-.0210, .0680), (-.0290, .0600)])]} for y in MT]}
for z in (MZ0 + .0040, MZ1 - .0040):       # 透明时的弹匣骨架：四角立柱、上下箍、中腰一道斜箍
    for x in (-.0262, .0262): fmag.add(bevel(box(z - .0056, z + .0056, MB + .012, ztop(z), x - .0050, x + .0050, "steel"), .0016, 1))
def band(y, t, w=.0322, k=.09): o = prof([(MZ0 - .0008, ln(y)(MZ0)), (MZ1 + .0008, ln(y)(MZ1)), (MZ1 + .0008, ln(y)(MZ1) + t), (MZ0 - .0008, ln(y)(MZ0) + t)], -w, w, "steel", name="band"); return bevel(cut(o, box(MZ0 + .009, MZ1 - .009, -.2, .2, -w + .0040, w - .0040, "steel")), .0011, 1)
fmag.add(band(-.0480, .0060), band(MB + .0200, .0060), band(.0060, .0070)); fine(lambda: [screw(fmag, z, y, .0318, .0030, "trim", True) for z in (.1600, .2860) for y in (-.0450, -.1180)])

# ======== 握把（shell_grip） ========
FB = [((.0610, .0590), (-.0340, .0900), .0262), ((.0610, .0300), (-.0135, .0480), .0258), ((.0590, .0040), (-.0135, .0230), .0262), ((.0480, -.0115), (-.0225, .0040), .0272), ((.0345, -.0300), (-.0400, -.0130), .0288), ((.0245, -.0560), (-.0530, -.0330), .0300), ((.0155, -.0850), (-.0650, -.0600), .0306), ((.0100, -.1035), (-.0730, -.0790), .0308)]
n = 12 if LOD else 28; vs = []
for f, k, w in FB:
    f, k = Vector(f), Vector(k); c, d = (f + k) / 2, (f - k) / 2
    for i in range(n): t = 2 * math.pi * i / n; e = math.copysign(abs(math.cos(t)) ** .72, math.cos(t)); vs.append(B(c.x + d.x * e, c.y + d.y * e, w * math.copysign(abs(math.sin(t)) ** .60, math.sin(t))))
sgrip.add(bevel(mesh("grip", vs, [list(range(n)), [i + n * (len(FB) - 1) for i in range(n)]] + [[j * n + i, j * n + (i + 1) % n, (j + 1) * n + (i + 1) % n, (j + 1) * n + i] for j in range(len(FB) - 1) for i in range(n)], "polymer"), .0022, 2, 50))
A(bevel(prof(rnd([(.0300, -.1090), (.0285, -.1240), (.0220, -.1275), (-.0770, -.0945), (-.0790, -.0830), (-.0740, -.0760), (.0100, -.1010)], .004), -.0325, .0325, "polymer", name="gripbase"), .0030))
def along(t, k):       # 握把前后沿上的点
    q = 3 + t * 4; i = min(int(q), 6); u = q - i; return Vector(FB[i][k]) * (1 - u) + Vector(FB[i + 1][k]) * u
fine(lambda: [sgrip.add(bevel(prof([(p.x - .0035, p.y - .0030), (p.x + .0004, p.y - .0026), (p.x + .0012, p.y + .0004), (p.x - .0025, p.y + .0030)], -.0150, .0150, "polymer"), 0, 1)) for i in range(13) for p in (along(.10 + i * .066, 0),)] + [sgrip.add(bevel(prof([(p.x + .0025, p.y - .0032), (p.x - .0013, p.y - .0006), (p.x - .0004, p.y + .0026), (p.x + .0035, p.y + .0030)], -.0160, .0160, "polymer"), 0, 1)) for i in range(15) for p in (along(.04 + i * .063, 1),)])
for sx in (1, -1): pa, pb, pc, pd = along(.16, 0), along(.92, 0), along(.92, 1), along(.10, 1); i = lambda p, q, k: tuple(p.lerp(q, k)); sgrip.add(bevel(prof(rnd([i(pa, pd, .16), i(pb, pc, .16), i(pc, pb, .20), i(pd, pa, .22)], .006), *sorted((sx * .0250, sx * .0313)), "polymer", .04, name="gripad"), .0014, 1))
A(bevel(prof([(.0400, .0300), (.0000, .0180), (-.0080, .0480), (-.0200, .0820), (.0450, .0600)], -.0120, .0120, "steel"), .0014, 1), bevel(prof([(.0160, .0300), (-.0100, .0300), (-.0540, -.0650), (-.0280, -.0740)], -.0080, .0080, "steel"), .001, 1))       # 握把芯，换透明壳后看得到

st_ = []
for f, k, w in FB[2:]: f, k = Vector(f), Vector(k); c, d = (f + k) / 2, (f - k); st_.append({"中心": [round(c.x, 4), round(c.y, 4)], "朝向": [round(-d.normalized().y, 4), round(d.normalized().x, 4)], "截面": [[round(w * math.copysign(abs(math.sin(t)) ** .60, math.sin(t)), 4), round(d.length / 2 * math.copysign(abs(math.cos(t)) ** .72, math.cos(t)), 4)] for t in [2 * math.pi * q / 20 for q in range(20)]]})
SHELL["shell_grip"] = {"往里可用": .0110, "站点": st_, "说明": "截面的第二个数沿 前沿到后沿 的方向，正数朝前"}
for k_, sg in ((0, 1), (1, -1)):           # 前后两条背带加上下箍
    q = [along(-.70 + i / 8 * 1.68, k_) for i in range(9)]; fgrip.add(bevel(prof([(p.x + sg * .0012, p.y) for p in q] + [(p.x - sg * .0070, p.y) for p in reversed(q)], -.0125, .0125, "steel", name="strap"), .0018, 1))
def ring(t, h, g=.0016, wd=.0295):
    f, k = along(t, 0), along(t, 1); c, d = (f + k) / 2, (f - k) / 2; u = Vector((-d.normalized().y, d.normalized().x)) * h; m = 20; mk = lambda q, e: [B(c.x + q.x + d.x * (1 + e / d.length) * math.copysign(abs(math.cos(a)) ** .72, math.cos(a)), c.y + q.y + d.y * (1 + e / d.length) * math.copysign(abs(math.cos(a)) ** .72, math.cos(a)), (wd + e) * math.copysign(abs(math.sin(a)) ** .6, math.sin(a))) for a in [2 * math.pi * i / m for i in range(m)]]
    return bevel(cut(prism("ring", mk(u * 0, g), mk(u, g), "steel"), prism("ringcut", mk(u * -1, -.0040), mk(u * 2, -.0040), "steel")), .0010, 1)
fgrip.add(ring(-.42, .0060, wd=.0262), ring(.03, .0060), ring(.50, .0050), ring(.93, .0060)); fgrip.add(coil(-.0200, .0200, 0, 0, .0062, .0013, 8)); fgrip.obs[-1].data.transform(Matrix.Translation(B(-.0080, -.0560, .0)) @ Matrix.Rotation(math.radians(-66), 4, 'Y'))

# ======== 枪托：铰链、缓冲管、托底垫属于骨架，贴腮和腹板是 shell_stock ========
K = stock.add; HX, HZ = -.0300, S(347, 0)[0]
K(bevel(prof(rnd(at(S, (240, 122), (300, 122), (330, 150), (330, 300), (240, 305)), .003), -.0290, .0260, "steel", name="hinge"), .0020), bevel(prof(rnd(at(S, (345, 185), (425, 150), (425, 372), (345, 372)), .003), -.0290, .0240, "steel"), .0020))
Y = lambda p: S(0, p)[1]; K(bevel(vlathe([(Y(437), .0165), (Y(392), .0175), (Y(388), .0140), (Y(380), .0140), (Y(376), .0195), (Y(258), .0195), (Y(254), .0150), (Y(230), .0150), (Y(226), .0200), (Y(184), .0200), (Y(180), .0135), (Y(152), .0125)], "steel", HZ, HX), .0010, 1))
fine(lambda: [K(bevel(prof([(HZ + .0195 * math.cos(a) - .002, Y(436)), (HZ + .0195 * math.cos(a) + .002, Y(436)), (HZ + .0195 * math.cos(a) + .002, Y(394)), (HZ + .0195 * math.cos(a) - .002, Y(394))], HX - .0182 * math.sin(a) - .001, HX - .0182 * math.sin(a) + .001, "steel"), .0005, 1)) for a in (.6, 1.2, 1.9, 2.5)])
K(bevel(pin(HZ - .004, Y(320), -.0540, -.0450, .0050, "steel", n=14), .0008, 1), L([(S(1230, 0)[0], .0190), (S(425, 0)[0], .0190)], y=.1840, n=24))
K(bevel(sect([(z, half([(.1385, .0230 + k), (.1480, .0390 + k), (.1700, .0430 + k), (.1950, .0390 + k), (.2150, .0270 + k), (.2240, .0130 + k)])) for z, k in ((S(405, 0)[0], 0), (S(420, 0)[0], .0045), (S(452, 0)[0], .0045))], "steel", "collar"), .0018))
ck = lambda k=0, d=0: half([(.1395 + d, .0420 - k), (.1450 + d, .0490 - k), (.1560, .0515 - k), (.1720, .0510 - k), (.1880, .0475 - k), (.2050, .0395 - k), (.2180, .0265 - k), (.2262 - k * .3, .0110)])
ZF, ZR = S(446, 0)[0], S(1288, 0)[0]
ch = sect([(ZF, ck(.0060)), (ZF - .0120, ck()), (ZR, ck())], "polymer", "cheek"); ch = cut(ch, lathe([(ZR - .02, .0215), (ZF + .02, .0215)], "dark", y=.1840, n=10 if LOD else 24)); sstock.add(bevel(ch, .0022, 1 if LOD else 2, 24))
web = at(S, (446, 300), (446, 380), (462, 478), (1000, 575), (1135, 795), (1165, 812), (1215, 812), (1290, 600), (1290, 300)); w = prof(web, -.0200, .0200, "polymer", name="web")
w = dig(w, [slot(0, 1, 0, .01)] and [rnd(at(S, (1150, 448), (1192, 448), (1192, 645), (1150, 650)), .005)], "dark"); sstock.add(bevel(w, .0020))
sstock.add(*strap(at(S, (450, 384), (462, 484), (1002, 580), (1138, 800), (1215, 812)), -.0078, .0265))
sstock.add(bevel(prof(rnd(at(S, (1235, 330), (1284, 300), (1284, 500), (1205, 790), (1178, 780), (1235, 600)), .004), -.0258, .0258, "polymer"), .0026))
for sx in (1, -1):      # 腹板上沿的滑轨、调节杆
    sstock.add(bevel(prof(rnd(at(S, (740, 350), (1210, 362), (1210, 392), (860, 385)), .003), *sorted((sx * .0190, sx * .0238)), "polymer"), .0012, 1), bevel(prof(rnd(at(S, (560, 384), (660, 384), (660, 500), (560, 482)), .004), *sorted((sx * .0190, sx * .0236)), "polymer"), .0012, 1))
    K(bevel(prof(rnd(at(S, (615, 350), (645, 322), (735, 322), (745, 345), (905, 395), (1060, 445), (1050, 470), (905, 452), (815, 440), (770, 462), (700, 460), (690, 408), (618, 392)), .003), *sorted((sx * .0215, sx * .0310)), "polymer", .02, name="lever"), .0018, 1)); screw(stock, *S(788, 416), sx * .0305, .0050)
    fine(lambda: [K(bevel(prof(at(S, (915 + i * 17, 424 + i * 4), (921 + i * 17, 424 + i * 4), (913 + i * 17, 448 + i * 3), (907 + i * 17, 448 + i * 3)), *sorted((sx * .0300, sx * .0322)), "polymer"), 0, 1)) for i in range(8)])
    fine(lambda: sstock.add(bevel(prof(rect(S(508, 0)[0], S(490, 0)[0], Y(315), Y(252), .002), *sorted((sx * .0490, sx * .0522)), "dark"), .0005, 1)))
pad = [(S(1282, y)[0] if 0 else S(x, y)[0], S(x, y)[1], w) for x, y, w in ((0, 0, 0),)]
def padsec(z, d): return [B(z + dz, y, x) for y, w_, dz in ((-.0110, .0215, 0), (.0400, .0290, 0), (.1000, .0400, 0), (.1450, .0500, 0), (.1800, .0480, 0), (.2050, .0400, 0), (.2255, .0220, 0)) for x in (w_ * .0 - w_,)] + [B(z, y, w_) for y, w_ in ((.2255, .0220), (.2050, .0400), (.1800, .0480), (.1450, .0500), (.1000, .0400), (.0400, .0290), (-.0110, .0215))]
def slant(vs, k): return [Vector((v.x + (max(0, .10 - v.z)) * k, v.y, v.z)) for v in vs]      # 下端往前收，和照片一致
K(bevel(prism("pad", slant(padsec(S(1286, 0)[0], 0), .28), slant(padsec(-.4745, 0), .24), "dark"), .0040, 1 if LOD else 3))
fine(lambda: [K(bevel(prism("wave", slant([B(-.4735, y + s, x * w_) for s, x in ((-.0045, -1), (.0045, -1), (.0045, 1), (-.0045, 1))], .24), slant([B(-.4785, y + s, x * w_ * .97) for s, x in ((-.0018, -1), (.0018, -1), (.0018, 1), (-.0018, 1))], .24), "dark"), 0, 1)) for i in range(19) for y, w_ in ((.0050 + i * .0115, min(.044, .019 + max(0, .0050 + i * .0115) * .20) - max(0, i - 16) * .009),)])

SHELL["shell_stock"] = {"往里可用": .0110, "段": [{"z": [ZR, ZF], "轮廓": [crown(ck())]}], "腹板": {"侧轮廓": [[round(z, 4), round(y, 4)] for z, y in web], "外面x": .0200}}
F_ = fstock.add; ckr = lambda z0, z1, e=.0012: bevel(cut(sect([(z, ck(-e)) for z in (z0, z1)], "steel", "hoop"), sect([(z, ck(.0045, .004)) for z in (z0 - .01, z1 + .01)], "steel")), .0012, 1)
F_(ckr(ZF - .0190, ZF - .0110), ckr(-.3150, -.3080), ckr(ZR, ZR + .0080), bevel(box(ZR, ZF - .012, .2215, .2275, -.0075, .0075, "steel"), .0014, 1)); [F_(bevel(box(ZR, ZF - .012, .1395, .1455, *sorted((sx * .0400, sx * .0500)), "steel"), .0014, 1)) for sx in (1, -1)]
fine(lambda: [F_(bevel(prof(rnd(at(S, (640, 280), (830, 280), (815, 440), (690, 440)), .004), -.0190, .0190, "steel", name="bracket"), .0016, 1), bevel(prof(at(S, (1195, 280), (1250, 280), (1215, 560), (1180, 560)), -.0160, .0160, "steel"), .0016, 1))]); F_(*strap(at(S, (446, 300), (446, 380), (462, 484), (1002, 580), (1138, 800), (1215, 812)), -.0070, .0225, "steel")); fine(lambda: [screw(fstock, z, .1425, .0500, .0028, "trim", True) for z in (-.1800, -.3110, -.4500)])
# 护木骨架：中腰轨、斜撑、前后箍、底梁，和 body 的上下导轨连成一个框
F_ = fguard.add; F_(bevel(box(ZA, ZB, .1030, .1090, -.0215, .0215, "steel"), .0016, 1))
for sx in (1, -1):
    F_(bevel(box(ZA, ZB, .1590, .1665, *sorted((sx * .0450, sx * .0572)), "steel"), .0018, 1), bevel(box(ZA, ZB, .1185, .1230, *sorted((sx * .0420, sx * .0545)), "steel"), .0014, 1))
    for z in (.4300, .5300, .6300): F_(bevel(prof([(z - .0045, .1200), (z + .0045, .1200), (z + .0245, .1620), (z + .0155, .1620)], *sorted((sx * .0470, sx * .0568)), "steel"), .0014, 1))
    fine(lambda: [screw(fguard, z, .1628, sx * .0568, .0034, "trim") for z in (.3450, .4000, .4500, .5500, .6500, .7120)])
for z0_, z1_, top in ((.6200, .6280, .3), (.5270, .5350, .2165)):
    c = cut(sect([(z, half([(y, w + .0012) for y, w in hg])) for z in (z0_, z1_)], "steel", "hoop"), sect([(z, half([(y, w - .0015) for y, w in hi])) for z in (z0_ - .01, z1_ + .01)], "steel")); F_(bevel(c if top > .25 else cut(c, box(.5, .56, top, .3, -.1, .1, "steel")), .0012, 1, 40))

# ======== 枪口装置、机械瞄具、侧导轨：装了配件会自动让开 ========
mz = lathe([(.7649, .0205), (.7670, .0225), (.7820, .0225), (.7840, .0200), (.7870, .0200), (.7890, .0245), (.7960, .0262), (.8380, .0262), (.8455, .0235)], "steel", y=AX, n=12 if LOD else 28, hollow=(.0110, .060)); mz = cut(mz, *[(lambda o, a=a: (o.data.transform(Matrix.Translation(B(0, AX, 0)) @ Matrix.Rotation(math.radians(a), 4, 'X') @ Matrix.Translation(-B(0, AX, 0))), o)[1])(prof(rnd([(.8020, AX - .0042), (.8600, AX - .0042), (.8600, AX + .0042), (.8020, AX + .0042)], .0035), 0, .05, "steel")) for a in (() if LOD else (30, 90, 150, 210, 270, 330))]); muzz.add(bevel(mz, .0010, 1, 35, lambda x, y, z: x * x + (y - AX) ** 2 < .0150 ** 2 and z < .84))
fine(lambda: [muzz.add(bevel(prof([(.7690, AX - .0030), (.7800, AX - .0030), (.7800, AX + .0030), (.7690, AX + .0030)], s * .0215, s * .0235, "steel"), .0006, 1)) for s in (1, -1)])
Q = sights.add
for z, zz, top in ((.6840, .6680, .3180), (.0440, .0270, .3350)):
    Q(bevel(sect([(q, half([(.2460, .0315), (.2520, .0360), (.2590, .0360), (.2700, .0250), (.2740, .0230)])) for q in (z - .0300, z + .0290)], "polymer", "sbase"), .0018)); Q(bevel(pin(z - .012, .2560, .0350, .0410, .0062, "steel", n=6 if LOD else 16), .001, 1)); fine(lambda: Q(bevel(pin(z - .012, .2560, -.0400, -.0350, .0052, "steel", n=6), .0008, 1)))
    Q(bevel(pin(zz, .2755, -.0260, .0260, .0058, "steel", n=8 if LOD else 16), .0008, 1))
for sx in (1, -1): Q(bevel(prof(rnd([(.6600, .2700), (.6760, .2700), (.6740, .2980), (.6700, .3120), (.6640, .3180), (.6590, .3160), (.6600, .2980)], .002), *sorted((sx * .0135, sx * .0190)), "steel"), .0014, 1)); Q(bevel(prof(rnd([(.0160, .2700), (.0380, .2700), (.0360, .3050), (.0310, .3190), (.0220, .3190), (.0170, .3050)], .003), *sorted((sx * .0170, sx * .0225)), "steel"), .0014, 1)); Q(bevel(pin(.0270, .2930, sx * .0220, sx * .0330, .0085, "steel", n=8 if LOD else 18), .0012, 1))
Q(bevel(box(.6620, .6740, .2740, .2830, -.0150, .0150, "steel"), .0012, 1), bevel(vlathe([(.2820, .0032), (.3050, .0024), (.3060, .0018)], "steel", .6680, 0, 10), .0003, 1)); Q(bevel(box(.0190, .0350, .2740, .2880, -.0180, .0180, "steel"), .0014, 1))
ap = lathe([(-.0035, .0115), (.0035, .0115)], "steel", y=0, n=10 if LOD else 24); ap = cut(ap, lathe([(-.02, .0040), (.02, .0040)], "dark", y=0, n=8 if LOD else 16)); ap.data.transform(Matrix.Translation(B(.0270, .3060, 0))); Q(bevel(ap, .0010, 1), bevel(box(.0238, .0302, .2860, .2960, -.0055, .0055, "steel"), .0010, 1))
tec.add(*[bevel(o, .0008, 1) for o in move(rail(.4330, .6400, "steel", n=11, w=.0245, h=.0250), y=.1500, x=.0545, roll=90)], *[bevel(box(z - .010, z + .010, .1385, .1615, .0480, .0600, "steel"), .0012, 1) for z in (.460, .612)])

PARTS = [body, bolt, charge, mag, trig, core, sear, recoil, hammer, rounds, follow, mspring, sguard, srecv, slower, sgrip, smag, stock, sstock, fguard, fmag, fgrip, fstock, muzz, sights, tec]
if os.environ.get("TRI"): [print("PARTTOP", p.name, sorted([(sum(len(f.vertices) - 2 for f in o.data.polygons), o.name) for o in p.obs], reverse=True)[:7], len(p.obs)) for p in PARTS]
SHEET = {"说明": "M7，对应游戏里的 MCX Spear。单位米，坐标以游戏里握把处的枪根节点为原点：x 朝右，y 朝上，z 朝枪口。", "型号": 788,
    "挂点": {"枪口": [0, .1628, .763], "抛壳口": [.029, .099, .147], "握把": [0, 0, 0], "弹匣井": [0, .02, .2216], "瞄具轨": [0, .2526, .17], "下导轨": [0, .0889, .5219], "侧导轨": [.0705, .1487, .532], "枪托": [0, .1515, -.0884]},
    "枪机行程": .08, "拉机柄行程": .11, "拉机柄随枪机": False, "主体": "WPN_MCXSpear",
    "部件": {"WPN_MCXSpear": ["body", "bolt", "charge", "mag", "trigger", "core", "sear", "recoil", "hammer", "rounds", "follower", "magspring", "shell_guard", "shell_recv", "shell_lower", "shell_grip", "shell_mag", "frame_guard", "frame_mag", "frame_grip"],
        "HideIf_Stock": ["stock", "shell_stock", "frame_stock"], "HideIf_Muzzle": ["muzzle"], "HideIf_Scope": ["sights"], "ShowIf_Tec": ["ShowIf_Tec"]},
    "动作": {"recoil": "沿 z 压缩，后端 z=-0.02 不动", "hammer": "绕转轴朝后倒 30 度", "follower 和 magspring": "跟弹匣走；打空时托弹板可上移，弹簧以底端 y=-0.128 拉长"}}
import gunout; gunout.run(PARTS, "m7", OUT, MODE, LOD, SHELL, SHEET)
