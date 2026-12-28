"""字模：喷漆模板的样子，笔画中间有断口，漆有点斑驳。字体是思源黑体和 Saira（都是 OFL）。glyph(输出目录) 写 字.png 和 字.json。"""
import json, os, sys, numpy as np
from PIL import Image, ImageDraw, ImageFont, ImageFilter
from scipy.ndimage import gaussian_filter
H = os.path.dirname(os.path.abspath(__file__)); F = os.environ.get('FONTS', H); R = np.random.default_rng(5)
def one(s, font, shear, cuts, high=200):
    f = ImageFont.truetype(os.path.join(F, font), 420); im = Image.new('L', (420 * (len(s) + 1), 760), 0); d = ImageDraw.Draw(im); d.text((200, 100), s, 255, f); x0, y0, x1, y1 = im.getbbox(); im = im.crop((x0, y0, x1, y1)); w, h = im.size; a = im.load(); d = ImageDraw.Draw(im)
    for c in cuts: d.rectangle([c[0] * w - 9, c[1] * h, c[0] * w + 9, c[2] * h], fill=0)
    pad = int(abs(shear) * h) + 4; big = Image.new('L', (w + pad, h), 0); big.paste(im, (0, 0)); big = big.transform(big.size, Image.AFFINE, (1, shear, -shear * h * 1.0 if shear > 0 else 0, 0, 1, 0), Image.BICUBIC); b = big.getbbox(); big = big.crop((b[0], 0, b[2], h)); return big
def scaled(im, h): return im.resize((max(1, round(im.width * h / im.height)), h), Image.LANCZOS)
mid = [(.5, -.01, .30), (.5, .70, 1.01)]
items = [(str(i), str(i), 'SairaBold.ttf', .16, {0: mid, 6: [(.5, .72, 1.01)], 8: mid, 9: [(.5, -.01, .28)], 3: [], 4: []}.get(i, []), 200) for i in range(10)]
items += [(k, k, 'NotoBlack.ttf', .10, [], 150) for k in ('原封', '微痕', '久战', '斑驳', '残锋')] + [(k, k.upper(), 'SairaBold.ttf', .16, [], 120) for k in ('Sealed', 'Marked', 'Veteran', 'Battered', 'Relic')]
items += [(k, k, 'NotoBlack.ttf', .10, [], 280) for k in ('极品', '优品')] + [(k, k.upper(), 'SairaBold.ttf', .16, [], 170) for k in ('Exquisite', 'Standard')]
W, HH = 2048, 1536; al = Image.new('L', (W, HH), 0); x = y = 12; row = 0; num = {}
for key, s, font, sh, cuts, h in items:
    g = scaled(one(s, font, sh, cuts), h)
    if x + g.width + 12 > W: x = 12; y += row + 16; row = 0
    al.paste(g, (x, y)); num[key] = [x, y, g.width, h]; x += g.width + 16; row = max(row, h)
d = ImageDraw.Draw(al); x = 12 if x > W - 60 else x; d.rectangle([x + 4, y + 158, x + 42, y + 197], fill=255); num['.'] = [x, y, 48, 200]; assert y + 300 < HH, y
a = np.asarray(al).astype(np.float32) / 255; n = gaussian_filter(R.standard_normal((HH, W)), 1.3); n /= n.std(); m = gaussian_filter(R.standard_normal((HH, W)), 14); m /= m.std(); chip = np.clip((n * .7 + m * .9 - 1.55) * 2.2, 0, 1); a *= 1 - chip * .75; c = np.clip(.86 + .05 * m + .05 * n, 0, 1)
np.save('' + sys.argv[1] + '/字.npy', np.stack([c, c, c, a], -1).astype(np.float32)); json.dump(num, open('' + sys.argv[1] + '/字.json', 'w'), ensure_ascii=False); Image.fromarray((a * 255).astype('u1')).save('' + sys.argv[1] + '/字.png'); print(num, y)
