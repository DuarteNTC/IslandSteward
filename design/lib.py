import math,json,io,os
ROOT=os.path.dirname(os.path.abspath(__file__))+"/canvas/project/"
f=lambda x:("%.2f"%x).rstrip("0").rstrip(".")
def ell(cx,cy,rx,ry): return f"M{f(cx-rx)} {f(cy)}a{f(rx)} {f(ry)} 0 1 0 {f(2*rx)} 0a{f(rx)} {f(ry)} 0 1 0 {f(-2*rx)} 0z"
def poly(pts,rot=0,c=(12,12)):
    a=math.radians(rot); o=[]
    for x,y in pts:
        x-=c[0];y-=c[1]; o.append((x*math.cos(a)-y*math.sin(a)+c[0],x*math.sin(a)+y*math.cos(a)+c[1]))
    return "M"+"L".join(f"{f(x)} {f(y)}" for x,y in o)+"z"
def box(x,y,w,h,rot=0): return poly([(x,y),(x+w,y),(x+w,y+h),(x,y+h)],rot)
def star(cx,cy,R,r,n=5): return poly([(cx+(R if i%2==0 else r)*math.sin(math.pi*i/n),cy-(R if i%2==0 else r)*math.cos(math.pi*i/n)) for i in range(2*n)])
def gear():
    p=[]
    for i in range(8):
        for d,r in((-.2,9.5),(.2,9.5),(.24,7),(.55,7)):
            a=math.pi/4*i+d; p.append((12+r*math.sin(a),12-r*math.cos(a)))
    return poly(p)+ell(12,12,3.2,3.2)
I=dict(
 paw=ell(12,16.2,5.2,4.2)+ell(5,11,2,2.6)+ell(9.3,6.8,2,2.7)+ell(14.7,6.8,2,2.7)+ell(19,11,2,2.6),
 sprout="M11 21v-7.6C5.8 13.2 2.6 10.2 2.6 5.2c5 0 8.4 2.4 9.4 6.4 1-4.4 4.4-7.4 9.4-7.4 0 5.4-3.2 8.8-8.4 9.2V21z",
 drop="M12 2.5c4.2 5 7 8.4 7 12a7 7 0 0 1-14 0c0-3.600 2.800-7 7-12z",
 pick=poly([(3,9.5),(7,5.6),(12,4.4),(17,5.6),(21,9.5),(16.6,8.2),(12,7.6),(7.4,8.2)],40)+box(10.8,8.2,2.4,13,40),
 hammer=box(5,3.5,14,6.4,-38)+box(10.6,10.4,2.8,11.6,-38),
 granary="M12 3l9.500 7.500V21h-19V10.500zM8.500 21v-7h7v7zM10.500 8.500h3v2.500h-3z",
 anvil="M2.500 6.500h5.500v1.500h13.500c0 3-2.600 5-6 5v2.500h2V19h-11v-3.500h2v-2.700c-3.600-.4-6-2.700-6-6.300z",
 flag="M5 2.500h2.200V21.500H5zM8.200 4H20l-3.200 4.200L20 12.500H8.200z",
 shell=ell(12,12,7.5,9.5)+"M11.300 5.500c-1.500 4.300 1.500 8.600 0 13h1.800c1.500-4.400-1.500-8.700 0-13z",
 star=star(12,12.6,10.4,4.6),
 clock=ell(12,12,9.5,9.5)+"M11 6.500h2v5l3.600 2.500-1.200 1.700L11 12.600z",
 check="M4 12.500l2.600-2.600 3.700 3.700 7.500-7.700 2.600 2.600-10.100 10.400z",
 play="M6.500 4l13 8-13 8z", stop="M5.500 5.500h13v13h-13z", close="M5.500 7.300l1.800-1.800 4.700 4.700 4.700-4.700 1.800 1.800-4.700 4.700 4.700 4.700-1.800 1.800-4.700-4.700-4.700 4.700-1.800-1.800 4.700-4.700z",
 lock="M7 10V8a5 5 0 0 1 10 0v2h2v11H5V10zM9.200 10h5.600V8a2.800 2.800 0 0 0-5.600 0z",
 gear=gear(), next="M8 4.500l8 7.500-8 7.500-1.900-2 5.900-5.500-5.900-5.500z",
 net="M9.500 2.500a7 7 0 1 1-1.500 13.800L4.500 21.500 2.600 20l3.500-5.100A7 7 0 0 1 9.500 2.500zM9.500 5a4.500 4.500 0 1 0 .01 0zM8.700 5.200h1.600v8.600H8.700zM5.300 8.700h8.400v1.600H5.300z",
 bag="M8 7V6a4 4 0 0 1 8 0v1h3.500l1 14h-17l1-14zM10 7h4V6a2 2 0 0 0-4 0z",
 calendar="M3 5h4V3h2v2h6V3h2v2h4v16H3zM5.200 10v8.800h13.600V10z",
 wing="M2 8c6 0 9-3 20-5-1 5-3 8-6 10 1 0 2 0 3-.3-2 3.500-5 5-8 5.300.8.300 1.500.400 2.300.400C9 21.500 3 18 2 8z",
 bowl="M2.500 12h19c0 4-2.500 7-6 8h-7c-3.500-1-6-4-6-8z"+ell(8.5,8.7,2.4,2.1)+ell(13,6.6,2.4,2.1)+ell(16.2,9.2,2.2,1.9),
 leaf="M20.500 3.500c.5 9-3.500 15-10 15-1.800 0-3.300-.5-4.400-1.400L4 20.500 2.300 19l2.500-3.300C2.500 9.500 8 3.500 20.500 3.500zM7.500 14.800c3-3.500 5.500-5.600 9-7.300-4.500 1-7.700 3-10.200 6z",
)
def svg(name,size=20,color="currentColor",extra=""):
    return f'<svg width="{size}" height="{size}" viewBox="0 0 24 24" aria-hidden="true" style="display: block; flex: none; {extra}"><path fill="{color}" fill-rule="evenodd" d="{I[name]}"></path></svg>'
def tile(name,bg,size=40,fg="#ffffff",r=11,g=None):
    return f'<span style="width: {size}px; height: {size}px; border-radius: {r}px; background: {bg}; display: flex; align-items: center; justify-content: center; flex: none">{svg(name,g or round(size*.6),fg)}</span>'
def page(name,title,font,fam,w,h,body,script="",link="#0b6d78"):
    s=f'''<!doctype html>
<html lang="en">
<head>
<meta charset="utf-8">
<title>{title}</title>
<script src="./support.js"></script>
</head>
<body>
<x-dc>
<helmet>
<link rel="stylesheet" href="https://fonts.googleapis.com/css2?family={font}&display=swap">
<style>
body{{margin:0}}
a{{color:{link}}}a:hover{{color:{link}}}
button{{font:inherit;cursor:pointer}}
button:focus-visible{{outline:3px solid #ffd447;outline-offset:2px}}
</style>
</helmet>
<div style="width: {w}px; height: {h}px; box-sizing: border-box; position: relative; overflow: hidden; font-family: {fam}">
{body}
</div>
</x-dc>
<script type="text/x-dc" data-dc-script data-props='{{"$preview":{{"width":{w},"height":{h}}}}}'>
class Component extends DCLogic {{
{script or "renderVals() { return {}; }"}
}}
</script>
</body>
</html>
'''
    open(ROOT+name+".dc.html","w",encoding="utf-8",newline="\n").write(s); print(name,len(s))
