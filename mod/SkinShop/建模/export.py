"""合并、展开 UV、烘焙遮罩、写成模组能读的二进制网格。"""
import bpy, os, struct, math, numpy as np
from mathutils import Vector
from kit import ZONES
COL = dict(paint=(.10, .20, .34, 1), steel=(.42, .46, .5, 1), polymer=(.045, .055, .075, 1), prism=(.15, .75, .9, 1), glow=(.3, .95, 1, 1), dark=(.01, .01, .012, 1), trim=(.55, .62, .72, 1), shard=(.9, .93, 1, 1), flake=(1, .8, 1, 1), glass=(.6, .8, 1, 1), smoke=(.2, .25, .3, 1), brass=(.8, .6, .25, 1), rim=(1, 1, 1, 1), edge=(.8, .6, .4, 1), polyedge=(.3, .3, .35, 1), glassb=(.5, .7, 1, 1))
def join(p):
    bpy.ops.object.select_all(action='DESELECT')
    for o in p.obs: o.select_set(True)
    bpy.context.view_layer.objects.active = p.obs[0]; bpy.ops.object.join(); o = bpy.context.object; o.name = p.name; return o
def run(parts, out, mode):
    obs = [join(p) for p in parts]; total = 0
    for o in obs: o.data.calc_loop_triangles(); n = len(o.data.loop_triangles); total += n; b = [Vector(c) for c in o.bound_box]; print(f"PART {o.name} tris={n} z={min(v.x for v in b):.4f}..{max(v.x for v in b):.4f} y={min(v.z for v in b):.4f}..{max(v.z for v in b):.4f} x={-max(v.y for v in b):.4f}..{-min(v.y for v in b):.4f}")
    print("TOTAL", total)
    for n in ZONES: bpy.data.materials[n].diffuse_color = COL[n]
    if mode == "preview": return preview(out)
    if mode == "plain": [setattr(o, "hide_render", o.name.startswith("gem")) for o in obs]; return preview(out)
    if mode.startswith("crystal"):
        if mode == "crystalview":
            for o in obs:       # 预览里把玻璃藏掉，看里面
                bm = __import__("bmesh").new(); bm.from_mesh(o.data); gone = [f for f in bm.faces if ZONES[f.material_index] in ("glass", "smoke", "glassb")]; __import__("bmesh").ops.delete(bm, geom=gone, context='FACES'); bm.to_mesh(o.data); bm.free()
            return preview(out)
        for o in obs:
            if not o.data.uv_layers: o.data.uv_layers.new(name="uv")
        return write(parts, obs, out, "ak103c_lod" if mode == "crystallite" else "ak103c")
    unwrap(obs); bake(obs, out); write(parts, obs, out)
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(out, "ak103.blend"), compress=True)
def preview(out):
    s = bpy.context.scene; s.render.engine = 'BLENDER_WORKBENCH'; sh = s.display.shading; sh.light = 'STUDIO'; sh.color_type = 'MATERIAL'; sh.show_cavity = True; sh.cavity_type = 'BOTH'; sh.show_specular_highlight = True; s.display.render_aa = '16'; s.render.resolution_x, s.render.resolution_y = 1920, 1080; s.render.film_transparent = False
    w = bpy.data.worlds.new("w"); s.world = w; w.color = (.10, .11, .12); cam = bpy.data.objects.new('c', bpy.data.cameras.new('c')); bpy.context.collection.objects.link(cam); s.camera = cam; C = Vector((.21, 0, .06))
    for n, d, w in (('left', (0, 1, 0), 1.12), ('right', (0, -1, 0), 1.12), ('q1', (.55, .75, .42), 1.0), ('q2', (.5, -.8, .38), 1.0), ('c1', (.25, .9, .25), .42), ('c2', (.2, -.9, .3), .42)):
        cam.data.type = 'ORTHO'; d = Vector(d).normalized(); c = C if n[0] != 'c' else Vector((.2, 0, .14)); cam.location = c + d * 3; cam.rotation_euler = (-d).to_track_quat('-Z', 'Y').to_euler(); cam.data.ortho_scale = w; s.render.filepath = os.path.join(out, f"m_{n}.png"); bpy.ops.render.render(write_still=True)
def unwrap(obs):
    bpy.ops.object.select_all(action='DESELECT')
    for o in obs: o.data.uv_layers.new(name="uv"); o.select_set(True)
    bpy.context.view_layer.objects.active = obs[0]; bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.select_all(action='SELECT'); bpy.ops.uv.smart_project(angle_limit=math.radians(60), island_margin=.0012, area_weight=.2, correct_aspect=True, scale_to_bounds=False); bpy.ops.uv.average_islands_scale(); bpy.ops.uv.pack_islands(margin=.0012, rotate=True); bpy.ops.object.mode_set(mode='OBJECT')
    print("UV done")
def bake(obs, out, size=2048):
    """三张灰度：环境遮蔽、凸棱、凹缝。用 CPU，限制线程，不占显卡。"""
    s = bpy.context.scene; s.render.engine = 'CYCLES'; s.cycles.device = 'CPU'; s.render.threads_mode = 'FIXED'; s.render.threads = 4; s.cycles.use_denoising = False; s.render.bake.margin = 6; s.render.bake.use_clear = True; chans = []
    late = [o for o in obs if o.name.startswith(("gem", "ShowIf", "HideIf_Grip"))]; early = [o for o in obs if o not in late]       # 覆层和导轨不一定显示，先不让它们挡住底下的枪身
    for key, samples in (("ao", 20), ("edge", 12), ("cavity", 12)):
        img = bpy.data.images.new(key, size, size, alpha=False, float_buffer=False); img.colorspace_settings.name = 'Non-Color'
        for m in [bpy.data.materials[n] for n in ZONES]:
            m.use_nodes = True; t = m.node_tree; t.nodes.clear(); a = t.nodes.new('ShaderNodeAmbientOcclusion'); a.samples = 6; e = t.nodes.new('ShaderNodeEmission'); u = t.nodes.new('ShaderNodeOutputMaterial'); i = t.nodes.new('ShaderNodeTexImage'); i.image = img; t.nodes.active = i
            a.inside = key == "edge"; a.inputs['Distance'].default_value = {"ao": .05, "edge": .0045, "cavity": .007}[key]; a.only_local = key != "ao"; t.links.new(a.outputs['AO'], e.inputs['Color']); t.links.new(e.outputs[0], u.inputs['Surface'])
        s.cycles.samples = samples
        for k, group in enumerate((early, late)):
            bpy.ops.object.select_all(action='DESELECT')
            for o in late: o.hide_render = k == 0
            for o in group: o.select_set(True)
            bpy.context.view_layer.objects.active = group[0]; bpy.ops.object.bake(type='EMIT', use_clear=k == 0)
        px = np.empty(size * size * 4, np.float32); img.pixels.foreach_get(px); chans.append(px.reshape(size, size, 4)[:, :, 0].copy()); print("BAKED", key, float(chans[-1].mean()))
    o = np.ones((size, size, 4), np.float32); o[:, :, 0], o[:, :, 1], o[:, :, 2] = chans[0], 1 - chans[1], 1 - chans[2]; im = bpy.data.images.new("mask", size, size, alpha=False); im.colorspace_settings.name = 'Non-Color'; im.pixels.foreach_set(o.ravel()); im.filepath_raw = os.path.join(out, "ak103_mask.png"); im.file_format = 'PNG'; im.save()
def write(parts, obs, out, name="ak103"):
    """DUCKMSH1：部件数；每个部件 = 名字、转轴、顶点数、索引数、位置、法线、UV、分区、索引。坐标已换回游戏的左手系。"""
    f = open(os.path.join(out, name + ".bytes"), "wb"); f.write(b"DUCKMSH1" + struct.pack("<i", len(obs)))
    for p, o in zip(parts, obs):
        me = o.data; me.calc_loop_triangles(); uv = me.uv_layers[0].uv; seen, V, I = {}, [], []; nor = me.corner_normals
        for t in me.loop_triangles:
            z = me.polygons[t.polygon_index].material_index; tri = []
            for v, l in zip(t.vertices, t.loops):
                n = nor[l].vector; q = uv[l].vector; k = (v, round(n.x, 3), round(n.y, 3), round(n.z, 3), round(q.x, 5), round(q.y, 5), z)
                if k not in seen: c = me.vertices[v].co; seen[k] = len(V); V.append((-c.y, c.z, c.x, -n.y, n.z, n.x, q.x, q.y, z))
                tri.append(seen[k])
            I += tri[::-1]      # 换到左手系时 (y,z,x) 是偶置换、x 取反，绕向要翻一次
        b = p.name.encode(); f.write(struct.pack("<i", len(b)) + b + struct.pack("<3f", p.pivot[2], p.pivot[1], p.pivot[0]) + struct.pack("<2i", len(V), len(I))); A = np.array(V, np.float32); f.write(A[:, 0:3].tobytes() + A[:, 3:6].tobytes() + A[:, 6:8].tobytes() + A[:, 8].astype(np.uint8).tobytes() + np.array(I, np.int32).tobytes()); print("WROTE", p.name, len(V), len(I) // 3)
    f.close()
