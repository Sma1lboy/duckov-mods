"""M7 的通透钻面。枪模用 m7.py 原样建出来，只把不透明外壳换成玻璃和碎钻，别的一件不动。
blender -b -P m7c.py -- 输出目录 [crystal|crystalview] [lod]"""
import sys, os, runpy; HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE)
import kit; OUT = sys.argv[sys.argv.index("--") + 1]; VIEW = "crystalview" in sys.argv; LOD = "lod" in sys.argv; kit.EDGE = not LOD
import gunout
def dress(parts, name, out, mode, lod, shell=None, sheet=None):
    from kit import B, Part, bevel, box, mesh, pin, prof, sect
    import crystal, inner, export, bpy, bmesh, math
    from mathutils import Vector
    kit.LITE = LOD; P = {p.name: p for p in parts}; layers, smooth, lens = crystal.layers, crystal.smooth, crystal.lens; D = inner.D
    side = lambda z, y, x: Vector((0, -1 if x > 0 else 1, 0))
    def close(c): return [tuple(q) for q in c] + [tuple(c[0])]
    # ---- 护木：整圈玻璃，碎钻贴里面长，两侧中间让出枪管和导气管 ----
    G = P["frame_guard"]
    for i, s in enumerate(shell["shell_guard"]["段"]):
        z0, z1 = s["z"]; c = [tuple(q) for q in s["轮廓"][0]]; n = max(3, round((z1 - z0) / .011)); G.add(lens(smooth(sect([(z0 + .001 + (z1 - z0 - .002) * k / n, c) for k in range(n + 1)], "glass", "guard" + str(i))))); S, L = crystal.surf(close(c), z0 + .002); wave = lambda z, y: .007 * math.sin(y * 190 + i) + .004 * math.sin(z * 160)
        lo, hi = z0 + (z1 - z0) * .20, z0 + (z1 - z0) * .80; G.add(*layers(S, z1 - z0 - .004, L, 301 + i, (.0100, .0066, .0036), lambda z, y, x, lo=lo, hi=hi: lo + wave(z, y) < z < hi + wave(z, y + .03) and .146 + wave(z, y) * .4 < y < .186 + .004 * math.sin(z * 120) and abs(x) > .02))
    # ---- 上机匣侧窗、下机匣：一块微微外张的玻璃，四角长碎钻 ----
    def plate(key, part, zone, seed, hole):
        s = shell[key]; pts = [tuple(q) for q in s["侧轮廓"]]; x = s["外面x"]; deep = s["往里可用"]; z0, z1, y0, y1 = min(q[0] for q in pts), max(q[0] for q in pts), min(q[1] for q in pts), max(q[1] for q in pts)
        def inside(z, y, m=.0062 if key == "_web" else .0012):
            hit = False
            for a, b in zip(pts, pts[1:] + pts[:1]):
                if (a[1] > y) != (b[1] > y) and z < (b[0] - a[0]) * (y - a[1]) / (b[1] - a[1]) + a[0]: hit = not hit
            if not hit: return False
            for a, b in zip(pts, pts[1:] + pts[:1]):
                d = (b[0] - a[0], b[1] - a[1]); t = max(0, min(1, ((z - a[0]) * d[0] + (y - a[1]) * d[1]) / max(1e-9, d[0] ** 2 + d[1] ** 2)))
                if math.hypot(z - a[0] - d[0] * t, y - a[1] - d[1] * t) < m: return False
            return True
        k = min(1, (deep - .001) / .0110)
        for sx in ((1, -1) if s["两侧"] else (-1,)):
            g = mesh("plate", [B(z, y, sx * x) for z, y in pts], [list(range(len(pts)))], zone); 
            if g.data.polygons[0].normal.y * -sx < 0: g.data.flip_normals()
            # 细分一下，法线才能向四周张开
            bm = bmesh.new(); bm.from_mesh(g.data); bmesh.ops.triangulate(bm, faces=bm.faces); bmesh.ops.subdivide_edges(bm, edges=bm.edges, cuts=5, use_grid_fill=True); bm.to_mesh(g.data); bm.free()
            for p in g.data.polygons: p.use_smooth = True
            part.add(inner.dome(g, .22)); S = lambda a, b, sx=sx: (B(z0 + a, y0 + b, sx * (x - .0008)), Vector((0, -sx, 0))); part.add(*layers(S, z1 - z0, y1 - y0, seed + sx, (.0100 * k, .0066 * k, .0036 * k), lambda z, y, xx: not inside(z, y) or hole(z, y)))
            out_ = [(q[0], q[1]) for q in pts]; vs, fs = [], []; m = len(out_); c = (sum(q[0] for q in out_) / m, sum(q[1] for q in out_) / m)
            for e, xx in ((1.0, x + .0006), (1.0, x - .001), (.975, x + .0006), (.975, x - .001)): vs += [B(c[0] + (z - c[0]) * e, c[1] + (y - c[1]) * e, sx * xx) for z, y in out_]
            for i in range(m): j = (i + 1) % m; fs += [[i, j, 2 * m + j, 2 * m + i], [i, m + i, m + j, j], [2 * m + i, 2 * m + j, 3 * m + j, 3 * m + i]]
            part.add(mesh("rim", vs, fs, "rim"))
    plate("shell_recv", P["body"], "glass", 321, lambda z, y: .035 + .010 * math.sin(y * 150) < z < .200 + .012 * math.sin(y * 170 + 1) and y > .150 + .006 * math.sin(z * 130) + .003 * math.sin(z * 290))
    plate("shell_lower", P["body"], "glass", 331, lambda z, y: .030 + .008 * math.sin(y * 200) < z < .110 + .008 * math.sin(y * 170) and y > .070 + .005 * math.sin(z * 170))
    # ---- 弹匣、握把：沿站点放样 ----
    def ring(st, s=1): c, d = Vector(st["中心"]), Vector(st["朝向"]).normalized(); f = Vector((-d.y, d.x)); f = f if f.x > 0 else -f; return [B(c.x + f.x * v * s, c.y + f.y * v * s, x * s) for x, v in st["截面"]]
    def mix(a, b, t): return {"中心": [p + (q - p) * t for p, q in zip(a["中心"], b["中心"])], "朝向": [p + (q - p) * t for p, q in zip(a["朝向"], b["朝向"])], "截面": [[p + (q - p) * t for p, q in zip(u, v)] for u, v in zip(a["截面"], b["截面"])]}
    def tubeglass(sts, zone, per=5):
        rows = [ring(mix(a, b, i / per)) for a, b in zip(sts, sts[1:]) for i in range(per)] + [ring(sts[-1])]; n = len(rows[0]); o = mesh("tube", [v for r in rows for v in r], [[k * n + i, k * n + (i + 1) % n, (k + 1) * n + (i + 1) % n, (k + 1) * n + i] for k in range(len(rows) - 1) for i in range(n)], zone)
        me = o.data; c = sum((v.co for v in me.vertices), Vector()) / len(me.vertices); 
        if sum((p.center - c).dot(p.normal) * p.area for p in me.polygons) < 0: me.flip_normals()
        for p in me.polygons: p.use_smooth = True
        return o
    def around(sts):
        """站点围成的壳面：a 沿长度，b 沿一圈。"""
        L = [0]
        for a, b in zip(sts, sts[1:]): L.append(L[-1] + (Vector(b["中心"]) - Vector(a["中心"])).length)
        m0 = sts[len(sts) // 2]["截面"]; per = [0]
        for a, b in zip(m0, m0[1:] + m0[:1]): per.append(per[-1] + math.dist(a, b))
        def at(a, b):
            a = min(max(a, 0), L[-1] - 1e-6); b = b % per[-1]; i = max(k for k in range(len(sts) - 1) if L[k] <= a); r = ring(mix(sts[i], sts[i + 1], (a - L[i]) / (L[i + 1] - L[i]))); j = max(k for k in range(len(per) - 1) if per[k] <= b); t = (b - per[j]) / (per[j + 1] - per[j]); return r[j].lerp(r[(j + 1) % len(r)], t), sum(r, Vector()) / len(r)
        def S(a, b):
            P0, c = at(a, b); u = at(a, b + .0015)[0] - at(a, b - .0015)[0]; v = at(min(a + .002, L[-1]), b)[0] - at(max(0, a - .002), b)[0]; n = u.cross(v); n = n.normalized() if n.length > 1e-9 else (P0 - c).normalized(); return P0, n if n.dot(P0 - c) > 0 else -n
        return S, L[-1], per[-1]
    m = shell["shell_mag"]["站点"]; P["mag"].add(tubeglass(m, "smoke")); S, L, C = around(m); low = min(s["中心"][1] for s in m); P["mag"].add(*layers(S, L, C, 341, (.0090, .0060, .0032), lambda z, y, x: y > low + .030 + .006 * math.sin(z * 200 + x * 90)))
    g = shell["shell_grip"]["站点"]; P["frame_grip"].add(tubeglass(g, "glassb")); S, L, C = around(g); mid = sum(s["中心"][1] for s in g) / len(g); P["frame_grip"].add(*layers(S, L, C, 351, (.0090, .0060, .0032), lambda z, y, x: y > mid - .012 + .010 * math.sin(z * 130 + x * 160)))
    # ---- 枪托：贴腮一圈玻璃加腹板两侧 ----
    if "shell_stock" in shell:
        s = shell["shell_stock"]["段"][0]; z0, z1 = s["z"]; c = [tuple(q) for q in s["轮廓"][0]]; F = P["frame_stock"]; F.add(lens(smooth(sect([(z0 + .001 + (z1 - z0 - .002) * k / 16, c) for k in range(17)], "glassb", "comb")))); S, L = crystal.surf(close(c), z0 + .002); F.add(*layers(S, z1 - z0 - .004, L, 361, (.0095, .0062, .0034), lambda z, y, x: z0 + .07 + .010 * math.sin(y * 170) < z < z1 - .06 + .010 * math.sin(y * 150) and y > .150 + .004 * math.sin(z * 110)))
        w = dict(shell["shell_stock"]["腹板"]); w.update({"往里可用": .0100, "两侧": True}); shell["_web"] = w; plate("_web", F, "glassb", 371, lambda z, y: y > .085 + .010 * math.sin(z * 90))
    # 我们自己的编号和刻度
    P["body"].add(*D(*inner.text("LC-7  6.8x51", .0900, .1340, -1, .0463, .0062, "rim"), *inner.text("STORM PRISM", .1300, .1340, -1, .0463, .0045, "rim")))
    for p in parts:
        if p.name.startswith("shell_"):
            for o in p.obs: bpy.data.objects.remove(o)
            p.obs = []
    export.COL.update(shard=(.9, .93, 1, 1), flake=(1, .8, 1, 1), brass=(.8, .6, .25, 1), rim=(1, 1, 1, 1), edge=(.8, .6, .4, 1), polyedge=(.3, .3, .35, 1))
    keep = [p for p in parts if not p.name.startswith("shell_") and p.obs]; export.run(keep, out, "crystalview" if VIEW else "crystallite" if LOD else "crystal")
    if not VIEW: a = os.path.join(out, "ak103c_lod.bytes" if LOD else "ak103c.bytes"); os.replace(a, os.path.join(out, "m7c_lod.bytes" if LOD else "m7c.bytes"))
gunout.run = dress; sys.argv = [sys.argv[0], "--", OUT, "preview"] + (["lod"] if LOD else []); runpy.run_path(os.path.join(HERE, "m7.py"), run_name="__main__")
