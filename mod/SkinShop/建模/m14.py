"""M14（型号 787）。从零建模：外形照公有领域的博物馆照片描点，尺寸和挂点对齐游戏原枪。
blender -b -P m14.py -- 输出目录 [preview|save|bake] [lod]
分件：body 骨架；core 枪管、导气、击发组；charge 是右侧外露的枪机连杆，跟着枪机走；shell_* 是以后能换成透明壳的木托、护木、弹匣外壳。"""
import sys, os; sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from gunkit import *
import gunkit, kit; AX = .1511
SHELL = {}; R = lambda x, y: (.035 + (x - 60) * .0002397, .126 + (380 - y) * .00033)          # 照片机匣段换到游戏尺寸
L = lambda rs, zone="steel", y=AX, x=0, n=26, w=.0008, seg=1, **k: gunkit.L(rs, zone, y, x, n, w, seg, **k)
body, core, bolt, charge, trig = Part("body"), Part("core"), Part("bolt"), Part("charge"), Part("trigger", (.090, .030, 0)); MP = (.270, .024, 0); mag, smag, fmag, follow, mspring = (Part(n, MP) for n in ("mag", "shell_mag", "frame_mag", "follower", "magspring"))
recoil, hammer, sstock, shand, fstock, muzz, scope, tec = Part("recoil", (.3600, .1010, 0)), Part("hammer", (.105, .070, 0)), Part("shell_stock"), Part("shell_hand"), Part("frame_stock"), Part("muzzle"), Part("ShowIf_Scope"), Part("ShowIf_Tec"); A = body.add; rounds, sear = Part("rounds", MP), Part("sear")

def spin(P, o, y, k): o.data.transform(Matrix.Translation(B(0, y, 0)) @ Matrix.Rotation(6.2832 * k, 4, "X")); P.add(o)      # 绕轴转到位，滚花用
# ======== 木托（shell_stock）：一整根木头沿枪身放样，前直后弯 ========
TOP = [(-.3365, .0840), (-.2700, .0885), (-.1900, .0935), (-.1200, .0965), (-.0850, .0935), (-.0560, .0880), (-.0300, .0905), (-.0050, .1040), (.0200, .1200), (.0400, .1262), (.0600, .1265), (.3440, .1265), (.3560, .1345), (.7580, .1345)]
BOT = [(-.3365, -.1190), (-.2850, -.1215), (-.2200, -.0890), (-.1600, -.0590), (-.1300, -.0500), (-.1050, -.0520), (-.0800, -.0570), (-.0560, -.0585), (-.0360, -.0535), (-.0220, -.0360), (-.0080, -.0130), (.0100, .0050), (.0320, .0170), (.0600, .0225), (.2100, .0235), (.2700, .0270), (.3300, .0340), (.4000, .0420), (.5000, .0505), (.6200, .0595), (.7580, .0705)]
WID = [(-.3365, .0325), (-.2500, .0345), (-.1500, .0350), (-.0900, .0340), (-.0400, .0310), (-.0050, .0315), (.0400, .0355), (.0900, .0380), (.7580, .0378)]
def curve(T, z):
    """单调三次插值，转折圆滑又不过冲。"""
    i = max(0, min(len(T) - 2, next((k for k in range(len(T) - 1) if z <= T[k + 1][0]), len(T) - 2))); s = lambda k: (T[k + 1][1] - T[k][1]) / (T[k + 1][0] - T[k][0]); d = lambda k: s(0) if k == 0 else s(len(T) - 2) if k == len(T) - 1 else 0 if s(k - 1) * s(k) <= 0 else 2 * s(k - 1) * s(k) / (s(k - 1) + s(k))
    h = T[i + 1][0] - T[i][0]; t = max(0, min(1, (z - T[i][0]) / h)); return T[i][1] * (2 * t ** 3 - 3 * t * t + 1) + h * d(i) * (t ** 3 - 2 * t * t + t) + T[i + 1][1] * (-2 * t ** 3 + 3 * t * t) + h * d(i + 1) * (t ** 3 - t * t)
SN = 16 if LOD else 24
def section(z, e=0, n=SN):
    """某一截的外轮廓 [(x, y)…]：前段上沿是平的，后段两头都圆。e 往外放。"""
    t, b, w = curve(TOP, z) + e, curve(BOT, z) - e, curve(WID, z) + e; flat = max(0, min(1, (z - .010) / .035)); c, h = (t + b) / 2, (t - b) / 2; out = []
    for i in range(n):
        a = 2 * math.pi * (i + .5) / n; ca, sa = math.cos(a), math.sin(a); p = .62 if sa < 0 else .62 - .50 * flat; q = .72 if sa < 0 else .72 - .60 * flat
        out.append((w * math.copysign(abs(ca) ** p, ca), c + h * math.copysign(abs(sa) ** q, sa)))
    return out
def shear(z, y): return z + max(0, min(1, (-.18 - z) / .13)) * (.084 - y) * .0965          # 托底是斜的
def loop(z, e=0): return [B(shear(z, y), y, x) for x, y in section(z, e)]
def loft(rs, zone, name): n = len(rs[0]); return mesh(name, [v for r in rs for v in r], [list(range(n)), [i + n * (len(rs) - 1) for i in range(n)]] + [[k * n + i, k * n + (i + 1) % n, (k + 1) * n + (i + 1) % n, (k + 1) * n + i] for k in range(len(rs) - 1) for i in range(n)], zone)
ZS = [-.3285, -.300, -.265, -.230, -.195, -.165, -.140, -.118, -.098, -.080, -.064, -.050, -.038, -.028, -.018, -.008, .002, .014, .028, .042, .060, .100, .160, .210, .245, .285, .330, .3445, .3555, .420, .500, .600, .7555]
if LOD: ZS = ZS[::2] + [.7555] if ZS[::2][-1] != .7555 else ZS[::2]
wood = loft([loop(z) for z in ZS], "polymer", "stock"); wood = cut(wood, box(.0480, .3570, .1130, .16, -.0325, .0325, "polymer"), box(.2130, .3225, .0, .12, -.0255, .0255, "dark"))
for sx in (1, -1): wood = cut(wood, pin(.1600, .0775, sx * .0362, sx * .06, .0112, "polymer", n=10 if LOD else 20))
WIN = "钻窗" in ARGS
if WIN: import m14w; wood = m14w.open_(wood, section)       # 木托开窗，窗里的金属边、碎片和玻璃在 m14w.py
sstock.add(bevel(wood, .0016, 1, 44))
if WIN: sstock.add(*m14w.fill(section))
stn = lambda z: {"中心": [round(shear(z, (curve(TOP, z) + curve(BOT, z)) / 2), 4), 0], "朝向": [1, 0], "截面": [[round(x, 4), round(y, 4)] for x, y in section(z, .0008)]}
SHELL["shell_stock"] = {"往里可用": .0110, "站点": [stn(z) for z in ZS[1:-1]], "说明": "截面第二个数就是 y；托底往前斜，z 要加 (0.084-y)*0.0965 乘后段权重（z 从 -0.18 到 -0.31 由 0 到 1）"}
# 托底钢板：带翻盖和螺丝
bp = lambda z, e: [B(shear(-.33, y) + (z + .33), y, x) for x, y in section(-.33, e)]; A(bevel(loft([bp(-.3275, .0006), bp(-.3340, .0010), bp(-.3365, -.0025)], "steel", "butt"), .0012, 1, 30))
fine(lambda: [A(bevel(prof(rnd([(shear(-.33, y0) - .0078, y0), (shear(-.33, y1) - .0078, y1), (shear(-.33, y1) - .0050, y1), (shear(-.33, y0) - .0050, y0)], .0006), -.0170, .0170, "steel"), .0007, 1)) for y0, y1 in ((-.070, .010), (.0145, .062))])
# 背带环
for z, y in ((.655, .0640), (-.222, -.0880)): A(bevel(box(z - .012, z + .012, y - .0045, y + .0030, -.0110, .0110, "steel"), .0014, 1)); fine(lambda: A(wire([B(z - .0115 * math.sin(6.2832 * i / 14) * .75 - .002, y - .0150 + .0115 * math.cos(6.2832 * i / 14), .0135 * math.sin(6.2832 * i / 14)) for i in range(15)], .0021, "steel", 6)))
# 托里的定位销座：两侧各一个圆片，带两个小孔
for sx in (1, -1): d = pin(.1600, .0775, sx * .030, sx * .0368, .0106, "trim", n=10 if LOD else 20); A(bevel(d if LOD else cut(d, *[pin(.1600 + k * .0050, .0775 + k * .0050, sx * .0350, sx * .05, .0016, "trim", n=8) for k in (1, -1)]), .0006, 1))

# ======== 上护木（shell_hand）：拱形，顶上六对散热槽 ========
hs = lambda w, y1, n=18: arch(w, .1352, y1, 8 if LOD else n, top=1.0, shoulder=.30)
hand = sect([(.3745, hs(.0368, .1845)), (.3800, hs(.0378, .1862)), (.5600, hs(.0378, .1868)), (.7540, hs(.0372, .1866)), (.7560, hs(.0366, .1856))], "polymer", "hand"); hand = cut(hand, sect([(z, arch(.0290, .12, .1770, 10, shoulder=.3)) for z in (.36, .77)], "polymer"))
if not LOD: hand = dig(hand, [slot(.4060 + i * .0560, .4480 + i * .0560, .1762, .0062) for i in range(6)], "polymer")
hand = cut(hand, prof(rnd([(.36, .1270), (.5640, .1270), (.5720, .1340), (.5720, .1520), (.5640, .1590), (.36, .1590)], .004), .0270, .08, "dark")); shand.add(bevel(hand, .0012, 1, 38, lambda x, y, z: x * x + (y - .150) ** 2 < .0275 ** 2))
SHELL["shell_hand"] = {"往里可用": .0110, "段": [{"z": [.3750, .7560], "轮廓": [[[round(x, 4), round(y, 4)] for x, y in arch(.0380, .1352, .1868, 18, shoulder=.30)]]}], "说明": "右侧 z 0.36 到 0.572、y 0.127 到 0.159 有连杆槽，要留空"}
A(bevel(cut(sect([(z, hs(.0386, .1874)) for z in (.3570, .3735)], "steel", "band"), sect([(z, arch(.0300, .12, .1780, 10, shoulder=.3)) for z in (.35, .38)], "steel"), prof([(.35, .127), (.38, .127), (.38, .159), (.35, .159)], .027, .08, "steel")), .0009, 1))
# 前箍：下半包木托，上半包护木
A(bevel(loft([[B(z, y, x) for x, y in section(.757, e)] for z, e in ((.7540, .0012), (.7600, .0022), (.7750, .0022))], "steel", "ferrule"), .0014, 1, 30), bevel(sect([(z, hs(w, y1)) for z, w, y1 in ((.7540, .0384, .1878), (.7600, .0392, .1886), (.7750, .0386, .1880))], "steel", "ferrule2"), .0014, 1, 30))

# ======== 机匣 ========
rc = prof([R(62, 392), R(64, 335), R(84, 283), R(240, 262), R(312, 250), R(470, 290), R(700, 290), R(985, 262), R(1120, 216), R(1365, 200), R(1365, 392)], -.0315, .0315, "steel", name="receiver")
rc = inter(rc, sect([(z, half([(.1100, .0315), (.1450, .0315), (.1560, .0290), (.1680, .0235), (.1790, .0160), (.1860, .0080)])) for z in (.02, .37)], "steel"))
rc = cut(rc, box(.0480, .1720, .1290, .1580, -.0172, .0172, "dark"), box(.1700, .3400, .1290, .1900, -.0172, .0172, "dark"), lathe([(.33, .0166), (.37, .0166)], "dark", y=AX, n=10 if LOD else 24)); A(bevel(rc, .0014, 1, 30, lambda x, y, z: abs(x) < .0174 and y < .152))
A(bevel(sect([(z, half([(.1500, .0225), (.1590, .0205), (.1650, .0130)])) for z in (.0510, .1690)], "steel", "bridge"), .0012, 1), bevel(sect([(z, half([(.1560, .0240), (.1700, .0215), (.1790, .0150), (.1835, .0070)])) for z in (.3180, .3560)], "steel", "ring"), .0014, 1))
A(bevel(prof(rnd(at(R, (98, 398), (98, 332), (240, 328), (290, 345), (1005, 356), (1090, 362), (1200, 372), (1320, 372), (1320, 320), (1385, 320), (1385, 408), (1180, 408), (1085, 390), (300, 386), (200, 398)), .0014), .0300, .0372, "steel", name="siderail"), .0009, 1))           # 右侧连杆走的导轨
A(bevel(prof(rnd(at(R, (100, 395), (100, 345), (1360, 345), (1360, 395)), .001), -.0352, -.0300, "steel"), .0009, 1)); fine(lambda: [screw(body, z, .1330, -.0345, .0032) for z in (.060, .3400)])
# 左侧：镜座凹槽和空仓挂机
A(bevel(prof(rnd([(.3080, .1420), (.2720, .1420), (.2760, .1680), (.3040, .1680)], .0015), -.0325, -.0240, "steel"), .0010, 1), bevel(prof(rnd([(.2230, .1230), (.1800, .1230), (.1800, .1400), (.1880, .1440), (.2150, .1440), (.2230, .1400)], .0025), -.0385, -.0300, "steel"), .0013, 1), bevel(lathe([(.1780, .0052), (.2250, .0052)], "trim", y=.1400, x=-.0362, n=8 if LOD else 14), .0007, 1)); fine(lambda: A(bevel(pin(.2900, .1500, -.0332, -.0300, .0036, "dark", n=12), .0004, 1)))
# 右后：快慢机轴
z, y = R(245, 425); A(bevel(pin(z, y, .0300, .0455, .0112, "steel", n=8 if LOD else 18), .0014, 1), bevel(prof(rnd([(z - .0055, y - .0320), (z + .0055, y - .0320), (z + .0065, y + .004), (z - .0065, y + .004)], .003), .0400, .0470, "steel"), .0014, 1), bevel(prof([(z - .0048, y - .0320), (z + .0048, y - .0320), (z + .0048, y - .0250), (z - .0048, y - .0250)], .0460, .0545, "steel", .1), .0012, 1)); fine(lambda: A(bevel(pin(z, y, .0440, .0475, .0040, "trim", n=12, dome=.2), .0004, 1)))
# 桥夹座：中间一道燕尾槽
c = prof(rnd(at(R, (608, 236), (608, 150), (740, 150), (760, 168), (760, 236)), .0014), -.0155, .0155, "steel", name="clip"); A(bevel(cut(c, box(.15, .22, .1905, .21, -.0062, .0062, "steel"), prof(at(R, (625, 160), (655, 195), (640, 235), (690, 235), (690, 215)), .0110, .03, "steel")), .0010, 1))
A(bevel(prof(rnd(at(R, (450, 250), (600, 190), (600, 262), (450, 290)), .001), -.0110, .0110, "steel"), .0010, 1))
# 照门：两片护耳、觇孔片、左右转轮
ear = rnd(at(R, (310, 262), (312, 150), (330, 108), (365, 94), (405, 102), (432, 135), (462, 172), (600, 200), (600, 240), (470, 262)), .0030)
for sx in (1, -1): A(bevel(prof(ear, *sorted((sx * .0125, sx * .0190)), "steel"), .0013, 1))
zk, yk = R(381, 190)
for sx, rr in ((1, .0158), (-1, .0150)):
    A(bevel(pin(zk, yk, sx * .0185, sx * .0290, .0090, "steel", n=8 if LOD else 16), .0008, 1), bevel(pin(zk, yk, sx * .0285, sx * .0405, rr, "steel", n=12 if LOD else 26), .0011, 1)); fine(lambda: [A(bevel(prof([(zk + (rr - .0006) * math.cos(a) - .0007, yk + (rr - .0006) * math.sin(a) - .0007), (zk + (rr - .0006) * math.cos(a) + .0007, yk + (rr - .0006) * math.sin(a) - .0007), (zk + (rr + .0007) * math.cos(a), yk + (rr + .0007) * math.sin(a))], *sorted((sx * .0310, sx * .0385)), "steel"), 0, 1)) for a in [6.2832 * i / 18 for i in range(18)]]); screw(body, zk, yk, sx * .0400, .0062)
ap = prof(rnd([(zk - .0032, .1700), (zk + .0032, .1700), (zk + .0032, .2130), (zk - .0032, .2130)], .001), -.0088, .0088, "steel", name="aperture"); hole = lathe([(zk - .02, .0028), (zk + .02, .0028)], "dark", y=.2050, n=8 if LOD else 16); A(bevel(cut(ap, hole), .0010, 1), bevel(prof(rnd(at(R, (330, 275), (345, 215), (560, 225), (600, 270)), .001), -.0118, .0118, "steel"), .0009, 1))

# ======== 枪机 ========
bolt.add(L([(.1650, .0110), (.1680, .0135), (.2720, .0140), (.2760, .0150), (.2900, .0150)], y=AX + .0010, n=22), bevel(box(.2560, .2820, AX - .0040, AX + .0130, .0080, .0255, "steel"), .0022, 1), bevel(lathe([(.2580, .0062), (.2800, .0062)], "trim", y=AX + .0030, x=.0265, n=8 if LOD else 16), .0008, 1), bevel(box(.1780, .2700, AX + .0110, AX + .0165, -.0045, .0045, "trim"), .0009, 1), bevel(box(.2620, .2880, AX - .0060, AX + .0080, -.0168, -.0100, "steel"), .0012, 1))

# ======== 枪机连杆（charge）：拉机柄、外露的长杆、拐到枪管下面的弹簧管 ========
rod = prof(rnd(at(R, (1005, 268), (1052, 280), (1130, 280), (1185, 250), (1215, 205), (1250, 193), (1352, 195), (1366, 262), (1400, 288), (2140, 292), (2235, 322), (2244, 368), (2140, 360), (1395, 356), (1372, 318), (1320, 316), (1312, 354), (1048, 354), (1040, 374), (1018, 374), (1003, 330)), .0016), .0335, .0425, "steel", name="oprod"); charge.add(bevel(rod, .0016, 1))
charge.add(bevel(prof(rnd(at(R, (1003, 262), (1040, 272), (1048, 354), (1040, 376), (1016, 376), (1000, 330)), .0018), .0400, .0585, "steel", .12, name="hook"), .0022, 1), bevel(prof(at(R, (1180, 262), (1330, 262), (1330, 200), (1250, 200)), .0230, .0360, "steel"), .0014, 1))
zr = R(2200, 0)[0]; charge.add(bevel(prism("jog", [B(zr - .030, y, x) for y, x in ((.1300, .0400), (.1520, .0400), (.1520, .0330), (.1300, .0330))], [B(zr + .026, y, x) for y, x in ((.0910, .0085), (.1110, .0085), (.1110, -.0085), (.0910, -.0085))], "steel"), .0018, 1), L([(zr + .020, .0100), (zr + .030, .0112), (.7450, .0112), (.7480, .0095), (.7700, .0095)], y=.1000, n=18))
if not LOD: recoil.add(coil(.3650, .5700, .1010, 0, .0072, .0014, 22, a=8), lathe([(.3600, .0042), (.5700, .0042)], "steel", y=.1010, n=8))
core.add(bevel(box(.3480, .3640, .0920, .1180, -.0120, .0120, "steel"), .0016, 1))

# ======== 枪管、导气组 ========
C = core.add
C(L([(.2920, .0205), (.3560, .0205), (.3600, .0190), (.4600, .0180), (.7760, .0165), (.9150, .0162), (.9700, .0160), (.9720, .0105), (1.0095, .0105)], w=.0008)); A(L([(.7750, .0215), (.7950, .0222), (.7980, .0190), (.8000, .0190)], w=.0009), L([(.8200, .0205), (.8230, .0232), (.8470, .0232), (.8490, .0222), (.8510, .0232), (.8780, .0232), (.8810, .0205)], w=.0009))
A(L([(.7740, .0185), (.7760, .0200), (.8700, .0200), (.8730, .0180)], y=.0985, n=24), L([(.8700, .0120), (.8900, .0130), (.8920, .0110), (.9020, .0100)], y=.0985, n=18), bevel(prof(rnd([(.8230, .0950), (.8780, .0950), (.8780, .1450), (.8230, .1450)], .002), -.0125, .0125, "steel", name="web"), .0022, 1), bevel(prof(rnd([(.7750, .0950), (.7940, .0950), (.7980, .1050), (.7980, .1500), (.7750, .1500)], .002), -.0140, .0140, "steel", name="lock"), .0022, 1))
fine(lambda: [spin(body, bevel(prof([(.8765, -.0009), (.8890, -.0009), (.8890, .0009), (.8765, .0009)], .0118, .0137, "steel"), 0, 1), .0985, i / 16) for i in range(16)]); fine(lambda: (A(bevel(box(.9010, .9045, .0965, .1005, -.0095, .0095, "steel"), .0006, 1)), screw(body, .7865, .1210, .0140, .0062, two=True)))

# ======== 击发组：扳机座、击锤、簧、扳机护圈 ========
sear.add(bevel(prof(rnd([(.0720, .0260), (.1960, .0260), (.1960, .0480), (.1500, .0560), (.1300, .1060), (.1120, .1100), (.0900, .0800), (.0720, .0620)], .003), -.0135, -.0095, "steel", name="housing"), .0011, 1), bevel(prof(rnd([(.0720, .0260), (.1960, .0260), (.1960, .0480), (.1500, .0560), (.1300, .1060), (.1120, .1100), (.0900, .0800), (.0720, .0620)], .003), .0095, .0135, "steel"), .0011, 1))
hammer.add(bevel(prof(rnd([(.0985, .0640), (.1120, .0630), (.1180, .0780), (.1210, .0980), (.1190, .1160), (.1060, .1190), (.1040, .1100), (.1090, .0980), (.1060, .0820)], .0022), -.0075, .0075, "steel", name="hammer"), .0012, 1)); sear.add(*[bevel(pin(z, y, -.0165, .0165, r, "trim", n=8 if LOD else 14), .0005, 1) for z, y, r in ((.105, .070, .0044), (.0900, .0420, .0036), (.1720, .0380, .0036))])
if not LOD: sear.add(coil(.1180, .1800, .0520, 0, .0062, .0014, 9), bevel(prof(rnd([(.0820, .0560), (.1000, .0500), (.1080, .0580), (.1050, .0640), (.0900, .0660)], .002), -.0060, .0060, "trim", name="sear"), .0010, 1)); sear.add(lathe([(.1100, .0034), (.1860, .0034)], "steel", y=.0520, n=8))
A(bevel(box(.0560, .2140, .0140, .0270, -.0150, .0150, "steel"), .0016, 1)); gr = [(.1020 + .0400 * math.cos(math.radians(a)), .0050 + .0350 * math.sin(math.radians(a))) for a in range(180, 361, 20 if LOD else 12)]
gc = (.1020, .0050); rib = [((.0620, .0220), (-1, 0))] + [((z, y), (z - gc[0], y - gc[1])) for z, y in gr] + [((.1420, .0220), (1, 0))]; A(bevel(loft([[B(z + n.x * o, y + n.y * o, x) for o, x in ((0, -.0078), (0, .0078), (.0044, .0078), (.0044, -.0078))] for (z, y), d in rib for n in (Vector(d).normalized(),)], "steel", "guardring"), .0011, 1, 50)); t_ = prof(rnd([(.1400, .0200), (.1400, -.0060), (.1560, -.0060), (.1600, .0020), (.1600, .0200)], .003), -.0060, .0060, "steel", name="tab"); A(bevel(cut(t_, pin(.1505, .0040, -.05, .05, .0048, "steel", n=8 if LOD else 16)), .0012, 1))
az = [(.0930, .0300), (.0900, .0220), (.0872, .0130), (.0862, .0040), (.0872, -.0040), (.0910, -.0110)]; trig.add(bevel(prof([(z + .0062 - i * .0006, y) for i, (z, y) in enumerate(az)] + [(z - .0024 + i * .0002, y) for i, (z, y) in reversed(list(enumerate(az)))], -.0050, .0050, "steel"), .0014, 1))
A(bevel(prof(rnd([(.1740, .0280), (.2120, .0290), (.2120, .0180), (.2060, .0120), (.1800, .0120), (.1740, .0180)], .002), -.0190, .0190, "steel", name="catch"), .0014, 1), bevel(prof(rnd([(.1970, .0150), (.2070, .0150), (.2030, -.0070), (.1950, -.0120), (.1920, -.0090)], .002), -.0070, .0070, "steel"), .0014, 1))

# ======== 弹匣：20 发，钢壳有两道压筋。往下微微前倾，和原枪一致 ========
U = Vector((.0190, -.1255)).normalized(); V = Vector((-U.y, U.x)); m_ = lambda u, v: (MP[0] + U.x * u + V.x * v, MP[1] + U.y * u + V.y * v); MD, MW, ML = .0505, .0238, .1270
sq = lambda u0, u1, v0, v1: [m_(u0, v0), m_(u0, v1), m_(u1, v1), m_(u1, v0)]
ms = prof(sq(-.0300, ML - .001, -MD, MD), -MW, MW, "trim", name="magshell"); smag.add(bevel(cut(ms, prof(sq(-.05, ML - .003, -MD + .002, MD - .002), -MW + .002, MW - .002, "trim")), .0045, 1 if LOD else 3))
for sx in (1, -1):
    for v0, v1 in ((.0060, .0105), (.0390, .0425)): smag.add(bevel(prof(rnd(sq(-.02, ML - .012, v0, v1), .0015), *sorted((sx * (MW - .001), sx * (MW + .0016))), "trim", name="rib"), .0010, 1))
    smag.add(bevel(prof(rnd(sq(-.02, ML - .012, -.0440, -.0020), .003), *sorted((sx * (MW - .001), sx * (MW + .0007))), "trim", name="panel"), .0006, 1))
mag.add(bevel(prof(rnd(sq(ML - .0030, ML + .0030, -MD - .0018, MD + .0018), .0015), -MW - .0012, MW + .0012, "steel", name="floor"), .0014, 1)); fine(lambda: mag.add(bevel(prof(sq(ML + .0010, ML + .0042, -.030, .030), -.010, .010, "steel"), .0008, 1)))
k = 6 if LOD else 12
for i in range(2 if LOD else 9):
    u = .0030 + i * .0086; x = .0066 if i % 2 else -.0066; r = lathe([(-.0460, .0048), (-.0435, .0058), (-.0425, .0048), (-.0410, .0048), (-.0398, .0060), (.0080, .0057), (.0150, .0040), (.0215, .0039), (.0340, .0028), (.0440, .0008)], "brass", y=0, n=k)
    for p in r.data.polygons:
        p.use_smooth = True
        if min(r.data.vertices[v].co.x for v in p.vertices) > .0210: p.material_index = kit.ZONES.index("trim")
    a_ = math.atan2(V.y, V.x); q = m_(u, 0); r.data.transform(Matrix.Translation(B(q[0], q[1], x)) @ Matrix.Rotation(-a_, 4, 'Y')); rounds.add(r)
follow.add(bevel(prof(rnd(sq(.0790, .0850, -.0470, .0460), .002), -.0125, .0125, "steel"), .0014, 1), bevel(prof(rnd(sq(.0745, .0800, -.0420, .0250), .002), -.0122, .0010, "steel"), .0016, 1), bevel(prof(sq(.0840, .0980, -.0460, -.0400), -.0100, .0100, "steel"), .0010, 1))
if not LOD: lp = rnd([(-.0400, -.0105), (.0400, -.0105), (.0400, .0105), (-.0400, .0105)], .008, 2); TN = 6; mspring.add(wire([B(*m_(.0870 + .0370 * i / (TN * len(lp)), v), x) for i in range(TN * len(lp) + 1) for v, x in (lp[i % len(lp)],)], .0013, "trim", 5))
SHELL["shell_mag"] = {"往里可用": .0110, "站点": [{"中心": [round(q, 4) for q in m_(u, 0)], "朝向": [round(U.x, 4), round(U.y, 4)], "截面": [[round(x, 4), round(v, 4)] for x, v in crown([(-MW, -MD + .006), (-MW + .006, -MD), (MW - .006, -MD), (MW, -MD + .006), (MW, MD - .006), (MW - .006, MD), (-MW + .006, MD), (-MW, MD - .006)])]} for u in (.0, .045, .09, ML - .004)]}
for v in (-MD + .0045, MD - .0045):
    for x in (-MW + .0042, MW - .0042): fmag.add(bevel(prof(sq(-.0100, ML - .002, v - .0052, v + .0052), x - .0050, x + .0050, "steel"), .0015, 1))
def mband(u, t): o = prof(sq(u, u + t, -MD - .0008, MD + .0008), -MW - .0010, MW + .0010, "steel", name="band"); return bevel(cut(o, prof(sq(-.1, .3, -MD + .008, MD - .008), -MW + .0035, MW - .0035, "steel")), .0010, 1)
fmag.add(mband(.0060, .0055), mband(.0640, .0050), mband(ML - .0120, .0060)); fine(lambda: [screw(fmag, *m_(u, v), MW + .0008, .0028, "trim", True) for u in (.0665, ML - .0090) for v in (-MD + .0050, MD - .0050)])

# ======== 木托的金属骨架和托里的附件管，换透明壳后才看得到 ========
F_ = fstock.add
def hoop(z, t, e=.0012): return bevel(cut(loft([loop(z, e), loop(z + t, e)], "steel", "hoop"), loft([loop(z - .003, -.0045), loop(z + t + .003, -.0045)], "steel", "hc")), .0010, 1, 40)
F_(*[hoop(z, .0070) for z in (-.3240, -.2300, -.1250, -.0480, .0200, .3560, .4600, .5650, .6700)])
def runner(zs, pick, w, d):         # 沿外轮廓走的长条：pick 从某一截里取一点和朝外方向
    P = [pick(z) for z in zs]; rs = []
    for (z, y, x, n) in P: n = Vector(n).normalized(); s_ = Vector((-n.y, n.x)); c0 = Vector((x, y)) + n * .0012; pts = [c0 + s_ * w, c0 - s_ * w, c0 - s_ * w - n * d, c0 + s_ * w - n * d]; rs.append([B(shear(z, q.y), q.y, q.x) for q in pts])
    return bevel(loft(rs, "steel", "runner"), .0012, 1, 40)
zz = [z for z in ZS if -.33 < z < .76]; F_(runner(zz, lambda z: (z, curve(BOT, z), 0, (0, -1)), .0085, .0055), runner([z for z in zz if z < .045], lambda z: (z, curve(TOP, z), 0, (0, 1)), .0075, .0050)); [F_(runner(zz, lambda z, sx=sx: (z, (curve(TOP, z) + curve(BOT, z)) / 2 + .008 * min(1, max(0, z / .1)), sx * curve(WID, z), (sx, 0)), .0042, .0045)) for sx in (1, -1)]
F_(bevel(sect([(z, half([(.1290, .0380), (.1350, .0386)])) for z in (.3560, .7540)], "steel", "deck"), .0010, 1)); fine(lambda: [screw(fstock, z, (curve(TOP, z) + curve(BOT, z)) / 2 + .008 * min(1, max(0, z / .1)), curve(WID, z) + .0010, .0030, "trim", True) for z in (-.2700, -.1700, -.0850, .0700, .4100, .5100, .6200, .7200)])
fine(lambda: F_(L([(-.3200, .0120), (-.3160, .0135), (-.1700, .0135), (-.1660, .0110)], y=.0350, n=18), L([(-.3200, .0062), (-.1450, .0062)], "trim", y=.0040, n=12), L([(-.3200, .0062), (-.1450, .0062)], "trim", y=.0660, n=12), *[L([(z, .0150), (z + .008, .0150)], y=.0350, n=18) for z in (-.29, -.20)]))

# ======== 消焰器、准星、刺刀座：装了枪口配件会自动让开 ========
Q = muzz.add; fh = lathe([(.9180, .0205), (.9210, .0225), (.9340, .0225), (.9360, .0195), (.9660, .0195), (.9680, .0215), (.9760, .0235), (1.0390, .0250), (1.0425, .0235)], "steel", y=AX, n=12 if LOD else 30, hollow=(.0125, .062))
if not LOD: fh = cut(fh, *[(lambda o, a=a: (o.data.transform(Matrix.Translation(B(0, AX, 0)) @ Matrix.Rotation(math.radians(a), 4, 'X') @ Matrix.Translation(-B(0, AX, 0))), o)[1])(prof(slot(.9840, 1.0310, AX, .0072), .0060, .05, "steel")) for a in (18, 90, 162, 234, 306)])
Q(bevel(fh, .0010, 1, 35, lambda x, y, z: x * x + (y - AX) ** 2 < .0145 ** 2 and z < 1.04)); Q(L([(.9390, .0232), (.9410, .0245), (.9610, .0245), (.9630, .0232)], n=24)); fine(lambda: [spin(muzz, bevel(prof([(.9420, -.0010), (.9600, -.0010), (.9600, .0010), (.9420, .0010)], .0238, .0253, "steel"), 0, 1), AX, (i + .5) / 20) for i in range(20)])
fr = cut(prof(rnd([(.9330, .1180), (.9700, .1180), (.9700, .2080), (.9330, .2080)], .003), -.0150, .0150, "steel", name="front"), lathe([(.92, .0246), (.98, .0246)], "steel", y=AX, n=12 if LOD else 26)); Q(bevel(fr, .0016, 1, 30), bevel(prof(rnd([(.9290, .2040), (.9760, .2040), (.9760, .2160), (.9720, .2210), (.9330, .2210), (.9290, .2160)], .001), -.0165, .0165, "steel"), .0014, 1))
Q(bevel(prof(rnd([(.9330, .0950), (.9640, .0950), (.9640, .1050), (.9560, .1090), (.9640, .1130), (.9640, .1230), (.9330, .1230)], .0015), -.0125, .0125, "steel", name="lug"), .0014, 1))
for sx in (1, -1): Q(bevel(prof([(.9525 + .0150 * math.cos(math.radians(a)), .2480 + .0180 * math.sin(math.radians(a))) for a in range(0, 181, 45 if LOD else 18)] + [(.9400, .2180), (.9650, .2180)], *sorted((sx * .0108, sx * .0162)), "steel"), .0016, 1))
Q(bevel(box(.9490, .9570, .2180, .2500, -.0018, .0018, "steel"), .0005, 1), bevel(box(.9440, .9620, .2160, .2250, -.0110, .0110, "steel"), .0012, 1)); fine(lambda: Q(bevel(prof([(.9510, .2070), (.9545, .2070), (.9545, .2190), (.9510, .2190)], .0160, .0172, "steel"), 0, 1)))

# ======== 加装件：瞄具桥、侧导轨 ========
scope.add(*[bevel(o, .0008, 1) for o in move(rail(.1640, .3750, "steel", n=10, w=.0270, h=.0200), y=.2290)], bevel(box(.1640, .3750, .2100, .2300, -.0200, .0200, "steel"), .0022, 1), bevel(prof(rnd([(.1800, .0880), (.3000, .0880), (.3060, .1000), (.3060, .2280), (.1740, .2280), (.1740, .1000)], .005), -.0455, -.0385, "steel", name="plate"), .0018, 1), bevel(box(.1760, .3040, .2080, .2280, -.0455, .0000, "steel"), .0022, 1), bevel(pin(.2400, .1450, -.0540, -.0440, .0125, "trim", n=10 if LOD else 20), .0014, 1)); fine(lambda: [screw(scope, z, y, -.0455, .0055) for z, y in ((.1950, .1050), (.2850, .1050), (.1950, .1900), (.2850, .1900))])
tec.add(*[bevel(o, .0008, 1) for o in move(rail(.5540, .6920, "steel", n=7, w=.0220, h=.0190), y=.1125, x=.0360, roll=90)], *[bevel(box(z - .008, z + .008, .1030, .1220, .0320, .0420, "steel"), .0012, 1) for z in (.575, .672)])

PARTS = [body, bolt, charge, mag, trig, core, sear, recoil, hammer, rounds, follow, mspring, sstock, shand, smag, fstock, fmag, muzz, scope, tec]
SHEET = {"说明": "M14。单位米，坐标以游戏里握把处的枪根节点为原点：x 朝右，y 朝上，z 朝枪口。polymer 分区在这把枪上是木头。", "型号": 787,
    "挂点": {"枪口": [0, .1511, 1.0092], "抛壳口": [.029, .099, .147], "握把": [0, 0, 0], "弹匣井": list(MP[:2])[::-1] and [0, MP[1], MP[0]], "瞄具轨": [0, .2409, .2724], "侧导轨": [.0493, .1114, .627]},
    "枪机行程": .115, "拉机柄行程": .115, "拉机柄随枪机": True, "主体": "WPN_M14",
    "部件": {"WPN_M14": ["body", "bolt", "charge", "mag", "trigger", "core", "sear", "recoil", "hammer", "rounds", "follower", "magspring", "shell_stock", "shell_hand", "shell_mag", "frame_stock", "frame_mag"], "HideIf_Muzzle": ["muzzle"], "ShowIf_Scope": ["ShowIf_Scope"], "ShowIf_Tec": ["ShowIf_Tec"]},
    "动作": {"recoil": "沿 z 压缩，后端 z=0.36 不动", "hammer": "绕转轴朝后倒 30 度", "follower 和 magspring": "跟弹匣走，方向见壳里 shell_mag 的朝向"}}
if os.environ.get("TRI"): [print("PARTTOP", p.name, sorted([(sum(len(f.vertices) - 2 for f in o.data.polygons), o.name) for o in p.obs], reverse=True)[:7], len(p.obs)) for p in PARTS]
if WIN: m14w.save(sstock); sys.exit()
if RELIC: import relic14; PARTS, SHEET = relic14.build(globals())
import gunout; gunout.run(PARTS, "m14r" if RELIC else "m14", OUT, MODE, LOD, SHELL, SHEET)
