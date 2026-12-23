# Векторная перерисовка логотипа пользователя: буквы P/C и столбики графика
from PIL import Image, ImageDraw
import os
S=4
W,H=800,520  # координаты относительно области знака (x-260, y-290)
def pts(p): return [((x-270)*S,(y-310)*S) for x,y in p]
P=[(446,325),(825,325),(880,332),(925,365),(940,420),(925,500),(890,545),(830,567),(661,567),(622,659),(982,659),(948,735),(540,735),(508,720),(502,680),(590,471),(820,471),(842,455),(843,430),(820,415),(515,415),(435,603),(311,645)]
top=[(446,325),(825,325),(880,332),(925,365),(940,420),(925,500),(890,545),(830,567),(661,567),(735,498),(820,471),(842,455),(843,430),(820,415),(515,415),(435,603),(311,645)]
low=[(590,471),(755,471),(661,567),(622,659),(982,659),(948,735),(540,735),(508,720),(502,680)]
flag=[(930,515),(1038,515),(1010,580),(825,580),(880,560)]
bars=[[(302,673),(352,673),(327,735),(277,735)],[(384,638),(432,638),(400,735),(352,735)],[(458,610),(504,610),(455,735),(413,735)]]
def grad(size,c1,c2,vert=False):
    g=Image.new('RGBA',(2,2))
    a,b=c1,c2
    for x in range(2):
        for y in range(2):
            t=(y if vert else x)
            g.putpixel((x,y),tuple(int(a[i]+(b[i]-a[i])*t) for i in range(3))+(255,))
    return g.resize(size,Image.BILINEAR)
size=(780*S,460*S)
img=Image.new('RGBA',size,(0,0,0,0))
def fill(poly,c1,c2,vert=False):
    m=Image.new('L',size,0); ImageDraw.Draw(m).polygon(pts(poly),fill=255)
    bb=m.getbbox(); g=Image.new('RGBA',size); g.paste(grad((bb[2]-bb[0],bb[3]-bb[1]),c1,c2,vert),bb[:2])
    img.paste(g,(0,0),m)
fill(top,(245,246,250),(196,200,216),True)
fill(low,(150,200,255),(20,98,255))
fill(flag,(58,160,255),(26,120,255))
for i,b in enumerate(bars): fill(b,[(24,82,170),(20,70,150),(16,58,128)][i],(48,130,240),False)
mark=img.crop(img.getbbox())
def square(n,bg=True):
    big=1024
    c=Image.new('RGBA',(big,big),(0,0,0,0))
    if bg: ImageDraw.Draw(c).rounded_rectangle([16,16,big-16,big-16],radius=210,fill=(23,27,36,255))
    w=int(big*(0.82 if bg else 0.98)); m=mark.resize((w,int(mark.height*w/mark.width)),Image.LANCZOS)
    c.alpha_composite(m,((big-w)//2,(big-m.height)//2))
    return c.resize((n,n),Image.LANCZOS)
os.makedirs('Assets',exist_ok=True)
sizes=[16,20,24,32,48,64,128,256]
square(256).save('Assets/pcpulse.ico',sizes=[(s,s) for s in sizes],append_images=[square(s) for s in sizes[:-1]])
square(512).save('Assets/logo.png')
