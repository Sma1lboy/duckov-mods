"""改枪台的背景：洞洞板墙、一盏暖灯、木台面、虚化的工具剪影。全部自己画，不用素材。python 画背景.py"""
import numpy as np
from PIL import Image, ImageDraw, ImageFilter
W, H = 1920, 1080; rng = np.random.default_rng(5)
wall = Image.new("L", (W, H), 128); d = ImageDraw.Draw(wall)
for y in range(18, 800, 38):
    for x in range(18, W, 38): d.ellipse((x-5, y-5, x+5, y+5), fill=58); d.arc((x-5, y-5, x+5, y+5), 20, 160, fill=165)
for x in (640, 1280): d.line((x, 0, x, 800), fill=88, width=4)
wall = wall.filter(ImageFilter.GaussianBlur(2.2))
def tools(blur, dy, tone):
    m = Image.new("L", (W*2, H*2), 0); t = ImageDraw.Draw(m); S = lambda *p: [v*2 for v in p]
    # 扳手、螺丝刀、锤子、钳子，只挂在两边，中间留空给枪
    t.rounded_rectangle(S(120, 150+dy, 146, 430+dy), 20, fill=tone); t.ellipse(S(96, 96+dy, 170, 172+dy), fill=tone); t.polygon(S(120, 90+dy, 146, 90+dy, 141, 134+dy, 125, 134+dy), fill=0)
    for i, x in enumerate((230, 286, 342)): t.rounded_rectangle(S(x, 130+dy, x+26, 230+dy+i*14), 22, fill=tone); t.rounded_rectangle(S(x+9, 225+dy+i*14, x+17, 390+dy-i*22), 6, fill=int(tone*.8))
    t.rounded_rectangle(S(1590, 150+dy, 1614, 450+dy), 16, fill=tone); t.rounded_rectangle(S(1535, 104+dy, 1668, 158+dy), 22, fill=tone)
    t.line(S(1740, 110+dy, 1775, 260+dy, 1735, 440+dy), fill=tone, width=44, joint="curve"); t.line(S(1800, 110+dy, 1765, 260+dy, 1812, 440+dy), fill=tone, width=44, joint="curve")
    return np.asarray(m.resize((W, H), Image.LANCZOS).filter(ImageFilter.GaussianBlur(blur)), float) / 255
yy, xx = np.mgrid[0:H, 0:W].astype(float); c = lambda *v: np.array(v, float)
lamp = np.exp(-(((xx-430)/760)**2 + ((yy-60)/560)**2)); fill = np.exp(-(((xx-1500)/900)**2 + ((yy-330)/620)**2)); w = np.asarray(wall, float) / 255
img = w[..., None] * (c(26, 40, 46) + lamp[..., None]*c(138, 98, 58) + fill[..., None]*c(18, 58, 66))
img *= 1 - .55*tools(16, 22, 255)[..., None]; body = tools(5, 0, 255)[..., None]; img = img*(1-body) + body*(c(16, 22, 25) + lamp[..., None]*c(92, 62, 36) + fill[..., None]*c(12, 40, 46))
# 台面：木纹顺着横向拉开，越近越亮
top = 800; t = np.clip((yy-top)/(H-top), 0, 1); g = np.zeros((H, W))
for f, a in ((9, .5), (23, .3), (61, .2)):
    n = np.asarray(Image.fromarray((rng.random((f*3, 5))*255).astype("uint8")).resize((W, H), Image.BICUBIC), float)/255; g += a*n
wood = (.55+.6*g)[..., None]*(c(34, 27, 23) + lamp[..., None]*c(120, 78, 44)*2.2 + fill[..., None]*c(10, 30, 34))*(.75+.55*t[..., None])
edge = np.clip((yy-top)/3, 0, 1)[..., None]; img = img*(1-np.exp(-np.clip(top-yy, 0, None)/46)*.6)[..., None]*(1-edge) + wood*edge
img *= (1 - .5*np.clip((((xx-W/2)/1150)**2 + ((yy-H/2)/760)**2), 0, 1))[..., None]
sharp = Image.fromarray(np.clip(img*.92 + rng.normal(0, 1.1, (H, W, 1)), 0, 255).astype("uint8")).filter(ImageFilter.GaussianBlur(1.6)); sharp.save("bench.jpg", quality=90)
