"""M7、M14 共用的出模：合并、统计、存 blend 或烘遮罩并写成 模型/ 用的格式。烘焙和写文件用皮肤那边的 export.py，格式一样，只换文件名。"""
import bpy, os, json, shutil, export
from mathutils import Vector
def run(parts, name, out, mode, lod, shell=None, sheet=None):
    parts = [p for p in parts if p.obs]; obs = [export.join(p) for p in parts]; total = 0; info = {}
    for o in obs:
        o.data.calc_loop_triangles(); n = len(o.data.loop_triangles); total += n; b = [Vector(c) for c in o.bound_box]; lo, hi = [min(-v.y for v in b), min(v.z for v in b), min(v.x for v in b)], [max(-v.y for v in b), max(v.z for v in b), max(v.x for v in b)]; info[o.name] = {"面": n, "最小": [round(v, 4) for v in lo], "最大": [round(v, 4) for v in hi]}; print(f"PART {o.name:12} tris={n:6} x={lo[0]:.4f}..{hi[0]:.4f} y={lo[1]:.4f}..{hi[1]:.4f} z={lo[2]:.4f}..{hi[2]:.4f}")
    print("TOTAL", total); name += "_lod" if lod else ""; os.makedirs(out, exist_ok=True); json.dump(info, open(os.path.join(out, name + "_info.json"), "w", encoding="utf-8"), ensure_ascii=False, indent=1)
    if sheet and not lod:
        sheet = dict(sheet); sheet["部件说明"] = "shell_ 是不透明外壳；frame_ 是透明皮肤才显示的金属骨架，两者只显示一种。其余都是实体机件，外壳不透明时 sear、recoil、hammer、rounds、follower、magspring 可以不画。rounds 里子弹从上往下排，每发面数相同。"; sheet["壳说明"] = "截面坐标 [x, y]，直壁已外鼓 2 毫米。段：沿枪身的一截，z 起止和轮廓；站点：中心和朝向是 [z, y]，截面是 [x, 前后]，前后的正方向朝枪口；侧轮廓是 [z, y]。往里可用的厚度单位米。"; sheet["壳"] = shell; sheet["面数"] = {k: v["面"] for k, v in info.items()}
        txt = json.dumps(sheet, ensure_ascii=False, indent=1); import re; txt = re.sub(r"\[\s+(-?[\d.e-]+(?:,\s+-?[\d.e-]+)*)\s+\]", lambda m: "[" + re.sub(r"\s+", " ", m.group(1)) + "]", txt); open(os.path.join(out, name + ".json"), "w", encoding="utf-8", newline="\n").write(txt + "\n")
    for n in export.ZONES: bpy.data.materials[n].diffuse_color = export.COL[n]
    if mode == "preview": return export.preview(out)
    if mode == "save": return bpy.ops.wm.save_as_mainfile(filepath=os.path.join(out, name + ".blend"), compress=True)
    if mode == "fast":      # 不烘遮罩：PlainGun 只用分区颜色，用不上
        for o in obs:
            if not o.data.uv_layers: u = o.data.uv_layers.new(name="uv").uv; u.foreach_set("vector", [0.0] * (len(u) * 2))      # 默认会给每个面填角坐标，顶点白白拆开
        export.write(parts, obs, out, name); return
    tmp = os.path.join(out, "_" + name); os.makedirs(tmp, exist_ok=True); export.unwrap(obs)
    for o in obs:
        if o.name.startswith("frame_"): o.name = "gem_" + o.name      # 和外壳不同时显示，烘遮蔽时先藏起来，不然外壳上会有暗带
    export.bake(obs, tmp, 1024 if lod else 2048); export.write(parts, obs, tmp)
    for a, b in (("ak103.bytes", ".bytes"), ("ak103_mask.png", "_mask.png")): shutil.move(os.path.join(tmp, a), os.path.join(out, name + b))
    os.rmdir(tmp)
