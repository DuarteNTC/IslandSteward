"""The five holiday icons in the dashboard's colours (Windows/Ui.cs). Shapes come from icons2.py."""
import re
from icons2 import *
BACK,SIDE,CARD,RAISED,CONTROL,MUTED,WHITE="#17181a","#1f2022","#262729","#3a3b3e","#45474b","#b9bab6","#f3f3f1"
AMBER,AMBER2,DEEP,ORANGE,GREEN="#ffb02e","#e0901a","#a97708","#c4632a","#2e8b47"
def paint(s,m):
    return re.sub("|".join(map(re.escape,m)),lambda k:m[k.group(0)],s) if m else s
FUR={"#6d625c":"#6a6c71","#544a45":"#505257","#e9ddd0":WHITE,"#a98f82":"#8e9095","#e58b76":AMBER,"#2b2220":BACK,"#8d7b74":"#6a6c71","#1f1715":BACK,"#fff6ea":"#ffffff"}
CAT={"#a89d95":"#a3a5a9","#857a74":"#7c7e83","#fdf8f2":"#ffffff","#dfd6cc":"#d3d4d2","#d3c8bd":"#b9bab6","#f3b3a8":"#e8a06f","#e39c93":"#cf8450","#ec8b85":ORANGE,"#5b463f":RAISED,"#b5752c":AMBER,"#1f1715":BACK,
     "#1f8290":GREEN,"#14626e":"#216b36","#f2c98f":WHITE,"#d8392b":ORANGE,"#dfe5e8":WHITE,"#8f1f17":RAISED,"#b62a1f":"#9c4a1b","#ef6a57":"#e8935f"}
LENS={"#2b87a3":RAISED,"#4fc6e0":CONTROL,"#1d3a47":BACK,"#d8f6ff":WHITE}
WHITEHAT={"#f6c552":WHITE,"#e0a432":"#cfd0cd","#ffd469":"#ffffff","#d99a2b":MUTED,"#fff0b8":"#ffffff",**LENS}
GOLDHAT={"#f6c552":AMBER,"#e0a432":AMBER2,"#ffd469":"#ffbe52","#d99a2b":"#c67c12","#fff0b8":"#ffe2ae",**LENS}
SHIRT={"#e4412f":ORANGE,"#bf2f24":"#9c4a1b","#ff6a52":"#e07a3d","#fff1e0":"#ffffff","#ffc93c":AMBER}
disc=lambda r=78,y=96: e(100,y,r,r,AMBER)
sea=lambda y: p(f"M0 {y}h200v{200-y}H0z",RAISED)+waves(y+13,"#6a6c71",4)
otter=lambda hat_: paint(otter_body(),{**FUR,**SHIRT})+paint(otter_head(False),FUR)+paint(g(0,-21,.92,hat()),hat_)
cat=lambda: paint(cat_body()+ruff()+cat_head(),CAT)
sprout=g(100,60,.9,p("M-3 4C-2-8-2-16 0-22h4c-2 8-2 16-1 26z","#216b36")+p("M1-18C-3-32-15-38-31-36c2 16 14 23 32 18z",GREEN)+p("M2-20C4-35 16-43 33-41c-1 16-13 25-31 21z","#46ab61"))
darkpalm=lambda x,y,s,r,a=CONTROL,b="#5b5e63": paint(palm(x,y,s,r,a,b),{"#a56a3c":"#5b5e63","#7f4c28":RAISED,"#7a4526":DEEP,"#5f3318":AMBER2})
ring=paint(ring_front,{"#f0503c":AMBER,"#ffffff":WHITE})
ICONS3=[
 ("Holiday otter",bg(CARD)+disc()+sea(134)+g(100,104,1.12,otter(WHITEHAT))),
 ("Island gardener cat",bg(CARD)+disc()+p("M0 140c50-26 150-26 200 0v60H0z",RAISED)+g(100,98,.98,cat())+sprout),
 ("Best friends",bg(CARD)+disc(74,88)+sea(134)+darkpalm(26,150,1.05,-8)+g(136,124,.82,otter(WHITEHAT))+g(66,122,.82,cat()+paint(flower(37,-34,1.7),SHIRT))),
 ("Hat on the beach",bg(CARD)+e(42,42,15,15,WHITE)+p("M0 92h200v108H0z","#303134")+waves(105,"#5b5e63",4)+p("M0 138c50-24 150-24 200 0v62H0z",CONTROL)+e(164,150,30,7,RAISED)+darkpalm(168,148,1.1,8,"#5b5e63","#7c7e83")+e(92,174,72,10,RAISED)+g(90,174,1.12,paint(hat(),GOLDHAT),-6)+g(160,180,1,e(0,0,11,14,WHITE)+p("M-1-10c-4 6 3 13 0 20h3c4-7-3-14 0-20z",ORANGE),24)),
 ("Otter afloat",bg(CARD)+waves(26,CONTROL,4)+waves(178,CONTROL,4)+e(100,136,84,43,RAISED)+paint(ring_back,{"#ffffff":WHITE,"#1792a6":RAISED})
   +paint(g(100,101,1.08,p("M-36 44c0-14 72-14 72 0H-36z",OT)+otter_head(False,True)),FUR)+g(100,101,1.08,g(0,-21,.92,paint(hat(),GOLDHAT)))+ring
   +paint(g(48,116,1,p("M-12-10c10-8 24-4 26 6s-8 16-18 13-16-13-8-19z",OT)+l("M-6 3l-3 5M1 5l-1 6",OTD,2.6),-12)+g(152,116,1,p("M12-10c-10-8-24-4-26 6s8 16 18 13 16-13 8-19z",OTD),12),FUR)),
]
def svg3(i,size,label=""):
    a=f'role="img" aria-label="{label}"' if label else 'aria-hidden="true"'
    return f'<svg width="{size}" height="{size}" viewBox="0 0 200 200" {a} style="display: block; flex: none">{ICONS3[i][1]}</svg>'
if __name__=="__main__":
    c=lambda s,r,i:f'<span style="display:inline-block;width:{s}px;height:{s}px;border-radius:{r}px;overflow:hidden;margin:8px">{svg3(i,s)}</span>'
    open("preview.html","w",encoding="utf-8").write("<body style='margin:0;background:#17181a'>"+"".join(f"<div style='display:inline-block;width:400px'>{c(300,60,i)}{c(48,11,i)}</div>" for i in range(5)))
