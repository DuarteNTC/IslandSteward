"""Five plugin icons: original drawings inspired by the user's cat and otter minions. viewBox 0 0 200 200."""
from lib import I
def g(x,y,s,inner,r=0): return f'<g transform="translate({x} {y}) rotate({r}) scale({s})">{inner}</g>'
def e(x,y,rx,ry,c,o=1): return f'<ellipse cx="{x}" cy="{y}" rx="{rx}" ry="{ry}" fill="{c}"'+(f' opacity="{o}"' if o!=1 else "")+'></ellipse>'
def p(d,c,o=1): return f'<path d="{d}" fill="{c}"'+(f' opacity="{o}"' if o!=1 else "")+'></path>'
def l(d,c,w): return f'<path d="{d}" fill="none" stroke="{c}" stroke-width="{w}" stroke-linecap="round" stroke-linejoin="round"></path>'
def flower(x,y,s=1): return g(x,y,s,"".join(g(0,0,1,e(0,-6,3.6,5.4,"#fff1e0"),r) for r in range(0,360,72))+e(0,0,2.6,2.6,"#ffc93c"))
def eye(x,y,r,iris=None): return e(x,y,r,r*1.12,"#1f1715")+(e(x,y+r*.25,r*.72,r*.72,iris)+e(x,y+r*.1,r*.45,r*.55,"#1f1715") if iris else "")+e(x-r*.32,y-r*.42,r*.34,r*.36,"#ffffff")
OT,OTD,OTL="#6d625c","#544a45","#e9ddd0"
def hat(goggles=True):
    h=p("M-37-26C-36-58-22-70 0-70s36 12 37 44z","#f6c552")+p("M12-69c16 4 24 17 25 43H16c4-18 3-32-4-43z","#e0a432")
    h+=p("M-38-34c22 8 54 8 76 0l1 10c-24 8-54 8-78 0z","#c94b32") if not goggles else ""
    h+=p("M-72-20c0-10 32-16 72-16s72 6 72 16c0 9-32 15-72 15s-72-6-72-15z","#ffd469")+p("M-72-20c0 9 32 15 72 15s72-6 72-15c-6 5-34 9-72 9s-66-4-72-9z","#d99a2b")
    h+=l("M-52-24c14-4 32-6 52-6M-30-52c2-6 6-9 11-11","#fff0b8",2.6)
    if goggles:
        h+=p("M-38-44h76v9h-76z","#2b87a3")
        for x in(-18,18): h+=f'<rect x="{x-17}" y="-54" width="34" height="25" rx="8" fill="#4fc6e0"></rect><rect x="{x-11.5}" y="-48.5" width="23" height="14" rx="4.500" fill="#1d3a47"></rect>'+l(f"M{x-7}-44l5-2","#d8f6ff",2.6)
    return h
def otter_head(hatted=True,happy=False):
    s=e(-42,-10,11,11,OTD)+e(42,-10,11,11,OTD)+e(-42,-9,5.5,5.5,"#a98f82")+e(42,-9,5.5,5.5,"#a98f82")
    s+=p("M-47 4c0-28 20-44 47-44s47 16 47 44c0 24-20 38-47 38S-47 28-47 4z",OT)+p("M20-36c17 7 27 21 27 40 0 24-20 38-47 38h-6c26-8 40-32 26-78z",OTD,.55)
    s+=p("M-30 16c0-13 13-19 30-19s30 6 30 19c0 15-13 24-30 24S-30 31-30 16z",OTL)
    s+=(l("M-28-7c4-6 11-6 14 0M14-7c4-6 11-6 14 0","#1f1715",4.6) if happy else eye(-21,-6,6.6)+eye(21,-6,6.6))
    s+=p("M-10 3c0-5 4-7 10-7s10 2 10 7-6 10-10 10-10-5-10-10z","#2b2220")+e(-3,1,3,1.8,"#8d7b74")
    s+=l("M0 13v5M-13 19c3 6 10 6 13 0 3 6 10 6 13 0","#2b2220",3)
    s+=l("M-34 14l-20-4M-34 21l-20 3M34 14l20-4M34 21l20 3","#fff6ea",2.2)
    s+=e(-34,10,5,3.4,"#e58b76",.6)+e(34,10,5,3.4,"#e58b76",.6)
    return s+(g(0,-21,.92,hat()) if hatted else "")
def otter_body(): # shoulders and open flower shirt, starts at y 30
    return p("M-62 112C-64 66-44 34 0 34s64 32 62 78z","#e4412f")+p("M20 37c28 7 43 34 42 75H28C36 84 34 58 20 37z","#bf2f24")+p("M-19 36h38c10 22 12 48 9 76h-56c-3-28-1-54 9-76z",OT)+e(0,86,20,36,OTL)+p("M-20 35l-12 8 14 26 8-31zM20 35l12 8-14 26-8-31z","#ff6a52")+flower(-46,74,1.25)+flower(47,72,1.25)+flower(-38,102,1.1)+flower(41,103,1.1)
CG,CGD,CW="#a89d95","#857a74","#fdf8f2"
def cat_head(happy=False):
    s=p("M-46-8c-4-22-4-40 0-58 16 8 26 18 32 32z",CG)+p("M46-8c4-22 4-40 0-58-16 8-26 18-32 32z",CGD)+p("M-40-22c-2-12-2-22 0-32 9 6 15 12 19 20z","#f3b3a8")+p("M40-22c2-12 2-22 0-32-9 6-15 12-19 20z","#e39c93")
    s+=p("M-53 6c0-30 22-46 53-46s53 16 53 46c0 8-1 14-4 20l9 8-14-1C34 42 18 46 0 46s-34-4-44-13l-14 1 9-8c-3-6-4-12-4-20z",CG)
    s+=p("M22-38c20 7 31 22 31 44 0 8-1 14-4 20l9 8-14-1C34 42 18 46 0 46c26-10 38-46 22-84z",CGD,.5)
    s+=l("M0-36v14M-13-34l3 12M13-34l-3 12",CGD,5)+l("M-49 4l10 2M49 4l-10 2",CGD,4)
    s+=p("M-30 20c0-11 12-15 30-15s30 4 30 15c0 14-13 25-30 25S-30 34-30 20z",CW)
    s+=(l("M-32-2c4-7 13-7 17 0M15-2c4-7 13-7 17 0","#1f1715",4.8) if happy else eye(-24,-1,9.4,"#b5752c")+eye(24,-1,9.4,"#b5752c"))
    s+=p("M-6 11c0-3 3-4 6-4s6 1 6 4-3 6-6 6-6-3-6-6z","#ec8b85")+l("M0 17v4M-10 22c3 5 8 5 10 0 2 5 7 5 10 0","#5b463f",2.8)
    s+=l("M-33 18l-22-3M-33 25l-20 5M33 18l22-3M33 25l20 5","#ffffff",2.2)
    return s
def ruff(): return g(0,7,1,'<g transform="scale(1 .74)">'+_ruff()+"</g>")
def _ruff(): return p("M-46 26c-12 10-14 22-10 34l10-3c0 10 4 18 12 24l7-6c4 10 14 18 27 22 13-4 23-12 27-22l7 6c8-6 12-14 12-24l10 3c4-12 2-24-10-34z",CW)+p("M20 28h26c12 10 14 22 10 34l-10-3c0 10-4 18-12 24l-7-6C23 87 13 95 0 99c18-20 26-42 20-71z","#dfd6cc")+l("M-26 52c2 7 6 12 11 16M-4 58c0 8 1 14 4 20M18 54c-1 6-4 11-8 15","#d3c8bd",3)
def cat_body():
    b=p("M-66 132C-66 78-46 50 0 50s66 28 66 82z",CG)+p("M20 53c30 7 46 32 46 79H40c4-30 0-58-20-79z",CGD,.6)
    b+=p("M-46 132c-2-26 0-46 8-64h76c8 18 10 38 8 64z","#1f8290")+p("M20 68h18c8 18 10 38 8 64H26c4-22 2-44-6-64z","#14626e")
    b+='<rect x="-49" y="88" width="98" height="13" rx="3" fill="#d8392b"></rect><rect x="-10" y="85" width="20" height="19" rx="4" fill="#dfe5e8"></rect><rect x="-5" y="90" width="10" height="9" rx="2" fill="#8f1f17"></rect>'
    return b+'<rect x="24" y="92" width="21" height="21" rx="6" fill="#b62a1f"></rect>'+l("M25 100h19","#ef6a57",2.6)
def palm(x,y,s,r=0,c="#1f8a45",c2="#36b35e"):
    leaf=lambda a,k,col: g(0,0,k,p("M0 0c14-14 34-16 50-2-18-3-34 0-50 2z",col)+p("M0 0c18-2 34-5 50-2-16 0-32 8-50 2z",col,.75),a)
    return g(x,y,s,p("M-5 0c4-24 3-52-6-78l9-3c10 26 12 56 7 81z","#a56a3c")+l("M-4-18h9M-4-34h9M-6-50h9M-8-65h8","#7f4c28",2.4)+g(-6,-80,1,leaf(-200,1,c)+leaf(-160,1.05,c2)+leaf(-120,.8,c)+leaf(-60,.85,c2)+leaf(-20,1.05,c)+leaf(20,1,c2)+e(-5,6,5,5,"#7a4526")+e(6,7,5,5,"#5f3318")),r)
def bg(c): return p("M0 0h200v200H0z",c)
def waves(y,c,w=5): return l(f"M-6 {y}c13-9 25 9 38 0s25 9 38 0 25 9 38 0 25 9 38 0 25 9 38 0 25 9 38 0",c,w)
sun=lambda x,y,r: e(x,y,r+9,r+9,"#fff3b0",.55)+e(x,y,r,r,"#ffdb4d")
ICONS=[
 ("Holiday otter",bg("#5fd0dc")+sun(162,40,20)+p("M0 128h200v72H0z","#1fa0b4")+waves(140,"#8fe6ea",4)+p("M0 176c50-18 150-18 200 0v24H0z","#ffe0a0")+g(100,104,1.12,otter_body()+otter_head())),
 ("Island gardener cat",bg("#bfe88a")+sun(34,36,18)+p("M0 120c50-34 150-34 200 0v80H0z","#6dbb4e")+p("M120 97c32 2 60 10 80 23v80h-64c20-34 14-74-16-103z","#54a23f")+g(100,98,.98,cat_body()+ruff()+cat_head())+g(100,60,.9,p("M-3 4C-2-8-2-16 0-22h4c-2 8-2 16-1 26z","#2f7f39")+p("M1-18C-3-32-15-38-31-36c2 16 14 23 32 18z","#3da04a")+p("M2-20C4-35 16-43 33-41c-1 16-13 25-31 21z","#5fca63"))),
 ("Best friends",bg("#ffb066")+e(100,92,66,66,"#ffd978")+p("M0 128h200v72H0z","#1a93a8")+waves(141,"#ffd9a0",4)+palm(26,150,1.05,-8,"#17683a","#24864b")+p("M-4 172c50-22 158-22 208 0v32H-4z","#ffe3a8")+g(136,124,.82,otter_body()+otter_head())+g(66,122,.82,cat_body()+ruff()+cat_head()+flower(37,-34,1.7))),
 ("Hat on the beach",bg("#49c4d4")+sun(40,42,19)+p("M0 84h200v116H0z","#1799ad")+waves(97,"#9fecee",4)+waves(114,"#5fd0dc",4)+p("M0 134c50-24 150-24 200 0v66H0z","#ffe0a0")+p("M110 116c36 2 68 8 90 18v66h-70c16-30 10-58-20-84z","#f3c678")+e(164,148,30,7,"#d9a552")+palm(168,146,1.1,8)+e(92,172,72,10,"#d9a552")+g(90,172,1.1,hat(),-6)+g(158,176,1.1,e(0,0,11,14,"#fff3df")+p("M-1-10c-4 6 3 13 0 20h3c4-7-3-14 0-20z","#8a4a2e"),24)),
 ("Otter afloat",bg("#27b1c4")+waves(26,"#7fe0e6",4)+waves(178,"#7fe0e6",4)+e(100,136,82,42,"#1792a6")+"@RING@"),
]
# Swim ring: the back half, the otter, then the front half with stripes.
ring_back=e(100,120,76,36,"#ffffff")+e(100,120,40,16,"#1792a6")
ring_front='<path d="M24 120a76 36 0 0 0 152 0h-36a40 16 0 0 1-80 0z" fill="#ffffff"></path>'+p("M24 120c0 12 9 22 23 28l22-19c-6-3-9-6-9-9zM84 154.500c10 1.500 22 1.500 32 0l-5-19c-7 .7-15 .7-22 0zM176 120c0 12-9 22-23 28l-22-19c6-3 9-6 9-9z","#f0503c")
ICONS[4]=(ICONS[4][0],ICONS[4][1].replace("@RING@",ring_back+g(100,101,1.08,p("M-36 44c0-14 72-14 72 0H-36z",OT)+otter_head(True,True))+ring_front+g(48,116,1,p("M-12-10c10-8 24-4 26 6s-8 16-18 13-16-13-8-19z",OT)+l("M-6 3l-3 5M1 5l-1 6",OTD,2.6),-12)+g(152,116,1,p("M12-10c-10-8-24-4-26 6s8 16 18 13 16-13 8-19z",OTD),12)))
def svg200(i,size,label=""):
    a=f'role="img" aria-label="{label}"' if label else 'aria-hidden="true"'
    return f'<svg width="{size}" height="{size}" viewBox="0 0 200 200" {a} style="display: block; flex: none">{ICONS[i][1]}</svg>'
if __name__=="__main__":
    c=lambda s,r,i:f'<span style="display:inline-block;width:{s}px;height:{s}px;border-radius:{r}px;overflow:hidden;margin:8px">{svg200(i,s)}</span>'
    open("preview.html","w",encoding="utf-8").write("<body style='margin:0;background:#fff'>"+"".join(f"<div style='display:inline-block;width:400px'>{c(300,60,i)}{c(48,11,i)}</div>" for i in range(5)))
