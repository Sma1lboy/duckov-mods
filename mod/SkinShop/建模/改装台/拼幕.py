"""把分层拍的布景叠起来看：python 拼幕.py 目录 款 输出.jpg"""
import sys, os, numpy as np, OpenEXR
from PIL import Image
D, W, O = sys.argv[1:4]; ex = lambda n: OpenEXR.File(os.path.join(D, f'幕_{W}_{n}.exr')).channels()['RGBA'].pixels.astype(np.float32)
rows = []
for c in ((.13, .62, 1), (1, .55, .12), (1, .16, .12)):
    c = np.array(c, np.float32); f = lambda n: (lambda w, t: (w[..., :3] + t[..., :3].mean(-1, keepdims=True) * c, w[..., 3:]))(ex(n + '_白'), ex(n + '_彩')); b, _ = f('后'); n, a = f('前'); b = np.asarray(Image.fromarray((b * 0).astype('u1')).resize((n.shape[1], n.shape[0]))) * 0. + b; rows.append(b * (1 - a) + n)
x = np.concatenate([np.concatenate(rows[:2], 1), np.concatenate([rows[2], np.pad((lambda w, t: w[..., :3] + t[..., :3] * np.array([.13, .62, 1]))(ex('粒_白'), ex('粒_彩')), ((0, max(0, rows[0].shape[0] - ex('粒_白').shape[0])), (0, max(0, rows[0].shape[1] - ex('粒_白').shape[1])), (0, 0)))[:rows[0].shape[0], :rows[0].shape[1]]], 1)], 0)
print('后 平均', rows[0].mean(), '最亮', np.percentile(rows[0], 99.5)); x = x / (1 + x * .35); Image.fromarray((np.clip(x, 0, 1) ** (1 / 2.2) * 255).astype('u1')).save(O, quality=88)
