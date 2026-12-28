"""M14「琥珀」：木托、护木、弹匣侧壁换成整块琥珀，里面封金箔、气泡和一组黄铜齿轮；机匣外露的铁件做旧黄铜。由 m14.py 加「皮肤」参数调用。"""
from relic import *
def build(g):
    section, curve, TOP, BOT, WID, shear, loft, loop, MP = (g[k] for k in ("section", "curve", "TOP", "BOT", "WID", "shear", "loft", "loop", "MP")); P = {p.name: p for p in g["PARTS"]}; R = random.Random(787); AX = g["AX"]
    # 木托重做成实心的：弹匣井要是挖空，四壁叠起来就是一块没有深浅的平板
    solid = cut(loft([loop(z) for z in g["ZS"]], "amber", "stock"), box(.0480, .3570, .1130, .16, -.0325, .0325, "amber")); P["shell_stock"].obs = [bevel(solid, .0016, 1, 44)]
    if not LOD: P["shell_stock"].add(smooth(loft([loop(z, -.0085) for z in g["ZS"] if z < .046], "cloud", "cloud")), smooth(loft([[B(z, min(y, .1090), x) for x, y in section(z, -.0085)] for z in g["ZS"] if z > .040], "cloud", "cloud")))
    rezone(P["shell_hand"], {"polymer": "amber", "polyedge": "amber", "dark": "amber"}); sq, MD, MW, ML = (g[k] for k in ("sq", "MD", "MW", "ML")); P["shell_mag"].obs = [bevel(prof(sq(.0060, ML - .001, -MD, MD), -MW, MW, "amber", name="magshell"), .0045, N(1, 3))]      # 整块的，不分内外壁，光只穿两次
    inlay, link = Part("inlay"), Part("link"); I = inlay.add
    # ---- 骨架：前后几道箍、底下一根通长的梁 ----
    hoop = g["hoop"]; I(*[hoop(z, t) for z, t in ((-.3240, .0060), (-.0480, .0050), (.3560, .0060), (.5650, .0045))]); zz = [z for z in g["ZS"] if -.33 < z < .76]; I(g["runner"](zz, lambda z: (z, curve(BOT, z), 0, (0, -1)), .0050, .0045))
    if not LOD: [screw(inlay, z, (curve(TOP, z) + curve(BOT, z)) / 2, curve(WID, z) + .0010, .0030, "trim", True) for z in (-.3210, -.0455, .3590, .5672)]
    # ---- 托里的钟表机芯：发条鼓、三级齿轮，两侧各一块夹板 ----
    c1, c2, c3, c4 = (-.2500, -.0260), (-.2068, .0062), (-.1760, .0240), (-.1510, .0352)
    def G(name, c, r, t, **k): p = Part(name, (c[0], c[1], 0)); p.add(gear(*c, -.0032, .0032, r, t, **k)); return p
    d12, d23, d34 = (math.dist(a, b) for a, b in ((c1, c2), (c2, c3), (c3, c4))); r1 = .0340; r2 = d12 - r1; g1 = G("gear1", c1, r1, 44, spokes=6); g2 = G("gear2", c2, r2, round(44 * r2 / r1), spokes=5, zone="trim")
    b2 = .0110; g2.add(gear(*c2, .0040, .0068, b2, 14, spokes=0, zone="brass")); r3 = d23 - b2; g3 = Part("gear3", (*c3, 0)); g3.add(gear(*c3, .0040, .0068, r3, max(10, round(14 * r3 / b2)), spokes=5)); b3 = .0085; g3.add(gear(*c3, -.0068, -.0040, b3, 12, spokes=0, zone="trim")); r4 = d34 - b3; g4 = Part("gear4", (*c4, 0)); g4.add(gear(*c4, -.0068, -.0040, r4, max(10, round(12 * r4 / b3)), spokes=5, zone="trim"))
    if not LOD: g1.add(spiral(*c1, .0056, .0060, .0225, 6), spiral(*c1, -.0056, .0060, .0225, 6), bevel(pin(*c1, -.0085, .0085, .0060, "trim", n=18), .0006, 1))
    for q, c in ((g1, c1), (g2, c2), (g3, c3), (g4, c4)): arbor(inlay, *c, .0135)
    for s in (1, -1): I(bridge([(-.2920, -.0560), c1, c2, c3, c4, (-.1180, .0420)], .0026, *sorted((s * .0105, s * .0128)), "trim" if s > 0 else "brass"))
    if not LOD:
        for s in (1, -1): [screw(inlay, z, y, s * .0128, .0030, "steel") for z, y in ((-.2920, -.0560), (-.1180, .0420))]
        for s in (1, -1): I(bevel(prof(rnd([(-.2750, .0375), (-.2310, .0375), (-.2310, .0565), (-.2750, .0565)], .003), *sorted((s * .0275, s * .0288)), "brass"), .0004, 1), text("柒捌柒", -.2530, .0425, s * .0290, .0095, "dark", s, align='CENTER'), *[bevel(pin(z, .0470, s * .0285, s * .0294, .0014, "steel", n=10), .0003, 1) for z in (-.2725, -.2335)])
        # 托底那头两根装通条的黄铜管，管口有盖
        I(L([(-.3180, .0075), (-.3150, .0088), (-.2260, .0088), (-.2230, .0070)], "brass", y=.0640, x=.0120, n=18), L([(-.3180, .0075), (-.3150, .0088), (-.2560, .0088), (-.2530, .0070)], "brass", y=.0640, x=-.0120, n=18), *[L([(z, .0097), (z + .0028, .0097)], "trim", y=.0640, x=x, n=18) for z in (-.3080, -.2440) for x in (.0120, -.0120) if not (z > -.25 and x < 0)])
    # ---- 握颈：击发组往后连到机芯的拉杆，套一根长簧 ----
    link.add(bevel(prof(rnd([(-.1540, .0420), (-.0200, .0560), (.0640, .0700), (.0640, .0640), (-.0200, .0500), (-.1540, .0360)], .002), -.0020, .0020, "steel"), .0006, 1), bevel(pin(-.1510, .0390, -.0050, .0050, .0052, "trim", n=N(8, 18)), .0005, 1), bevel(pin(.0600, .0670, -.0050, .0050, .0048, "trim", n=N(8, 18)), .0005, 1))
    if not LOD: a, b = Vector((-.1300, .0416)), Vector((.0350, .0626)); T = 26; I(wire([B(*(a + (b - a) * i / (T * 10)), 0) + Vector((0, math.cos(6.2832 * i / 10), math.sin(6.2832 * i / 10))) * .0072 for i in range(T * 10 + 1)], .0009, "brass", 5))
    # ---- 前托：两侧刻度尺，枪管上几道定位环 ----
    if not LOD:
        for s in (1, -1): I(bevel(box(.3980, .7060, .0640, .0720, *sorted((s * .0280, s * .0292)), "brass"), .0004, 1)); ruler(inlay, .4000, .7000, .0650, .0292, .005, .0026, s, "dark", False)
        for s in (1, -1): I(*[text(str(k), .4000 + k * .005, .0745, s * .0292, .0070, "mark", s, align='CENTER') for k in range(0, 61, 10)])
        I(*[L([(z, .0212), (z + .0040, .0212)], "brass", n=26) for z in (.4000, .4080, .5200, .6400, .7300)], *[L([(z, .0110), (z + .0060, .0110)], "brass", y=.1010, n=16) for z in (.3700, .5700)])
        for s, x in ((1, .0318), (-1, -.0355)): P["body"].add(text("琥珀  No.787", .2050 if s > 0 else .1700, .1610 if s > 0 else .1110, x if s < 0 else .0262, .0062, "mark", s, align='CENTER')) if s < 0 else None
    # ---- 金箔和气泡：避开机匣和弹匣井，离表面至少 2 毫米；沿两条飘带聚拢 ----
    hollow = lambda z, y, x: (.044 < z < .361 and y > .1090 and abs(x) < .036) or (.208 < z < .327 and abs(x) < .0262) or (abs(y - .1010) < .0135 and abs(x) < .0135 and z > .34)
    gears = lambda z, y, x: abs(x) < .0145 and any(math.dist((z, y), c) < r for c, r in ((c1, .036), (c2, .023), (c3, .018), (c4, .014)))
    def scatter(n, d, band=0):
        out = []; tries = 0
        while len(out) < n and tries < n * 60:
            tries += 1; z = R.uniform(-.322, .752); t, b, w = curve(TOP, z), curve(BOT, z), curve(WID, z); y = R.uniform(b, t); x = R.uniform(-w, w)
            if band:       # 金箔成缕：靠近正弦飘带的留下
                f = (y - b) / (t - b); e = min(abs(f - (.5 + .33 * math.sin(z * 17 + 1))), abs(f - (.45 + .36 * math.sin(z * 23 + 3.4)))) + .10 * (.5 + .5 * math.sin(z * 41 + 2)); 
                if R.random() > math.exp(-(e / .085) ** 2) + .035: continue
            q = section(z, -d)
            if not poke(q, x, y) or hollow(z, y, x) or gears(z, y, x): continue
            out.append((shear(z, y), y, x))
        return out
    I(foil(scatter(N(90, 760), .0018, 1), 5, *N((.0036, .0090), (.0009, .0125)))); hb = [(R.uniform(.385, .745), .1690 + R.uniform(0, .012), 0) for _ in range(0)]
    if not LOD: I(bubbles(scatter(230, .0028), 6, .0003, .0034)); I(bubbles([(z0 + R.gauss(0, .006), y0 + k * .0022 + R.gauss(0, .0012), x0 + R.gauss(0, .0025)) for z0, y0, x0 in ((.262, .040, .031), (.300, .050, -.031), (.226, .046, -.0310), (.420, .058, .024), (.610, .070, -.022), (-.060, -.030, .016), (-.290, -.090, -.012)) for k in range(16)], 9, .0003, .0016)); I(foil([(R.uniform(.38, .75), .1800 + R.uniform(-.001, .003), R.uniform(-.018, .018)) for _ in range(60)], 8, .0012, .0040))
    keep = ("body", "bolt", "charge", "mag", "trigger", "core", "sear", "recoil", "hammer", "rounds", "follower", "magspring", "shell_stock", "shell_hand", "shell_mag", "frame_mag", "muzzle", "ShowIf_Scope", "ShowIf_Tec")
    S = dict(g["SHEET"]); S["说明"] = "M14 琥珀皮肤。分区 16 琥珀、17 金箔、18 气泡、19 铭文、20 虹边、21 宝石轴眼。"; S["部件"] = {k: [n for n in v if n in keep] for k, v in S["部件"].items()}; S["部件"]["WPN_M14"] += ["inlay", "link", "gear1", "gear2", "gear3", "gear4"]; k = -r1 / r2; S["齿轮"] = {"gear1": 1, "gear2": k, "gear3": -k * b2 / r3, "gear4": k * b2 / r3 * b3 / r4}; S["拉杆"] = {"link": .010}
    return [P[n] for n in keep] + [inlay, link, g1, g2, g3, g4], S
