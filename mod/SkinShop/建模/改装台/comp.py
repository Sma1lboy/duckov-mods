"""把几层灯加起来看效果。blender -b -P comp.py -- 目录 前缀 输出.png 层=倍数[,r,g,b] ..."""
import bpy, sys, os, numpy as np
A = sys.argv[sys.argv.index('--') + 1:]; d, pre, out = A[:3]; acc = None
for a in A[3:]:
    n, v = a.split('='); v = [float(x) for x in v.split(',')]; im = bpy.data.images.load(os.path.join(d, f'{pre}{n}.exr')); w, h = im.size; p = np.empty(w * h * 4, np.float32); im.pixels.foreach_get(p); p = p.reshape(h, w, 4)[:, :, :3] * v[0] * (np.array(v[1:4]) if len(v) > 3 else 1); acc = p if acc is None else acc + p
x = acc; x = np.where(x < .6, x, .6 + .4 * np.tanh((x - .6) / .55)); x = np.where(x <= .0031308, x * 12.92, 1.055 * np.maximum(x, 1e-6) ** (1 / 2.4) - .055); o = np.ones((h, w, 4), np.float32); o[:, :, :3] = np.clip(x, 0, 1); im = bpy.data.images.new('o', w, h); im.colorspace_settings.name = 'Non-Color'; im.pixels.foreach_set(o.ravel()); im.filepath_raw = out; im.file_format = 'PNG'; im.save()
