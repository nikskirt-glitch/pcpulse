# Готовит статичные начертания шрифта (WPF плохо понимает вариативные) и логотипы/значки из картинок автора.
# Запуск: python3 tools/assets.py font.ttf newyear.png purple.png
import sys
from fontTools.ttLib import TTFont
from fontTools.varLib.instancer import instantiateVariableFont
from PIL import Image, ImageDraw
font, ny, pu = sys.argv[1:4]
for name, w in (("Regular",400),("Medium",500),("SemiBold",600),("Bold",700)):
    f = instantiateVariableFont(TTFont(font), {"wght":w,"opsz":17,"GRAD":0})
    n = f["name"]
    n.names = [r for r in n.names if r.nameID not in (1,2,3,4,6,16,17)]
    legacy = name in ("Regular","Bold")
    for i, v in ((1, "PulseSans" if legacy else "PulseSans "+name), (2, name if legacy else "Regular"), (3,"PulseSans-"+name), (4,"PulseSans "+name), (6,"PulseSans-"+name), (16,"PulseSans"), (17,name)):
        n.setName(v, i, 3, 1, 0x409)
    f["OS/2"].usWeightClass = w
    f.save(f"Assets/Fonts/PulseSans-{name}.ttf")
sizes = [16,20,24,32,48,64,128,256]
def icon(src, box, out, bg):
    im = Image.open(src).convert("RGBA")
    im.resize((640,640), Image.LANCZOS).save(f"Assets/{out}.png", optimize=True)
    mark = im.crop(box)
    c = Image.new("RGBA", (1024,1024), (0,0,0,0))
    m = Image.new("L", (1024,1024), 0)
    ImageDraw.Draw(m).rounded_rectangle([8,8,1016,1016], radius=220, fill=255)
    base = Image.new("RGBA", (1024,1024), bg)
    w = 990; h = int(mark.height*w/mark.width)
    base.alpha_composite(mark.resize((w,h), Image.LANCZOS), ((1024-w)//2, (1024-h)//2))
    c.paste(base, (0,0), m)
    frames = [c.resize((s,s), Image.LANCZOS) for s in sizes]
    frames[-1].save(f"Assets/{out}.ico", sizes=[(s,s) for s in sizes], append_images=frames[:-1])
    return frames[-1]
a = icon(ny, (135,95,1115,835), "ny", (10,9,13,255))
b = icon(pu, (215,295,1140,775), "purple", (0,0,0,255))
p = Image.new("RGBA", (560,280), (60,60,70,255)); p.alpha_composite(a,(12,12)); p.alpha_composite(b,(290,12)); p.save("/tmp/icons.png")
